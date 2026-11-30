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
using RepoWeaver.Services;

namespace RepoWeaver.Tests;

public class WorkflowIntegrationDeepDiveTests : IClassFixture<WorkflowFixture>
{
    private readonly WorkflowFixture _fixture;
    private readonly Mock<IRepositoryService> _mockGitService = new();
    private readonly Mock<IAgentRuntime> _mockAgentRuntime = new();
    private readonly Mock<IGitWorkflowService> _mockGitWorkflowService = new();
    private readonly Mock<IWorkflowLogger> _mockLogger = new();
    private readonly Mock<IWorkflowProgressService> _mockProgressService = new();

    public WorkflowIntegrationDeepDiveTests(WorkflowFixture fixture) => _fixture = fixture;

    [Fact]
    public async Task ExecuteAsync_VariableLifecycle_PassesDataBetweenSteps()
    {
        // Arrange: Planner -> Worker outputs 'Step1Data'. Reviewer uses '{{Step1Data}}' in its prompt via interpolation.
        var projectModel = _fixture.SeededProject;
        var issue = new IssueModel { RemoteIssueId = $"VAR-{Guid.NewGuid()}", Title = "Var Test" };

        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        await dbCheck.WorkflowDefinitions.ExecuteDeleteAsync();
        await dbCheck.PromptTemplates.ExecuteDeleteAsync();
        await dbCheck.WorkflowStepDefinitions.ExecuteDeleteAsync();
        await dbCheck.PromptVariableDefinitions.ExecuteDeleteAsync();

        var workflowDef = new WorkflowDefinitionEntity 
        { 
            Id = Guid.NewGuid(), ProjectId = projectModel.Id, Name = "VarWorkflow", IsActive = true, Updated = DateTime.UtcNow, Created = DateTime.UtcNow
        };
        dbCheck.WorkflowDefinitions.Add(workflowDef);

        var tplPlan = new PromptTemplateEntity { Content = "Planned.", Role = PromptRole.Planner };
        dbCheck.PromptTemplates.Add(tplPlan);
        dbCheck.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity 
            { Name = "S0", Type = WorkflowStepType.Agent, Order = 1, Role = PromptRole.Planner,
              WorkflowDefinitionId = workflowDef.Id, PromptTemplateId = tplPlan.Id });

        var template1 = new PromptTemplateEntity { Content = "Start", Role = PromptRole.Worker };
        dbCheck.PromptTemplates.Add(template1);
        dbCheck.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity 
            { 
                Name = "S1", Type = WorkflowStepType.Agent, Order = 2, Role = PromptRole.Worker, 
                WorkflowDefinitionId = workflowDef.Id, PromptTemplateId = template1.Id, OutputVariable = "Step1Data" 
        });

        var template2 = new PromptTemplateEntity { Content = "Review this data: {{Step1Data}}", Role = PromptRole.Reviewer };
        dbCheck.PromptTemplates.Add(template2);
        dbCheck.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity 
                { 
                    Name = "S2", Type = WorkflowStepType.Agent, Order = 3, Role = PromptRole.Reviewer, 
                    WorkflowDefinitionId = workflowDef.Id, PromptTemplateId = template2.Id 
                });

        var variableDef = new PromptVariableDefinitionEntity { ProjectId = projectModel.Id, Name = "Step1Data", Type = PromptVariableType.UserEditable };
        dbCheck.PromptVariableDefinitions.Add(variableDef);
        dbCheck.PromptTemplateVariables.Add(new PromptTemplateVariableEntity { PromptTemplateId = template2.Id, PromptVariableDefinitionId = variableDef.Id });

            await dbCheck.SaveChangesAsync();

        string capturedPromptForStep2 = string.Empty;
        var responses = new Queue<Task<AgentExecutionResultModel>>(new[]
        {
            Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "Planned." }), 
            Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "HelloFromStep1" })
        });

        _mockAgentRuntime.Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .Returns(() => responses.Count > 0 ? responses.Dequeue() : Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "Approved." }))
            .Callback<AgentExecutionRequestModel, CancellationToken>((req, ct) => {
                if (req.FullPrompt != null && req.FullPrompt.Contains("Review this data:")) 
                    capturedPromptForStep2 = req.FullPrompt;
            });

        var service = new WorkflowService(gitService: _mockGitService.Object, dbFactory: _fixture.Database.DbFactory, agentRuntime: _mockAgentRuntime.Object, gitWorkflowService: _mockGitWorkflowService.Object, logger: _mockLogger.Object, progressService: _mockProgressService.Object);

        // Act
        await service.ExecuteAsync(projectModel, new List<IssueModel> { issue }, new Dictionary<string, string>(), "VarWorkflow");

        // Assert: Check if the second agent's prompt contained the value from the first agent's output
        Assert.Contains("HelloFromStep1", capturedPromptForStep2);
    }

    [Fact]
    public async Task ExecuteAsync_IssueFailure_AbortsRemainingIssues_AndRethrows()
    {
        // Arrange: three issues [ok / crash / ok] — the service fails fast by design: issue2's Planner crash rethrows out of ExecuteAsync, so issue3 is never processed.
        var projectModel = _fixture.SeededProject;
        var issue1 = new IssueModel { RemoteIssueId = "B-OK-1", Title = "Ok" };
        var issue2 = new IssueModel { RemoteIssueId = "B-FAIL-2", Title = "Fail Me" };
        var issue3 = new IssueModel { RemoteIssueId = "B-OK-3", Title = "Ok Again" };

        // Per-issue sequence under the canonical flow (Planner -> Worker -> Reviewer): 
        // issue1 consumes three results and completes; issue2 crashes on its Planner call.
        var responses = new Queue<Task<AgentExecutionResultModel>>(new[]
        {
            Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "S1-OK" }),
            Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "S2-OK" }),
            Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "LGTM" }),
            Task.FromException<AgentExecutionResultModel>(new Exception("CRASH")),
            Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "S1-OK" }),
            Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "S2-OK" })
        });

        _mockAgentRuntime.Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .Returns(() => responses.Dequeue());

        using (var db = await _fixture.Database.DbFactory.CreateDbContextAsync())
        {
            db.WorkflowDefinitions.RemoveRange(db.WorkflowDefinitions);
            db.PromptTemplates.RemoveRange(db.PromptTemplates);
            db.WorkflowStepDefinitions.RemoveRange(db.WorkflowStepDefinitions);
            db.PromptVariableDefinitions.RemoveRange(db.PromptVariableDefinitions);
            db.PromptTemplateVariables.RemoveRange(db.PromptTemplateVariables);

            var workflowDef = new WorkflowDefinitionEntity { Id = Guid.NewGuid(), ProjectId = projectModel.Id, Name = "BatchWorkflow", IsActive = true };
            db.WorkflowDefinitions.Add(workflowDef);

            var tplP = new PromptTemplateEntity { Content = "Test", Role = PromptRole.Planner };
            var tplW = new PromptTemplateEntity { Content = "Test", Role = PromptRole.Worker };
            var tplR = new PromptTemplateEntity { Content = "LGTM", Role = PromptRole.Reviewer };
            db.PromptTemplates.AddRange(tplP, tplW, tplR);

            db.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity { Name = "S0", Type = WorkflowStepType.Agent, Order = 1, Role = PromptRole.Planner, WorkflowDefinitionId = workflowDef.Id, PromptTemplateId = tplP.Id });
            db.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity { Name = "S1", Type = WorkflowStepType.Agent, Order = 2, Role = PromptRole.Worker, WorkflowDefinitionId = workflowDef.Id, PromptTemplateId = tplW.Id });
            db.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity { Name = "S2", Type = WorkflowStepType.Agent, Order = 3, Role = PromptRole.Reviewer, WorkflowDefinitionId = workflowDef.Id, PromptTemplateId = tplR.Id });

            await db.SaveChangesAsync();
        }

        var serviceWithBatchingProblem = new WorkflowService(gitService: _mockGitService.Object, dbFactory: _fixture.Database.DbFactory, agentRuntime: _mockAgentRuntime.Object, gitWorkflowService: _mockGitWorkflowService.Object, logger: _mockLogger.Object, progressService: _mockProgressService.Object);

        // Act & Assert
        await Assert.ThrowsAsync<Exception>(async () => 
            await serviceWithBatchingProblem.ExecuteAsync(projectModel, new List<IssueModel> { issue1, issue2, issue3 }, new Dictionary<string, string>(), "BatchWorkflow")
        );

        using var finalDb = await _fixture.Database.DbFactory.CreateDbContextAsync();
        var runs = await finalDb.WorkflowRuns.Where(r => r.RemoteIssueId == issue1.RemoteIssueId || r.RemoteIssueId == issue2.RemoteIssueId).ToListAsync();

        Assert.Contains(runs, r => r.RemoteIssueId == issue1.RemoteIssueId && r.Status == WorkflowStatus.Completed);

        // Fail-fast contract (ExecuteAsync rethrows on failure): no run row is ever opened for issue3.
        Assert.False(await finalDb.WorkflowRuns.AnyAsync(r => r.RemoteIssueId == issue3.RemoteIssueId));
    }

    [Fact]
    public async Task ExecuteAsync_AgentReturnsSuccessFalse_ShouldFailWorkflow()
    {
        // Arrange: Test behavior when Agent returns Success = false but no exception is thrown (Blindspot)
        var projectModel = _fixture.SeededProject;
        var issue = new IssueModel { RemoteIssueId = "FAIL-FALSE", Title = "Failure False" };

        _mockAgentRuntime.Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentExecutionResultModel { Success = false, RawOutput = "I failed intentionally"});

        using (var db = await _fixture.Database.DbFactory.CreateDbContextAsync())
        {
             db.WorkflowDefinitions.RemoveRange(db.WorkflowDefinitions);
             await db.PromptTemplates.ExecuteDeleteAsync();   // persist before re-seeding: Role has a unique index
             db.WorkflowStepDefinitions.RemoveRange(db.WorkflowStepDefinitions);
             db.PromptVariableDefinitions.RemoveRange(db.PromptVariableDefinitions);
             db.PromptTemplateVariables.RemoveRange(db.PromptTemplateVariables);
        }

        var workflowDef = new WorkflowDefinitionEntity { Id = Guid.NewGuid(), ProjectId = projectModel.Id, Name = "FailFalseWorkflow", IsActive = true };
        using (var db2 = await _fixture.Database.DbFactory.CreateDbContextAsync())
        {
            var ttp = new PromptTemplateEntity { Content = "Test", Role = PromptRole.Planner };
            var ttw = new PromptTemplateEntity { Content = "Test", Role = PromptRole.Worker };
            var ttr = new PromptTemplateEntity { Content = "LGTM", Role = PromptRole.Reviewer };
            db2.PromptTemplates.AddRange(ttp, ttw, ttr);

            db2.WorkflowDefinitions.Add(workflowDef);
            db2.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity { Name = "S0", Type = WorkflowStepType.Agent, Order = 1, Role = PromptRole.Planner, WorkflowDefinitionId = workflowDef.Id, PromptTemplateId = ttp.Id });
            db2.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity { Name = "S1", Type = WorkflowStepType.Agent, Order = 2, Role = PromptRole.Worker, WorkflowDefinitionId = workflowDef.Id, PromptTemplateId = ttw.Id });
            db2.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity { Name = "S2", Type = WorkflowStepType.Agent, Order = 3, Role = PromptRole.Reviewer, WorkflowDefinitionId = workflowDef.Id, PromptTemplateId = ttr.Id });

            await db2.SaveChangesAsync();
        }

        var service = new WorkflowService(gitService: _mockGitService.Object, dbFactory: _fixture.Database.DbFactory, agentRuntime: _mockAgentRuntime.Object, gitWorkflowService: _mockGitWorkflowService.Object, logger: _mockLogger.Object, progressService: _mockProgressService.Object);

        // Act
        _ = await Assert.ThrowsAsync<Exception>(async () =>
            await service.ExecuteAsync(projectModel, new List<IssueModel> { issue }, new Dictionary<string, string>(), "FailFalseWorkflow"));

        // Assert: Assuming failure to execute means workflow should be marked as failed/aborted
        using var finalDb = await _fixture.Database.DbFactory.CreateDbContextAsync();
        var runs = await finalDb.WorkflowRuns.Where(r => r.RemoteIssueId == issue.RemoteIssueId).ToListAsync();
        Assert.NotEmpty(runs);
        Assert.All(runs, r => Assert.NotEqual(WorkflowStatus.Completed, r.Status));
    }
}
