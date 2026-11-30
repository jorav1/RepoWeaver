using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;
using RepoWeaver.Services;
using RepoWeaver.Interfaces;
using Xunit;

namespace RepoWeaver.Tests
{
    public class WorkflowServiceComprehensiveTests : IClassFixture<WorkflowFixture>
    {
        private readonly WorkflowFixture _fixture;
        private readonly Mock<IRepositoryService> _mockGitService = new();
        private readonly Mock<IAgentRuntime> _mockAgentRuntime = new();
        private readonly Mock<IGitWorkflowService> _mockGitWorkflowService = new();
        private readonly Mock<IWorkflowLogger> _mockLogger = new();
        private readonly Mock<IWorkflowProgressService> _mockProgressService = new();

        public WorkflowServiceComprehensiveTests(WorkflowFixture fixture) => _fixture = fixture;

        // --- Helpers (Inner class to avoid namespace issues) ---

        private sealed class MockAgentRuntime : IAgentRuntime
        {
            public Queue<string> Responses { get; } = new();
            public List<AgentExecutionRequestModel> Requests { get; } = new();
            public event EventHandler<AgentProgressEventModel>? Progress;

            public Task<AgentExecutionResultModel> ExecuteAsync(
                AgentExecutionRequestModel request,
                CancellationToken cancellationToken)
            {
                Requests.Add(request);
                return Task.FromResult(new AgentExecutionResultModel
                {
                    Success = true,
                    RawOutput = Responses.Dequeue()
                });
            }
        }

        private WorkflowService CreateService(IAgentRuntime runtime) => new(_mockGitService.Object, _fixture.Database.DbFactory, runtime, _mockGitWorkflowService.Object, _mockLogger.Object, _mockProgressService.Object);

        // --- Tests ---

        [Fact]
        public async Task ExecuteAsync_SuccessfulRun_PersistsAllEventsAndFinalStatus()
        {
            var projectModel = _fixture.SeededProject;
            projectModel.EnableGit = false; // git orchestration is covered by GitOrchestrationTests
            var issue = new IssueModel { RemoteIssueId = $"ISSUE-SUCCESS-{Guid.NewGuid()}", Title = "Test Success" };

            _mockAgentRuntime.Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AgentExecutionResultModel { Success = true, RawOutput = "Done." });

            var service = CreateService(_mockAgentRuntime.Object);
            await service.ExecuteAsync(projectModel, new List<IssueModel> { issue }, new Dictionary<string, string>());

            using (var dbCheck = _fixture.Database.CreateContext())
            {
                var runEntity = await dbCheck.WorkflowRuns.FirstOrDefaultAsync(r => r.RemoteIssueId == issue.RemoteIssueId);
                Assert.NotNull(runEntity);
                Assert.Equal(WorkflowStatus.Completed, runEntity!.ToModel().Status);

                var eventCount = await dbCheck.WorkflowEvents.CountAsync(e => e.WorkflowRunId == runEntity.Id);
                Assert.True(eventCount > 0, "Expected workflow events to be persisted for the successful run.");
            }
        }

        [Fact]
        public async Task ExecuteAsync_FailedMidway_PersistsPartialEventsAndFinalStatus()
        {
            var projectModel = _fixture.SeededProject;
            projectModel.EnableGit = false;
            var issue = new IssueModel { RemoteIssueId = $"ISSUE-FAIL-{Guid.NewGuid()}", Title = "Test Fail" };

            _mockAgentRuntime.Setup(x => x.ExecuteAsync(It.IsAny<AgentExecutionRequestModel>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("Simulated Failure"));

            var service = CreateService(_mockAgentRuntime.Object);
            await Assert.ThrowsAsync<Exception>(async () => await service.ExecuteAsync(projectModel, new List<IssueModel> { issue }, new Dictionary<string, string>()));

            using (var dbCheck = _fixture.Database.CreateContext())
            {
                var runEntity = await dbCheck.WorkflowRuns.FirstOrDefaultAsync(r => r.RemoteIssueId == issue.RemoteIssueId);
                Assert.NotNull(runEntity);
                Assert.Equal(WorkflowStatus.Failed, runEntity!.ToModel().Status);
            }
        }

        [Fact]
        public async Task ExecuteAsync_ReviewerRejection_RetriesWorkerWithFeedback()
        {
            var projectModel = _fixture.SeededProject;
            projectModel.EnableGit = false; // git orchestration is covered by GitOrchestrationTests
            var issue = new IssueModel { RemoteIssueId = $"REJECT-{Guid.NewGuid():N}", Title = "Retry Test" };

            const string reviewerFeedback = "VERDICT REJECTED: fix the failing test before approving.";
            var mockRuntime = new MockAgentRuntime();
            // Planner, Worker(run 1), Reviewer(rejects), Worker(run 2 with feedback appended), Reviewer(approves), Documenter.
            mockRuntime.Responses.Enqueue("Plan for {IssueTitle}.");
            mockRuntime.Responses.Enqueue("Implementation A.");
            mockRuntime.Responses.Enqueue(reviewerFeedback);
            mockRuntime.Responses.Enqueue("Implementation B, incorporating the reviewer's note.");
            mockRuntime.Responses.Enqueue("APPROVED - no issues found.");
            mockRuntime.Responses.Enqueue("Docs written to {WikiFolder}.");

            var service = CreateService(mockRuntime);
            await service.ExecuteAsync(projectModel, new List<IssueModel> { issue }, new Dictionary<string, string>(), "Test Default Workflow");

            Assert.Equal(6, mockRuntime.Requests.Count); // worker retried exactly once after rejection
            Assert.Contains(reviewerFeedback, mockRuntime.Requests[3].FullPrompt); // retry prompt carries reviewer response

            using (var dbCheck = _fixture.Database.CreateContext())
            {
                var runEntity = await dbCheck.WorkflowRuns.FirstOrDefaultAsync(r => r.RemoteIssueId == issue.RemoteIssueId);
                Assert.NotNull(runEntity);
                Assert.Equal(WorkflowStatus.Completed, runEntity!.ToModel().Status);
            }
        }

        [Fact]
        public async Task ExecuteAsync_AmbiguousReviewOutput_HandlesGracefully()
        {
            var projectModel = _fixture.SeededProject;
            projectModel.EnableGit = false; // git orchestration is covered by GitOrchestrationTests
            var issue = new IssueModel { RemoteIssueId = $"AMBIGUOUS-{Guid.NewGuid():N}", Title = "Ambiguity Test" };

            const string noisyRejection = "The decision is REJECTED and we are done.";
            var mockRuntime = new MockAgentRuntime();
            // Planner, Worker(run 1), Reviewer(noisy text that still contains the rejection marker),
            // Worker(run 2), Reviewer(approves with clean output), Documenter.
            mockRuntime.Responses.Enqueue("Plan for {IssueTitle}.");
            mockRuntime.Responses.Enqueue("Implementation A.");
            mockRuntime.Responses.Enqueue(noisyRejection);
            mockRuntime.Responses.Enqueue("Implementation B, incorporating the reviewer's note.");
            mockRuntime.Responses.Enqueue("{\"Decision\":\"APPROVED\"} - ship it.");
            mockRuntime.Responses.Enqueue("Docs written to {WikiFolder}.");

            var service = CreateService(mockRuntime);
            await service.ExecuteAsync(projectModel, new List<IssueModel> { issue }, new Dictionary<string, string>(), "Test Default Workflow");

            Assert.Equal(6, mockRuntime.Requests.Count); // ambiguous text still parsed as one rejection + retry
        }
    }
}
