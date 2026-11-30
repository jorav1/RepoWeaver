using System;
using System.Collections.ObjectModel;
using System.Linq;
using Moq;
using RepoWeaver.Interfaces;
using RepoWeaver.Data;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class WorkflowSessionTests
{
    private static ProjectModel NewProject(string name) => new() { Name = name };

    private static IssueModel NewIssue(Guid id, string title) => new() { Id = id, Title = title };

    // A-4's orchestration deps — inert here; the execution loop is covered by WorkflowSessionExecutionTests.

    private static (IProjectSessionService Prompts, IWorkflowService Workflow, IIssueService Issues, IPullRequestService PullRequests) NewInertServices() =>
        (Mock.Of<IProjectSessionService>(), Mock.Of<IWorkflowService>(), Mock.Of<IIssueService>(), Mock.Of<IPullRequestService>());

    [Fact]
    public void Ctor_CapturesSnapshotAtConstruction_NeverReReadAfterwards()
    {
        // Arrange — the window hands in exactly what it was spawned with.
        var project = NewProject("A");
        var a = NewIssue(Guid.NewGuid(), "one");
        var b = NewIssue(Guid.NewGuid(), "two");
        var source = new ObservableCollection<IssueModel> { a, b };

        // Act — capture at construction; then mutate the live collection behind its back.
        // real tracker: the ctor self-registers into it (semantics covered by SessionTrackerTests)
        var tracker = new WorkflowSessionTracker();

        var svcs = NewInertServices();

        var session = new WorkflowSession(project, source, "Default Workflow", tracker, svcs.Prompts, svcs.Workflow, svcs.Issues, svcs.PullRequests);
        source.Add(NewIssue(Guid.NewGuid(), "late"));
        source.RemoveAt(0);   // reorder/remove after open must not reach in

        // Assert — snapshot is frozen: same project instance, original ordered set only.
        Assert.True(ReferenceEquals(session.Project, project));
        Assert.Equal(new[] { a.Title, b.Title }, session.Issues.Select(i => i.Title).ToArray());
    }

    [Fact]
    public void Ctor_CapturesWorkflowName_AndStartsPending()
    {
        var tracker = new WorkflowSessionTracker();

        var svc2 = NewInertServices();

        var session = new WorkflowSession(NewProject("A"), Array.Empty<IssueModel>(), "My Flow", tracker, svc2.Prompts, svc2.Workflow, svc2.Issues, svc2.PullRequests);

        Assert.Equal("My Flow", session.WorkflowName);
        Assert.Equal(WorkflowStatus.Pending, session.State);
        Assert.Null(session.Cts);   // no token until a run starts
    }
}
