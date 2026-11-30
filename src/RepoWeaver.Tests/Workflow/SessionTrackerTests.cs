using System;
using Moq;
using RepoWeaver.Interfaces;
using RepoWeaver.Data;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class SessionTrackerTests
{
    // Sessions with inert orchestration services + the real tracker: this suite tests register/unregister semantics only.

    private static ProjectModel NewProject(string name) => new() { Name = name };

    // A-4's service deps — never touched here, so inert Moq stubs.

    private static WorkflowSession Build(IWorkflowSessionTracker tracker) => new(
        NewProject("A"), Array.Empty<IssueModel>(), "My Flow", tracker,
        Mock.Of<IProjectSessionService>(), Mock.Of<IWorkflowService>(), Mock.Of<IIssueService>(), Mock.Of<IPullRequestService>());


    [Fact]
    public void Ctor_SelfRegistersSession_AndRaisesChanged()
    {
        var raised = 0;
        var tracker = new WorkflowSessionTracker();
        tracker.Changed += (s, e) => raised++;   // attach before construction: the ctor's register must be observable

        using var session = Build(tracker);

        Assert.Single(tracker.Sessions, session);   // exactly this one live session — how the status bar gets its list
        Assert.Equal(1, raised);                   // self-registration fired Changed once at construction
    }

    [Fact]
    public void ReRegister_IsIdempotent_NoDuplicateNoFire()
    {
        var tracker = new WorkflowSessionTracker();
        using var session = Build(tracker);

        int raised = 0;   // attach after the ctor's register fired, so this counts only later events
        tracker.Changed += (s, e) => raised++;

        // Act — explicit re-register of a session that is already live.
        tracker.Register(session);

        Assert.Single(tracker.Sessions, session);   // no duplicate entry for the status bar to double-count
        Assert.Equal(0, raised);                   // add/remove AND state change fire; a no-op re-add fires nothing
    }

    [Fact]
    public void Unregister_RemovesSession_AndRaisesChanged()
    {
        var tracker = new WorkflowSessionTracker();
        using var session = Build(tracker);

        int raised = 0;   // attach after the ctor's register fired, so this counts only later events
        tracker.Changed += (s, e) => raised++;

        // Act — explicit unregister.
        tracker.Unregister(session);

        Assert.Empty(tracker.Sessions);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void Unregister_Twice_IsIdempotent_NoThrowNoFire()
    {
        var tracker = new WorkflowSessionTracker();
        using var session = Build(tracker);

        int raised = 0;   // attach after the ctor's register fired, so this counts only later events
        tracker.Changed += (s, e) => raised++;

        // Act — unregister twice: removal happens once.
        tracker.Unregister(session);
        tracker.Unregister(session);

        Assert.Empty(tracker.Sessions);
        Assert.Equal(1, raised);   // one real remove fires; the no-op second call does not
    }

    [Fact]
    public void StateChange_RaisesChanged_WithoutListMutation()
    {
        var tracker = new WorkflowSessionTracker();
        using var session = Build(tracker);

        int raised = 0;   // attach after the ctor's register fired, so this counts only later events
        tracker.Changed += (s, e) => raised++;

        Assert.Single(tracker.Sessions, session);

        // Act — a state transition on an already-registered session re-fires Changed. Same-value re-set fires nothing.
        session.SetState(WorkflowStatus.Running);
        session.SetState(WorkflowStatus.Running);   // no-op: only real transitions fire

        Assert.Equal(1, raised);                    // exactly one — from the Pending→Running move
        Assert.Single(tracker.Sessions, session);   // list untouched by state moves
    }
}
