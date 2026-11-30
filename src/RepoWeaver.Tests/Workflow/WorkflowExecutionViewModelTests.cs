using System;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;
using RepoWeaver.ViewModels;
using Xunit;

namespace RepoWeaver.Tests;

public class WorkflowExecutionViewModelTests
{
    // Session-backed VM: raise events directly on the session (the delegate fields are test seams).
    private static (WorkflowExecutionViewModel vm, WorkflowSession session) NewVm()
    {
        var project = new ProjectModel();
        var session = new WorkflowSession(
            project,
            Array.Empty<IssueModel>(),
            "test-workflow",
            Mock.Of<IWorkflowSessionTracker>(),
            Mock.Of<IProjectSessionService>(),   // prompt source (unused: no run starts in these tests)
            Mock.Of<IWorkflowService>(),
            Mock.Of<IIssueService>(),
            Mock.Of<IPullRequestService>()
        );
        return (new WorkflowExecutionViewModel(session), session);
    }

    private static void RaiseProgress(WorkflowSession session, AgentProgressEventModel e) =>
        session.Progress?.Invoke(null, e);

    [Fact]
    public void OnProgress_InputSent_AddsFormattedLog()
    {
        var (vm, session) = NewVm();

        RaiseProgress(session, new AgentProgressEventModel { EventType = WorkflowEventType.InputSent, Message = "Some input prompt" });

        Assert.Contains("[INPUT]\nSome input prompt", vm.Logs);
    }

    [Fact]
    public void OnProgress_OutputReceived_AddsFormattedLog()
    {
        var (vm, session) = NewVm();

        RaiseProgress(session, new AgentProgressEventModel { EventType = WorkflowEventType.OutputReceived, Message = "Some output response" });

        Assert.Contains("[OUTPUT]\nSome output response", vm.Logs);
    }

    [Fact]
    public void OnProgress_NormalLog_AddsFormattedSuccessLog()
    {
        var (vm, session) = NewVm();

        RaiseProgress(session, new AgentProgressEventModel
        {
            EventType = WorkflowEventType.Log,
            Success = true,
            HistoryTitle = "Step Title",
            Message = "Action completed successfully"
        });

        Assert.Contains("[SUCCESS] Step Title: Action completed successfully", vm.Logs);
    }

    [Fact]
    public void OnProgress_NormalLog_AddsFormattedFailureLog()
    {
        var (vm, session) = NewVm();

        RaiseProgress(session, new AgentProgressEventModel
        {
            EventType = WorkflowEventType.Log,
            Success = false,
            HistoryTitle = "Step Title",
            Message = "Action failed unexpectedly"
        });

        Assert.Contains("[FAILED] Step Title: Action failed unexpectedly", vm.Logs);
    }

    [Fact]
    public void OnProgress_UsageReported_AccumulatesRunTokenTotals()
    {
        var (vm, session) = NewVm();

        RaiseProgress(session, new AgentProgressEventModel { Activity = AgentActivity.UsageReported, InputTokens = 120, OutputTokens = 34 });   // send #1 — one event per completed send.

        Assert.Equal(120L, vm.InputTokens);
        Assert.Equal(34L, vm.OutputTokens);

        RaiseProgress(session, new AgentProgressEventModel { Activity = AgentActivity.UsageReported, InputTokens = 85, OutputTokens = 6 });   // send #2 — the window total sums across every step and attempt.

        Assert.Equal(205L, vm.InputTokens);
        Assert.Equal(40L, vm.OutputTokens);

        Assert.Empty(vm.Logs);   // counters only: token events leave no log line (session frames feed live tabs)
    }

    [Fact]
    public void CommandAvailability_FollowsSessionState()
    {

        var (vm, session) = NewVm();

        // Pending: Start only.
        Assert.True(vm.CanStart);
        Assert.False(vm.CanCancel);
        Assert.False(vm.CanRetry);

        session.SetState(WorkflowStatus.Running);   // StateChanged → SyncCommands on the UI thread path (synchronous in tests)
        Assert.False(vm.CanStart);
        Assert.True(vm.CanCancel);
        Assert.False(vm.CanRetry);

        session.SetState(WorkflowStatus.Cancelled);
        Assert.False(vm.CanStart);
        Assert.False(vm.CanCancel);
        Assert.True(vm.CanRetry);
    }

    [Fact]
    public void Dispose_UnsubscribesFromSession()
    {
        var (vm, session) = NewVm();

        vm.Dispose();

        RaiseProgress(session, new AgentProgressEventModel { EventType = WorkflowEventType.InputSent, Message = "post-dispose" });
        Assert.Empty(vm.Logs);   // handler unbound — nothing lands after dispose
    }
}
