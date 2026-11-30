using System;
using System.Collections.Generic;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using Xunit;

namespace RepoWeaver.Tests;

public class ProgressRoutingTests
{
    // Collects every event a session's reporter receives — the seam per-session delivery flows through.
    private sealed class ReporterStub : IProgress<RepoWeaver.Models.AgentProgressEventModel>
    {
        public List<string> Messages { get; } = new();
        public List<AgentProgressEventModel> Events { get; } = new();

        public void Report(AgentProgressEventModel value)
        {
            Messages.Add(value.Message);
            Events.Add(value);
        }
    }

    [Fact]
    public void InterleavedReports_ReachExactlyTheirOwnSessionReporter()
    {
        // Arrange — two live sessions, each context carrying its own reporter. The logger is a no-op stand-in.
        var logger = new Mock<IWorkflowLogger>();
        var progressService = new RepoWeaver.Services.WorkflowProgressService(logger.Object);

        var sessionOne = new ReporterStub();
        var sessionTwo = new ReporterStub();
        var contextOne = new WorkflowContext { Project = new ProjectModel(), Reporter = sessionOne };
        var contextTwo = new WorkflowContext { Project = new ProjectModel(), Reporter = sessionTwo };

        // Act — interleaved reports, as two concurrent runs would be.
        progressService.Report(contextOne, "a1", Data.WorkflowStage.None, Data.WorkflowEventType.Log);
        progressService.Report(contextTwo, "b1", WorkflowStage.None, WorkflowEventType.Log);
        progressService.Report(contextOne, "a2", WorkflowStage.None, WorkflowEventType.Log);

        // Assert — each event lands on exactly one session's reporter; no cross-talk.
        Assert.Equal(new[] { "a1", "a2" }, sessionOne.Messages.ToArray());
        Assert.Single(sessionTwo.Messages, "b1");
    }

    [Fact]
    public void ModelOverload_BackfillsRunFields_AndPreservesTypedActivity()
    {
        // Arrange — a session event arrives partly built (typed Pi activity included); per-run fields are empty.
        var logger = new Mock<IWorkflowLogger>();
        var progressService = new RepoWeaver.Services.WorkflowProgressService(logger.Object);

        var reporter = new ReporterStub();
        var context = new WorkflowContext { Project = new ProjectModel(), Branch = "feature/backfill", Reporter = reporter };
        var model = new AgentProgressEventModel
        {
            Message = "delta text",
            Stage = WorkflowStage.None,
            EventType = WorkflowEventType.Log,
            Activity = AgentActivity.Thinking,
            ToolName = "read",
            Success = true,
        };

        // Act — the model overload backfills what a caller can't know, and must not clobber typed fields.
        progressService.Report(context, model);

        // Assert — exactly one event reached this session's reporter, backfilled + preserved.
        var seen = Assert.Single(reporter.Events);
        Assert.Equal("feature/backfill", seen.CurrentBranch);
        Assert.Equal("delta text", seen.HistoryTitle);
        Assert.Equal(AgentActivity.Thinking, seen.Activity);
        Assert.Equal("read", seen.ToolName);
    }
}
