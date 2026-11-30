using System;
using System.Threading;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class WorkflowSessionExecutionTests
{
    private static ProjectModel NewProject(string name = "A") => new() { Name = name };   // Id auto-generated per instance — the guard compares by value, not reference

    private static IssueModel NewIssue(Guid id, string title) => new() { Id = id, Title = title };

    /// <summary>
    /// One session + Moq services for an orchestration test. Titles/Tokens record each ExecuteAsync call (order and token identity); when a gate is passed in, every executor awaits that shared task so the run can be held deterministically in-flight — otherwise they complete immediately.
    /// </summary>
    private sealed class Fixture(WorkflowSession session, List<string> titles, List<CancellationToken> tokens, List<string?> batchBranches, Mock<IIssueService> issueStub, Mock<IPullRequestService> prStub)
    {
        public WorkflowSession Session { get; } = session;

        /// <summary>Issue title per execute call, in order (ordering + skip-completed assertions).</summary>
        public List<string> Titles { get; } = titles;

        /// <summary>Cancellation token of each ExecuteAsync call — identity against the run's own CTS.</summary>
        public List<CancellationToken> Tokens { get; } = tokens;

        /// <summary>Batch branch handed to each ExecuteAsync call — null outside pull-request mode.</summary>
        public List<string?> BatchBranches { get; } = batchBranches;

        /// <summary>The stub pull-request service for session-end delivery verification.</summary>
        public Mock<IPullRequestService> PrStub { get; } = prStub;

        /// <summary>The stub issue service for Retry's persisted-status reads.</summary>
        public Mock<IIssueService> IssueStub { get; } = issueStub;

    }

    private static Fixture New(ProjectModel project, IReadOnlyList<IssueModel> issues, IWorkflowSessionTracker? tracker = null, TaskCompletionSource<bool>? gate = null)
    {
        var titles = new List<string>();
        var tokens = new List<CancellationToken>();
        var batchBranches = new List<string?>();

        var promptStub = new Mock<IProjectSessionService>();
        promptStub.Setup(p => p.LoadPromptsAsync()).Returns(Task.FromResult((IDictionary<string, string>)new Dictionary<string, string>()));   // captured at run start — a run cannot see mid-run prompt changes

var workflowStub = new Mock<IWorkflowService>();
workflowStub.Setup(w => w.ExecuteAsync(
            It.IsAny<ProjectModel>(), It.IsAny<IReadOnlyList<IssueModel>>(), It.IsAny<IDictionary<string, string>>(),
            It.IsAny<string?>(), It.IsAny<IProgress<AgentProgressEventModel>>(), It.IsAny<CancellationToken>(), It.IsAny<string?>()))
        .Callback((ProjectModel p, IReadOnlyList<IssueModel> list, IDictionary<string, string>? pack, string? name, IProgress<AgentProgressEventModel>? progress, CancellationToken token, string? batchBranch) =>
            { titles.Add(list[0].Title); tokens.Add(token); batchBranches.Add(batchBranch); })   // records call order + the exact token each execute got
        .Returns(gate?.Task ?? Task.CompletedTask);

var prStub = new Mock<IPullRequestService>();
var issueStub = new Mock<IIssueService>();

                return new Fixture(new WorkflowSession(project, issues, "My Flow", tracker ?? new WorkflowSessionTracker(), promptStub.Object, workflowStub.Object, issueStub.Object, prStub.Object), titles, tokens, batchBranches, issueStub, prStub);
    }

    [Fact]
    public async Task Start_ExecutesEveryIssue_InSnapshotOrder_AndCompletes()
    {
        var one = NewIssue(Guid.NewGuid(), "one");
        var two = NewIssue(Guid.NewGuid(), "two");
var fix = New(NewProject("A"), new List<IssueModel> { one, two });

// Act — one StartAsync: every issue gets its own execute call, in window order.
await fix.Session.StartAsync();

Assert.Equal(new[] { "one", "two" }, fix.Titles.ToArray());   // same order the window was spawned with
        Assert.Equal(WorkflowStatus.Completed, fix.Session.State);   // all done normally → Completed
    }

[Fact]
public async Task HardFailure_StopsTheBatch_StatesFailed_AndLogs()
{
var gate = new TaskCompletionSource<bool>();
var f = New(NewProject("A"), new List<IssueModel> { NewIssue(Guid.NewGuid(), "one"), NewIssue(Guid.NewGuid(), "two") }, gate: gate);

var lines = new List<string>();   // captures the session's Progress log — same string the window used to append
f.Session.Progress += (o, e) => lines.Add(e.Message);
var runTask = f.Session.StartAsync();     // suspends on issue one's execute — in-flight by design
gate.SetException(new InvalidOperationException("boom"));   // hard failure: non-cancel escapes the loop today and stops it
await runTask;                        // Start swallows that (legacy abort shape): state, not an exception
Assert.Equal(WorkflowStatus.Failed, f.Session.State);            // hard fail → Failed, batch stops at issue one
Assert.Single(f.Titles);                // issue two never executed — today's outer-abort behavior
        Assert.Contains("Workflow failed: boom", lines);
    }

    [Fact]
public async Task Cancel_MidRun_StopsAtNextCheckpoint_AndStatesCancelled()
{
var gate = new TaskCompletionSource<bool>();
        var f = New(NewProject("A"), new List<IssueModel> { NewIssue(Guid.NewGuid(), "one"), NewIssue(Guid.NewGuid(), "two") }, gate: gate);

// Act — cancel mid-run through the session's own CTS (exactly what Phase B wires to a Cancel button).
var runTask = f.Session.StartAsync();   // in-flight on issue one at this point; its token was captured by the stub
Assert.Equal(WorkflowStatus.Running, f.Session.State);          // observable mid-run state — the source of truth for the buttons from B onward
f.Session.Cts.Cancel();
gate.SetResult(true);                 // one's executor returns; checkpoint stops before issue two executes
await runTask;                        // no throw — cancel is cooperative state, not an exception
Assert.Equal(WorkflowStatus.Cancelled, f.Session.State);   // requested-and-unwound mid-batch: Cancelled
    Assert.Single(f.Titles);            // exactly one execute survived the loop — issue two never called
Assert.True(f.Tokens.Single() == f.Session.Cts!.Token);       // live CTS post-run (Dispose is terminal only): identity proves the executor got this run's own source
}
[Fact]
public async Task Retry_SkipsCompletedIssues_AndResumesOnRemainingOnly()
{
var one = NewIssue(Guid.NewGuid(), "one");   // id travels with the model — persisted rows match by Id, not reference
var two = NewIssue(Guid.NewGuid(), "two");
// Run 1 → Cancelled mid-run: issue one done (that's what a cancel persists), issue two never touched.
var gate = new TaskCompletionSource<bool>();
        var f = New(NewProject("A"), new List<IssueModel> { one, two }, gate: gate);

var runTask = f.Session.StartAsync();   // in-flight on issue one at this point
f.Session.Cts.Cancel();                 // cooperative stop — like test 3's shape
gate.SetResult(true);                  // let the in-flight executor return so the checkpoint can be reached
await runTask;
Assert.Equal(WorkflowStatus.Cancelled, f.Session.State);   // precondition for Retry — resume is only legal from Cancelled/Failed
var oldCts = f.Session.Cts!;             // captured before attempt 2: retry must not reuse a cancelled source
// The persisted view the retry reads through IIssueService: one's row Completed, two still open.
        var doneRow = NewIssue(one.Id, "one");
doneRow.Status = WorkflowStatus.Completed;
var pendingRow = NewIssue(two.Id, "two");   // untouched rows stay as found on open
f.IssueStub.Setup(i => i.GetIssuesAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<Guid>()))
    .Returns(Task.FromResult(new List<IssueModel> { doneRow, pendingRow }));   // persisted view: one completed, two still open
// Act — retry resumes at step 1 over what remains; no gate needed (executor's task already completes, returns immediately)
        await f.Session.RetryAsync();
Assert.Equal(WorkflowStatus.Completed, f.Session.State);   // second attempt ran clean → Completed
    Assert.NotSame(oldCts, f.Session.Cts!);   // fresh source per attempt — never resume on a cancelled token
Assert.Equal(new[] { "one", "two" }, f.Titles.ToArray());  // one ran exactly once across both attempts: the skip-completed proof (rerun-all would give four entries)
    }

    [Fact]
    public async Task Retry_FromCompleted_IsRefused_NoExecution()
    {
        var f = New(NewProject("A"), new List<IssueModel> { NewIssue(Guid.NewGuid(), "one"), NewIssue(Guid.NewGuid(), "two") });

await f.Session.StartAsync();            // full clean run → Completed — retry is only legal from Cancelled/Failed
Assert.Equal(WorkflowStatus.Completed, f.Session.State);   // precondition holds before the refused attempt below
        await f.Session.RetryAsync();           // guard trips on terminal state: no service call at all

Assert.Equal(new[] { "one", "two" }, f.Titles.ToArray());          // nothing leaked through — refusal precedes GetIssuesAsync in RetryAsync
    }

    [Fact]
        public async Task Start_Refused_WhenSameProjectAlreadyRunning()
{
        var tracker = new WorkflowSessionTracker();   // shared registry — one place "is something running?" is decided
var gateA = new TaskCompletionSource<bool>();
var pA = NewProject("repo");                        // A holds a project while in flight; B below shares that id
        var fa = New(pA, new List<IssueModel> { NewIssue(Guid.NewGuid(), "one") }, tracker: tracker, gate: gateA);

var runTaskA = fa.Session.StartAsync();           // sync to first ExecuteAsync — in flight by this point
Assert.Equal(WorkflowStatus.Running, fa.Session.State);   // A holds the project
        var pB = new ProjectModel { Name = "repo" };
pB.Id = pA.Id;                              // same repository — guard compares by value, not reference
var fb = New(pB, new List<IssueModel>(), tracker: tracker);   // second window for that project
        var lines = new List<string>();              // B log capture — refusal must surface via Progress only
fb.Session.Progress += (o, e) => lines.Add(e.Message);
await fb.Session.StartAsync();             // synchronous refusal: scan fires before prompt load and CTS creation

Assert.Equal(WorkflowStatus.Pending, fb.Session.State);   // refused start leaves B untouched — next press re-evaluates
Assert.Empty(fb.Titles);                       // B's executor was never called at all
Assert.True(lines.Any(l => l.StartsWith("Start refused")));              // refusal log — Phase C renders it

gateA.SetResult(true);                 // A unwinds: 1 issue completed → terminal state per the formula
await runTaskA;                        // deterministic release, no dangling tasks remaining
    }

    [Fact]
        public async Task Start_AfterTerminal_IsRefused_NoRestart()
{
var f = New(NewProject("A"), new List<IssueModel> { NewIssue(Guid.NewGuid(), "one"), NewIssue(Guid.NewGuid(), "two") });
await f.Session.StartAsync();            // full run → terminal Completed: Pending is the only legal start origin
Assert.Equal(WorkflowStatus.Completed, f.Session.State);           // precondition holds before the second press below
        await f.Session.StartAsync();            // guard returns silently — no service work after termination

Assert.Equal(new[] { "one", "two" }, f.Titles.ToArray());   // no restart: a terminal session doesn't re-run from here
    }

    [Fact]
    public async Task PullRequestMode_SharedBatchBranchToEveryExecute_AndFinalizesCompletedIssues()
    {
        var project = NewProject("A");
        project.RepositorySettings = new RepositorySettingsModel
        {
            Enabled = true,
            AutoPullRequest = true,
            RepositoryUrl = "https://gitea.example.com/org/repo.git",
            BranchPrefix = "ai/",
        };
        var one = NewIssue(Guid.NewGuid(), "one");
        var two = NewIssue(Guid.NewGuid(), "two");
        var fix = New(project, new List<IssueModel> { one, two });

        // Persisted statuses at session end: both completed → the PR carries both.
        fix.IssueStub.Setup(i => i.GetIssuesAsync(It.IsAny<IEnumerable<Guid>>(), It.IsAny<Guid>()))
            .ReturnsAsync(new List<IssueModel>
            {
                new() { Id = one.Id, Title = "one", Status = WorkflowStatus.Completed },
                new() { Id = two.Id, Title = "two", Status = WorkflowStatus.Completed },
            });

        fix.PrStub.Setup(p => p.FinalizeBatchAsync(It.IsAny<ProjectModel>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<IssueModel>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PullRequestOutcome { Created = true, Url = "https://gitea.example.com/org/repo/pulls/9", CompletedIssueCount = 2 });

        await fix.Session.StartAsync();

        Assert.Equal(2, fix.BatchBranches.Count);
        Assert.StartsWith("ai/batch-", fix.BatchBranches[0]);
        Assert.All(fix.BatchBranches.Skip(1), b => Assert.Equal(fix.BatchBranches[0], b));   // one shared branch for the whole session
        fix.PrStub.Verify(p => p.FinalizeBatchAsync(project, fix.BatchBranches[0], It.Is<IReadOnlyList<IssueModel>>(l => l.Count == 2), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task NoPullRequestMode_NullBranch_NoFinalize()
    {
        var f = New(NewProject("A"), new List<IssueModel> { NewIssue(Guid.NewGuid(), "one") });

        await f.Session.StartAsync();

        Assert.All(f.BatchBranches, b => Assert.Null(b));   // legacy per-issue branch naming stays in effect
        f.PrStub.Verify(p => p.FinalizeBatchAsync(It.IsAny<ProjectModel>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<IssueModel>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}