using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class GitOrchestrationTests : IClassFixture<WorkflowFixture>
{
    private readonly WorkflowFixture _fixture;
    private readonly Mock<IRepositoryService> _mockGitService;
    private readonly Mock<IAgentRuntime> _mockAgentRuntime;
    private readonly Mock<IGitWorkflowService> _mockGitWorkflowService;
    private readonly Mock<IWorkflowLogger> _mockLogger;
    private readonly Mock<IProgress<AgentProgressEventModel>> _mockProgress;
    private readonly Mock<IWorkflowProgressService> _mockProgressService;

    public GitOrchestrationTests(WorkflowFixture fixture)
    {
        _fixture = fixture;
        _mockGitService = new Mock<IRepositoryService>();
        _mockAgentRuntime = new Mock<IAgentRuntime>();
        _mockGitWorkflowService = new Mock<IGitWorkflowService>();
        _mockLogger = new Mock<IWorkflowLogger>();
        _mockProgress = new Mock<IProgress<AgentProgressEventModel>>();
        _mockProgressService = new Mock<IWorkflowProgressService>();
    }

    [Fact]
    public async Task ExecuteAsync_GitEnabled_CreatesBranchAtStart()
    {
        // Arrange
        var projectModel = _fixture.SeededProject;
        projectModel.EnableGit = true; 

        var issue = new IssueModel { RemoteIssueId = $"ISSUE-BRANCH-{Guid.NewGuid()}", Title = "Branch Test" };

        _mockAgentRuntime.Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "Success" });

        _mockGitService
            .Setup(x => x.CreateBranchAsync(It.IsAny<string>(), It.IsAny<ProjectModel>()))
            .Returns(Task.CompletedTask);
        _mockGitService
            .Setup(x => x.CheckoutBranchAsync(It.IsAny<string>(), It.IsAny<ProjectModel>()))
            .Returns(Task.FromResult("BaseSha"));

        var service = new WorkflowService(
            gitService: _mockGitService.Object,
            dbFactory: _fixture.Database.DbFactory,
            agentRuntime: _mockAgentRuntime.Object,
            gitWorkflowService: _mockGitWorkflowService.Object,
            logger: _mockLogger.Object,
            progressService: _mockProgressService.Object
        );

        // Act
        await service.ExecuteAsync(projectModel, new List<IssueModel> { issue }, new Dictionary<string, string>());

        // Assert
        _mockGitWorkflowService.Verify(x => x.CreateFeatureBranchAsync(It.IsAny<WorkflowContext>(), It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task ExecuteAsync_MidLoopCommitAfterWorker()
    {
        // Arrange: Workflow (Planner -> Worker -> Reviewer) to trigger commit after worker
        var projectModel = _fixture.SeededProject;
        projectModel.EnableGit = true; 

        var issue = new IssueModel { RemoteIssueId = $"ISSUE-COMMIT-{Guid.NewGuid()}", Title = "Commit Test" };

        _mockAgentRuntime.Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "Success" });

        _mockGitService.Setup(x => x.CreateBranchAsync(It.IsAny<string>(), It.IsAny<ProjectModel>())).Returns(Task.CompletedTask);
   
        _mockGitService.Setup(x => x.CheckoutBranchAsync(It.IsAny<string>(), It.IsAny<ProjectModel>())).Returns(Task.FromResult("Sha"));

        var service = new WorkflowService(
            gitService: _mockGitService.Object,
            dbFactory: _fixture.Database.DbFactory,
            agentRuntime: _mockAgentRuntime.Object,
            gitWorkflowService: _mockGitWorkflowService.Object,
            logger: _mockLogger.Object,
            progressService: _mockProgressService.Object
        );
        service.StepDefinitions = new List<WorkflowStepDefinitionModel> {
            new WorkflowStepDefinitionModel { Name = "Planner", Type = WorkflowStepType.Agent, Role = PromptRole.Planner, Order = 1 },
            new WorkflowStepDefinitionModel { Name = "Worker", Type = WorkflowStepType.Agent, Role = PromptRole.Worker, Order = 2},
            new WorkflowStepDefinitionModel { Name = "Reviewer", Type = WorkflowStepType.Agent, Role = PromptRole.Reviewer, Order = 3}
        };
        // Act: Execute the seeded workflow (Planner -> Worker) - with Reviewer to trigger commit after worker
        await service.ExecuteAsync(projectModel, new List<IssueModel> { issue }, new Dictionary<string, string>());

        // Assert
        _mockGitWorkflowService.Verify(x => x.CommitChangesAsync(It.IsAny<WorkflowContext>(), It.Is<string>(s => s.Contains("Implementation")), It.IsAny<CancellationToken>()), Times.AtLeastOnce());
    }

  
}