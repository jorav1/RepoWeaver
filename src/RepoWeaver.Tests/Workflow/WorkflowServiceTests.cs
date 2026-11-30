using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;
using RepoWeaver.Data;
using RepoWeaver.Models;
using RepoWeaver.Tests;
using RepoWeaver.Interfaces;
using RepoWeaver.Services;

namespace RepoWeaver.Tests;

public class WorkflowServiceTests : IClassFixture<WorkflowFixture>
{
    private readonly WorkflowFixture _fixture = null!;
    private readonly Mock<IRepositoryService> _mockGitService = new();
    private readonly Mock<IAgentRuntime> _mockAgentRuntime = new();
    private readonly Mock<IGitWorkflowService> _mockGitWorkflowService = new();
    private readonly Mock<IWorkflowLogger> _mockLogger = new();
    private readonly Mock<IWorkflowProgressService> _mockProgressService = new();
    private readonly Mock<IIssueService> _mockIssueService = new();

    // Captures every prompt the runtime received, in order.
    private readonly List<string> _capturedPrompts = new();

    public WorkflowServiceTests(WorkflowFixture fixture) => _fixture = fixture;

    // R1..R8 pipeline against the fixture's canonical workflow (Planner/Worker/Reviewer/Documentation).
    private WorkflowService BuildService() => new(
        _mockGitService.Object,
        _fixture.Database.DbFactory,
        _mockAgentRuntime.Object,
        _mockGitWorkflowService.Object,
        _mockLogger.Object,
        _mockProgressService.Object,
        _mockIssueService.Object
    );

    private static IssueModel NewIssue(string title) => new() { RemoteIssueId = $"ISSUE-{Guid.NewGuid():N}", Title = title };

    [Fact]
    public async Task ExecuteAsync_GoldenPath_CompletesAndMerges()
    {
        // Arrange: every agent call succeeds and the review approves on first pass.
        _mockAgentRuntime
            .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "Done" });

        var service = BuildService();
        var issue = NewIssue("Golden Path");

        // Act: planner → worker → commit → reviewer (approved) → doc → doc-commit → merge.
        await service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>());

        // Assert
        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        var runEntity = await dbCheck.WorkflowRuns.FirstOrDefaultAsync(r => r.RemoteIssueId == issue.RemoteIssueId);
        Assert.NotNull(runEntity);
        Assert.Equal(WorkflowStatus.Completed, runEntity!.Status);

        // Git phases: branch once, one implementation commit + one documentation commit, merge back.
        _mockGitWorkflowService.Verify(x => x.CreateFeatureBranchAsync(It.IsAny<WorkflowContext>(), It.IsAny<CancellationToken>()), Times.Once());
        _mockGitWorkflowService.Verify(x => x.CommitChangesAsync(It.IsAny<WorkflowContext>(), It.Is<string>(s => s.Contains("Implementation")), It.IsAny<CancellationToken>()), Times.Once());
        _mockGitWorkflowService.Verify(x => x.CommitChangesAsync(It.IsAny<WorkflowContext>(), It.Is<string>(s => s.Contains("Documentation updates")), It.IsAny<CancellationToken>()), Times.Once());
        _mockGitWorkflowService.Verify(x => x.MergeToMainAsync(It.IsAny<WorkflowContext>(), It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task ExecuteAsync_LegacyStepsWithNullRole_Completes()
    {
        // Arrange: pre-Role-vintage data — step rows carry identity only in BuiltInStepName (Role = NULL), as in seeded DBs.
        using var db = await _fixture.Database.DbFactory.CreateDbContextAsync();
        var steps = await db.WorkflowStepDefinitions.ToListAsync();
        foreach (var s in steps)
        {
            s.Role = null;
            s.BuiltInStepName = s.Name;   // production rows carry the built-in name alongside Role-less identity
        }
        await db.SaveChangesAsync();

        try
        {
            _mockAgentRuntime
                .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "OK" });

            var service = BuildService();
            var issue = NewIssue("Legacy Null Roles");

            // Act: planner → worker → reviewer (approved) → documenter — roles must resolve from BuiltInStepName.
            await service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>());

            using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
            Assert.Equal(WorkflowStatus.Completed, (await dbCheck.WorkflowRuns.FirstAsync(r => r.RemoteIssueId == issue.RemoteIssueId)).Status);
        }
        finally
        {
            // Restore canonical roles — the fixture is shared across the class.
            using var dbRestore = await _fixture.Database.DbFactory.CreateDbContextAsync();
            foreach (var s in await dbRestore.WorkflowStepDefinitions.ToListAsync())
            {
                s.Role = s.Name switch
                {
                    "Planner" => PromptRole.Planner,
                    "Worker" => PromptRole.Worker,
                    "Reviewer" => PromptRole.Reviewer,
                    "Documentation" => PromptRole.Documenter,
                    _ => null,
                };
                s.BuiltInStepName = null;   // fixture rows never carried a built-in name
            }
            await dbRestore.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task ExecuteAsync_ReportsStepBoundaryStages()
    {
        // Arrange: approve on first pass; capture every progress report in order.
        var reports = new List<(string Message, WorkflowStage Stage)>();
        _mockAgentRuntime
            .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "OK" });
        _mockProgressService
            .Setup(x => x.Report(It.IsAny<WorkflowContext>(), It.IsAny<string>(), It.IsAny<WorkflowStage>(), It.IsAny<WorkflowEventType>()))
            .Callback((WorkflowContext _, string message, WorkflowStage stage, WorkflowEventType _) => reports.Add((message, stage)));

        var service = BuildService();
        var issue = NewIssue("Boundary Stages");

        // Act: planner → worker → reviewer (approved) → documenter.
        await service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>());

        // Assert: step-boundary events carry the stages the execution window's CurrentStage binds to.
        var stepStages = reports
            .Where(r => r.Stage is WorkflowStage.Planning or WorkflowStage.Coding or WorkflowStage.Reviewing or WorkflowStage.Documentation)
            .Select(r => (r.Message, r.Stage))
            .ToList();
        Assert.Equal(new (string, WorkflowStage)[]
        {
            ("Starting Planner step", WorkflowStage.Planning),
            ("Worker run 1", WorkflowStage.Coding),
            ("Starting Worker step", WorkflowStage.Coding),
            ("Starting Reviewer step", WorkflowStage.Reviewing),
            ("Starting Documentation step", WorkflowStage.Documentation),
        }, stepStages);
    }

    [Fact]
    public async Task ExecuteAsync_AgentThrows_IssueFailsAndRethrows()
    {
        // Arrange: planner succeeds, worker agent throws.
        _mockAgentRuntime
            .SetupSequence(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "Plan." })
            .ThrowsAsync(new Exception("Simulated failure during agent execution"));

        var service = BuildService();
        var issue = NewIssue("Failing Issue");

        // Act & Assert: per-issue exception is re-thrown after the run entity persists as Failed.
        await Assert.ThrowsAsync<Exception>(() =>
            service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>())
        );

        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        var runEntity = await dbCheck.WorkflowRuns.FirstOrDefaultAsync(r => r.RemoteIssueId == issue.RemoteIssueId);
        Assert.NotNull(runEntity);
        Assert.Equal(WorkflowStatus.Failed, runEntity!.Status);
    }

    [Fact]
    public async Task ReviewerRejection_RetriesWorkerWithAppendedOriginalPrompt()
    {
        // Arrange: scripted per role. Worker runs twice; reviewer rejects once with feedback text.
        const string rejectedText = "REJECTED due to missing tests.";

        // Flow with docs enabled: planner -> worker -> reviewer(reject) -> worker(feedback appended) -> reviewer(approve) -> documenter.
        var responsesA = new Queue<string>(["Plan X.", "Work v1.", rejectedText, "Work v2.", "LGTM", "Doc."]);

        _mockAgentRuntime
            .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .Callback((AgentExecutionRequestModel req, CancellationToken ct) => _capturedPrompts.Add(req.FullPrompt))
            .Returns(() => Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = responsesA.Dequeue() }));

        var service = BuildService();
        var issue = NewIssue("Retry Issue");

        // Act: P → W → R(reject) → W2 (original prompt + "\n\n" + reviewer response appended) → R(approve).
        await service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>());

        // Assert: exactly 6 agent calls (doc step after approval); second worker prompt is the first one with feedback appended.
        var prompts = _capturedPrompts.ToList();
        Assert.Equal(6, prompts.Count);
        Assert.Equal($"{prompts[1]}\n\n{rejectedText}", prompts[3]);

        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        Assert.Equal(WorkflowStatus.Completed, (await dbCheck.WorkflowRuns.FirstAsync(r => r.RemoteIssueId == issue.RemoteIssueId)).Status);

        // Two implementation commits (one per worker run) + one documentation commit; merge once.
        _mockGitWorkflowService.Verify(x => x.CommitChangesAsync(It.IsAny<WorkflowContext>(), It.Is<string>(s => s.Contains("Implementation")), It.IsAny<CancellationToken>()), Times.Exactly(2));
        _mockGitWorkflowService.Verify(x => x.CommitChangesAsync(It.IsAny<WorkflowContext>(), It.Is<string>(s => s.Contains("Documentation updates")), It.IsAny<CancellationToken>()), Times.Once());
        _mockGitWorkflowService.Verify(x => x.MergeToMainAsync(It.IsAny<WorkflowContext>(), It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task ReviewerAlwaysRejects_ExhaustsWorkerRetries_FailsIssue()
    {
        // Arrange: reviewer never approves; fixture Worker step has RetryCount = 3.
        const string alwaysRejected = "REJECTED no matter what.";

        // Worker runs once + RetryCount times; every review rejects -> retry cap exceeded -> issue fails and re-throws.
        var responsesB = new Queue<string>(["Plan.", "Work v1.", alwaysRejected, "Work v2.", alwaysRejected, "Work v3.", alwaysRejected, "Work v4.", alwaysRejected]);

        _mockAgentRuntime
            .Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = responsesB.Dequeue() }));

        var service = BuildService();
        var issue = NewIssue("Cap Issue");

        // Act & Assert: worker runs 1 + RetryCount times, then the issue fails and re-throws.
        var ex = await Assert.ThrowsAsync<Exception>(() =>
            service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>())
        );
        Assert.Contains("after 3 retries", ex.Message);

        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        Assert.Equal(WorkflowStatus.Failed, (await dbCheck.WorkflowRuns.FirstAsync(r => r.RemoteIssueId == issue.RemoteIssueId)).Status);

        // No merge after cap exhaustion.
        _mockGitWorkflowService.Verify(x => x.MergeToMainAsync(It.IsAny<WorkflowContext>(), It.IsAny<CancellationToken>()), Times.Never());
    }
}
