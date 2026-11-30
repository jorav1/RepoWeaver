using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;

namespace RepoWeaver.Tests;

// Ordered custom-step execution (D1–D8): custom steps run in Order, feed {OutputVariable}, honor Condition/ContinueOnFailure/Enabled, stream typed events to the session reporter, and worker-less workflows are legal.
public class WorkflowCustomStepTests : IDisposable
{
    private readonly TestDatabase _db = new();
    private readonly Mock<IAgentRuntime> _agentRuntime = new();
    private readonly Mock<IGitWorkflowService> _gitWorkflowService = new();
    private readonly Mock<IWorkflowLogger> _logger = new();
    private readonly Mock<IIssueService> _issueService = new();

    // Captures every prompt the runtime received, in order.
    private readonly List<string> _prompts = new();
    private readonly List<string> _logTitles = new();

    public WorkflowCustomStepTests()
    {
        _logger
            .Setup(x => x.Log(It.IsAny<WorkflowContext>(), It.IsAny<WorkflowStage>(), It.IsAny<string>(), It.IsAny<WorkflowEventType>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<object?>()))
            .Callback((WorkflowContext _, WorkflowStage _, string title, WorkflowEventType _, bool _, string? _, object? _) => _logTitles.Add(title));
    }

    public void Dispose() => _db.Dispose();

    private WorkflowService BuildService(IAgentRuntime? runtime = null) => new(
        new Mock<IRepositoryService>().Object,
        _db.DbFactory,
        runtime ?? _agentRuntime.Object,
        _gitWorkflowService.Object,
        _logger.Object,
        // Real progress service: pins the typed-event → session-reporter chain in every fact.
        new WorkflowProgressService(_logger.Object),
        _issueService.Object);

    private static ProjectModel NewProject(Guid id) => new() { Id = id, EnableGit = false, DefaultModelName = "gpt-4o" };

    private static IssueModel NewIssue(string title) => new() { Id = Guid.NewGuid(), Title = title, RemoteIssueId = $"ISSUE-{Guid.NewGuid():N}" };

    private async Task RunAsync(Guid projectId, string issueTitle, IProgress<AgentProgressEventModel>? progress = null, IAgentRuntime? runtime = null)
        => await BuildService(runtime).ExecuteAsync(
            NewProject(projectId),
            new List<IssueModel> { NewIssue(issueTitle) },
            new Dictionary<string, string>(),
            null,
            progress,
            CancellationToken.None);

    private async Task AssertRunStatusAsync(Guid projectId, WorkflowStatus status)
    {
        using var db = await _db.DbFactory.CreateDbContextAsync();
        var run = await db.WorkflowRuns.AsNoTracking().FirstAsync(r => r.ProjectId == projectId);
        Assert.Equal(status, run.Status);
    }

    private async Task<Guid> SeedAsync(string workflowName, IReadOnlyList<string> variables, params WorkflowStepDefinitionEntity[] steps)
    {
        var projectId = Guid.NewGuid();
        using var db = await _db.DbFactory.CreateDbContextAsync();
        db.Projects.Add(new ProjectEntity
        {
            Id = projectId,
            Name = "Custom Step Project",
            DefaultModelName = "gpt-4o",
            EnableGit = false,
            EnableDocumentation = false,
        });
        db.WorkflowDefinitions.Add(new WorkflowDefinitionEntity
        {
            ProjectId = projectId,
            Name = workflowName,
            IsActive = true,
            Steps = steps.ToList(),
        });
        foreach (var name in variables)
            db.PromptVariableDefinitions.Add(new PromptVariableDefinitionEntity
            {
                ProjectId = projectId,
                Name = name,
                Type = PromptVariableType.UserEditable,
            });
        await db.SaveChangesAsync();
        return projectId;
    }

    private static WorkflowStepDefinitionEntity Step(
        string name, PromptRole role, int order, string template,
        bool enabled = true, int retryCount = 0, bool continueOnFailure = false, string? condition = null,
        string? requiredString = null) => new()
        {
            Name = name,
            Type = WorkflowStepType.Agent,
            Role = role,
            Order = order,
            Enabled = enabled,
            RetryCount = retryCount,
            ContinueOnFailure = continueOnFailure,
            Condition = condition,
            RequiredString = requiredString,
            OutputVariable = $"{name}Output",
            PromptTemplate = new PromptTemplateEntity { Content = template, Role = role },
        };

    [Fact]
    public async Task CustomStep_RunsInOrder_AndFeedsOutputVariable()
    {
        var projectId = await SeedAsync("Custom First", new[] { "ArchitectOutput" },
            Step("Architect", PromptRole.Custom, 1, "ARCH-TEMPLATE for {IssueTitle}."),
            Step("Planner", PromptRole.Planner, 2, "Plan {IssueTitle}."),
            Step("Worker", PromptRole.Worker, 3, "Implement with {ArchitectOutput}."),
            Step("Reviewer", PromptRole.Reviewer, 4, "Review."));

        var q = new Queue<string>(new[] { "ARCH-OUTPUT-MARKER", "Plan.", "Work.", "LGTM" });
        _agentRuntime
            .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .Callback((AgentExecutionRequestModel req, CancellationToken _) => _prompts.Add(req.FullPrompt))
            .Returns(() => Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = q.Dequeue() }));

        await RunAsync(projectId, "Order Issue");

        // Agent call order: Architect → Planner → Worker → Reviewer (owned by the composite).
        Assert.Equal(4, _prompts.Count);
        Assert.Contains("ARCH-TEMPLATE", _prompts[0]);
        Assert.StartsWith("Plan ", _prompts[1]);
        // {ArchitectOutput} flowed through context into a later step's prompt.
        Assert.Contains("ARCH-OUTPUT-MARKER", _prompts[2]);

        await AssertRunStatusAsync(projectId, WorkflowStatus.Completed);
    }

    [Fact]
    public async Task Condition_SkipsStep_WhenEmpty()
    {
        var projectId = await SeedAsync("Gated", Array.Empty<string>(),
            Step("Gate", PromptRole.Custom, 1, "GATE-TEMPLATE.", condition: "{IssueBody}"),
            Step("Planner", PromptRole.Planner, 2, "Plan {IssueTitle}."));

        _agentRuntime
            .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .Callback((AgentExecutionRequestModel req, CancellationToken _) => _prompts.Add(req.FullPrompt))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "Plan." });

        await RunAsync(projectId, "Gated Issue");   // no description → {IssueBody} resolves empty

        Assert.Single(_prompts);
        Assert.StartsWith("Plan ", _prompts[0]);
        Assert.Contains("skipped", string.Join("|", _logTitles), StringComparison.OrdinalIgnoreCase);

        await AssertRunStatusAsync(projectId, WorkflowStatus.Completed);
    }

    [Fact]
    public async Task ContinueOnFailure_SwallowsStepFailure_AndCompletes()
    {
        var projectId = await SeedAsync("Resilient", Array.Empty<string>(),
            Step("Boom", PromptRole.Custom, 1, "BOOM-TEMPLATE.", continueOnFailure: true),
            Step("Planner", PromptRole.Planner, 2, "Plan."),
            Step("Worker", PromptRole.Worker, 3, "Implement."),
            Step("Reviewer", PromptRole.Reviewer, 4, "Review."));

        _agentRuntime
            .SetupSequence(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("Simulated step failure"))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "Plan." })
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "Work." })
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "LGTM" });

        await RunAsync(projectId, "Resilient Issue");

        // Boom's failed send still counts; the walk continued through Planner + composite.
        _agentRuntime.Verify(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()), Times.Exactly(4));

        await AssertRunStatusAsync(projectId, WorkflowStatus.Completed);
    }

    [Fact]
    public async Task DisabledStep_NotExecuted()
    {
        var projectId = await SeedAsync("Disabled", Array.Empty<string>(),
            Step("Ghost", PromptRole.Custom, 1, "GHOST-TEMPLATE.", enabled: false),
            Step("Planner", PromptRole.Planner, 2, "Plan."),
            Step("Worker", PromptRole.Worker, 3, "Implement."),
            Step("Reviewer", PromptRole.Reviewer, 4, "Review."));

        _agentRuntime
            .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "OK" });

        await RunAsync(projectId, "Disabled Issue");

        // Ghost is excluded from the walk — only Planner + worker/reviewer composite run.
        _agentRuntime.Verify(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()), Times.Exactly(3));

        await AssertRunStatusAsync(projectId, WorkflowStatus.Completed);
    }

    [Fact]
    public async Task EachStep_StreamsTypedEvents_ToSessionReporter()
    {
        var projectId = await SeedAsync("Streaming", Array.Empty<string>(),
            Step("Architect", PromptRole.Custom, 1, "ARCH-TEMPLATE."),
            Step("Planner", PromptRole.Planner, 2, "Plan."),
            Step("Worker", PromptRole.Worker, 3, "Implement."),
            Step("Reviewer", PromptRole.Reviewer, 4, "Review."));

        var events = new List<AgentProgressEventModel>();
        await RunAsync(projectId, "Streaming Issue", new Progress<AgentProgressEventModel>(e => { lock (events) { events.Add(e); } }), new EmissiveRuntime());

        // Progress<T> delivers on the thread pool (no sync context under xUnit), so poll for the typed events instead of asserting on a racy snapshot.
        var typed = new List<AgentProgressEventModel>();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            lock (events) typed = events.Where(e => e.Activity is AgentActivity.PromptSent or AgentActivity.Thinking).ToList();
            if (typed.Count >= 8) break;
            await Task.Delay(20);
        }

        // Every one-shot step + the composite's worker/reviewer passes streamed typed events: 4 sends × (PromptSent + Thinking).
        Assert.Equal(8, typed.Count);
        Assert.True(typed.Any(e => e.Activity == AgentActivity.PromptSent));
        Assert.True(typed.Any(e => e.Activity == AgentActivity.Thinking));

        await AssertRunStatusAsync(projectId, WorkflowStatus.Completed);
    }

    [Fact]
    public async Task NoWorker_Workflow_RunsAllStepsOneShot()
    {
        var projectId = await SeedAsync("No Worker", Array.Empty<string>(),
            Step("Research", PromptRole.Custom, 1, "RESEARCH-TEMPLATE for {IssueTitle}."),
            Step("Planner", PromptRole.Planner, 2, "Plan {IssueTitle}."));

        _agentRuntime
            .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .Callback((AgentExecutionRequestModel req, CancellationToken _) => _prompts.Add(req.FullPrompt))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "OK" });

        await RunAsync(projectId, "No Worker Issue");

        // No worker → no composite, no anchor throw: both steps run one-shot in Order.
        _agentRuntime.Verify(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        Assert.Contains("RESEARCH-TEMPLATE", _prompts[0]);
        _gitWorkflowService.Verify(x => x.CreateFeatureBranchAsync(It.IsAny<WorkflowContext>(), It.IsAny<CancellationToken>()), Times.Never());

        await AssertRunStatusAsync(projectId, WorkflowStatus.Completed);
    }

    // Runtime that emits typed progress per send — stands in for PiProcessService's session pump.
    [Fact]
    public async Task SecondaryString_ForksOnRequiredSubstring()
    {
        var projectId = await SeedAsync("Forked", new[] { "GateOutput" },
            Step("Gate", PromptRole.Custom, 1, "GATE-TEMPLATE."),
            Step("BranchB", PromptRole.Custom, 2, "PLAN-B.", condition: "GateOutput", requiredString: "fork-B"),
            Step("BranchC", PromptRole.Custom, 3, "PLAN-C.", condition: "GateOutput", requiredString: "fork-C"),
            Step("BranchD", PromptRole.Custom, 4, "PLAN-D.", condition: "GateOutput", requiredString: "FORK-B"));   // wrong case -> ordinal miss

        _agentRuntime
            .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .Callback((AgentExecutionRequestModel req, CancellationToken _) => _prompts.Add(req.FullPrompt))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "done fork-B" });

        await RunAsync(projectId, "Fork Issue");   // B's marker is present in Gate output; C and D fail the case-sensitive check.

        Assert.Equal(2, _prompts.Count);
        var logs = string.Join("\n", _logTitles);
        Assert.Contains("required text not found", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("has no output yet.", logs, StringComparison.Ordinal);   // primary gate passed for all three branches.

        await AssertRunStatusAsync(projectId, WorkflowStatus.Completed);
    }

    private sealed class EmissiveRuntime : IAgentRuntime
    {
        public event EventHandler<AgentProgressEventModel>? Progress;

        public Task<AgentExecutionResultModel> ExecuteAsync(AgentExecutionRequestModel request, CancellationToken cancellationToken = default)
        {
            if (Progress != null)
                foreach (var e in new[]
                {
                    new AgentProgressEventModel { Message = "prompt sent", Activity = AgentActivity.PromptSent, Success = true },
                    new AgentProgressEventModel { Message = "thinking...", Activity = AgentActivity.Thinking, Success = true },
                })
                    Progress.Invoke(this, e);

            return Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "OK" });
        }
    }
}
