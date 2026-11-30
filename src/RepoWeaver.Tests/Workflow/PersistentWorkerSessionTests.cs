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
using RepoWeaver.Interfaces;
using RepoWeaver.Services;

namespace RepoWeaver.Tests;

// Persistent-session path (IPersistentAgentRuntime): the Worker lives inside one open pi session across all attempts of an issue. A REJECTED verdict feeds a rework turn into that live process instead of spawning a new worker — only the reviewer is closed/re-opened per pass. Planner/Reviewer/Documentation still run through one-shot ExecuteAsync, exactly like the legacy path.
public class PersistentWorkerSessionTests : IClassFixture<WorkflowFixture>
{
    private readonly WorkflowFixture _fixture = null!;

    private readonly Mock<IRepositoryService> _mockGitService = new();
    private readonly Mock<IGitWorkflowService> _mockGitWorkflowService = new();
    private readonly Mock<IWorkflowLogger> _mockLogger = new();
    private readonly Mock<IWorkflowProgressService> _mockProgressService = new();
    private readonly Mock<IIssueService> _mockIssueService = new();

    public PersistentWorkerSessionTests(WorkflowFixture fixture) => _fixture = fixture;

    // Same 7-arg production ctor — the only difference from WorkflowServiceTests is that agentRuntime is a real scripted IPersistentAgentRuntime.
    private WorkflowService BuildService(IPersistentAgentRuntime runtime) => new(
        _mockGitService.Object,
        _fixture.Database.DbFactory,
        (IAgentRuntime)runtime,
        _mockGitWorkflowService.Object,
        _mockLogger.Object,
        _mockProgressService.Object,
        _mockIssueService.Object
    );

    private static IssueModel NewIssue(string title) => new() { RemoteIssueId = $"ISSUE-{Guid.NewGuid():N}", Title = title };

    [Fact]
    public async Task Reject_FeedsLiveWorkerSession_ApproveClosesIt_CompletesAndMerges()
    {
        // Arrange: reviewer rejects once, then approves. Worker turns (session) and one-shot steps are scripted separately — the session must receive both worker rounds; ExecuteAsync only sees planner/reviewer/doc.
        const string rejectedText = "REJECTED due to missing tests.";
        var runtime = new ScriptedPersistentRuntime(
            oneShot: ["PLAN", rejectedText, "LGTM", "Doc."],   // planner -> review(reject) -> review(approve) -> documentation
            workerTurns: ["Work v1.", "Work v2."]               // session turns only
        );

        var service = BuildService(runtime);
        var issue = NewIssue("Session Retry");

        // Act & Assert: P -> W(t0) -> R(reject, closes reviewer; worker STAYS OPEN) -> W(t1 rework turn into live process) -> R(approve) -> doc.
        await service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>());

        // Exactly one session was opened for the whole cycle...
        Assert.Single(runtime.Sessions);
        var session = runtime.Sessions[0];
        // ...and it is closed again once the review approves (contract: open only across attempts of one issue).
        Assert.True(session.Disposed, "Session must be disposed after approval.");

        // Two worker turns on that single live process; turn 1 is the original prompt verbatim...
        Assert.Equal(2, session.TurnMessages.Count);
        Assert.Equal("Implement per PLAN.", session.TurnMessages[0]);   // {{PlannerOutput}} = planner's one-shot raw output.
        // ...turn 2 carries the reviewer report back into the open process (not a re-sent original prompt).
        Assert.StartsWith("The Reviewer REJECTED", session.TurnMessages[1]);
        Assert.Contains(rejectedText, session.TurnMessages[1], StringComparison.Ordinal);

        // One-shot path served exactly: planner + 2 reviews + doc. Worker never touched ExecuteAsync.
        Assert.Equal(4, runtime.OneShotCalls);

        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        Assert.Equal(WorkflowStatus.Completed, (await dbCheck.WorkflowRuns.FirstAsync(r => r.RemoteIssueId == issue.RemoteIssueId)).Status);

        // Two implementation commits (one per attempt) + documentation commit; merge once.
        _mockGitWorkflowService.Verify(x => x.CommitChangesAsync(It.IsAny<WorkflowContext>(), It.Is<string>(s => s.Contains("Implementation")), It.IsAny<CancellationToken>()), Times.Exactly(2));
        _mockGitWorkflowService.Verify(x => x.MergeToMainAsync(It.IsAny<WorkflowContext>(), It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task ReviewerAlwaysRejects_CapExhausted_SessionStillClosesAndIssueFails()
    {
        // Arrange: reviewer never approves; fixture Worker step has RetryCount = 3 (worker runs once + 3 rework turns on the SAME live session).
        const string alwaysRejected = "REJECTED no matter what.";
        var runtime = new ScriptedPersistentRuntime(
            oneShot: ["PLAN.", alwaysRejected, alwaysRejected, alwaysRejected, alwaysRejected],   // planner + 4 reviews (cap throws before a 5th worker turn)
            workerTurns: ["W1", "W2", "W3", "W4"]                                                // initial attempt + 3 retries on the one open session
        );

        var service = BuildService(runtime);
        var issue = NewIssue("Session Cap");

        // Act & Assert: cap exceeded -> rethrow; every rework round rode into the single live process.
        var ex = await Assert.ThrowsAsync<Exception>(() =>
            service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>())
        );
        Assert.Contains("after 3 retries", ex.Message);

        // The session is opened exactly once and must close even when the cap throws (finally).
        Assert.Single(runtime.Sessions);
        var session = runtime.Sessions[0];
        Assert.True(session.Disposed, "Session must be disposed on cap exhaustion.");
        Assert.Equal(4, session.TurnMessages.Count);   // 1 initial + RetryCount rework turns.
        for (var i = 1; i < session.TurnMessages.Count; i++)
            Assert.Contains(alwaysRejected, session.TurnMessages[i], StringComparison.Ordinal);

        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        Assert.Equal(WorkflowStatus.Failed, (await dbCheck.WorkflowRuns.FirstAsync(r => r.RemoteIssueId == issue.RemoteIssueId)).Status);

        // No merge after cap exhaustion.
        _mockGitWorkflowService.Verify(x => x.MergeToMainAsync(It.IsAny<WorkflowContext>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    // Ticket #15: a doom-looping worker turn is aborted in-place and recovered in the SAME session — one intervention, then the agent completes normally. The partial output of the aborted turn never becomes step output.
    [Fact]
    public async Task DoomLoop_AbortsAndRecoversInSameSession_ThenCompletes()
    {
        var session = new DoomLoopScriptedSession(loops: [true, false], outputs: ["RECOVERED"]);
        var runtime = new DoomLoopScriptedRuntime(session);
        var service = BuildService(runtime);
        var issue = NewIssue("Doom Recover");

        await service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>());

        // One live process for the whole cycle; both the original turn and the recovery prompt rode into it.
        Assert.Single(runtime.Sessions);
        Assert.Equal(2, session.TurnMessages.Count);
        Assert.Contains("repeating the same actions", session.TurnMessages[1], StringComparison.Ordinal);   // standard 1st-intervention redirect.
        Assert.Equal(1, session.AbortCount);   // exactly one in-place abort.
        Assert.True(session.Disposed);

        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        Assert.Equal(WorkflowStatus.Completed, (await dbCheck.WorkflowRuns.FirstAsync(r => r.RemoteIssueId == issue.RemoteIssueId)).Status);
    }

    // Tickets #15/#16: three consecutive doom loops exhaust the 2-intervention budget — the 3rd critical detection fails the attempt with StopReason=doom-loop-exhausted through the existing failure path. The 2nd recovery prompt is the stronger variant.
    [Fact]
    public async Task DoomLoop_Exhausts_FailsWithStopReason()
    {
        var session = new DoomLoopScriptedSession(loops: [true, true, true], outputs: []);
        var runtime = new DoomLoopScriptedRuntime(session);
        var service = BuildService(runtime);
        var issue = NewIssue("Doom Exhaust");

        var ex = await Assert.ThrowsAsync<DoomLoopExhaustedException>(() =>
            service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>()));

        Assert.Contains(DoomLoopExhaustedException.StopReason, ex.Message, StringComparison.Ordinal);   // StopReason carried in the failure message.
        // Three prompts rode into the one live process: original + standard recovery + strong recovery. The 3rd loop aborted but got no recovery (budget spent).
        Assert.Single(runtime.Sessions);
        Assert.Equal(3, session.TurnMessages.Count);
        Assert.Contains("repeating the same actions", session.TurnMessages[1], StringComparison.Ordinal);   // 1st = standard.
        Assert.Contains("second time it has happened", session.TurnMessages[2], StringComparison.Ordinal);   // 2nd = stronger.
        Assert.Equal(3, session.AbortCount);   // each critical detection aborted in-place; the 3rd abort stopped the loop before failing.
        Assert.True(session.Disposed);

        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        var run = await dbCheck.WorkflowRuns.FirstAsync(r => r.RemoteIssueId == issue.RemoteIssueId);
        Assert.Equal(WorkflowStatus.Failed, run.Status);
        Assert.Contains(DoomLoopExhaustedException.StopReason, run.Summary, StringComparison.Ordinal);   // StopReason recorded on the failed run.
    }

    // The doom-loop wiring must not disturb a healthy turn: no abort, no recovery prompt, normal completion.
    [Fact]
    public async Task DoomLoop_NormalCompletion_Unaffected()
    {
        var session = new DoomLoopScriptedSession(loops: [false], outputs: ["DONE"]);
        var runtime = new DoomLoopScriptedRuntime(session);
        var service = BuildService(runtime);
        var issue = NewIssue("Doom Normal");

        await service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>());

        Assert.Equal(1, session.TurnMessages.Count);
        Assert.Equal(0, session.AbortCount);
        using var dbCheck = await _fixture.Database.DbFactory.CreateDbContextAsync();
        Assert.Equal(WorkflowStatus.Completed, (await dbCheck.WorkflowRuns.FirstAsync(r => r.RemoteIssueId == issue.RemoteIssueId)).Status);
    }

    // Phase 18: detection disabled in project settings — a looping turn is never aborted and no milestone events are reported.
    [Fact]
    public async Task DoomLoop_Disabled_NoIntervention()
    {
        var original = _fixture.SeededProject.DoomLoopSettings;
        _fixture.SeededProject.DoomLoopSettings = new DoomLoopSettingsModel { Enabled = false };
        try
        {
            var session = new LoopThenCompleteSession();
            var runtime = new DoomLoopScriptedRuntime(session);
            var service = BuildService(runtime);
            var issue = NewIssue("Doom Disabled");

            await service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>());

            Assert.Equal(1, session.TurnMessages.Count);
            Assert.Equal(0, session.AbortCount);   // detection off — the loop is never aborted.
            _mockProgressService.Verify(x => x.Report(It.IsAny<WorkflowContext>(), It.Is<string>(s => s.Contains("repetitive")), It.IsAny<WorkflowStage>(), It.IsAny<WorkflowEventType>()), Times.Never());
        }
        finally { _fixture.SeededProject.DoomLoopSettings = original; }
    }

    // Phase 18: milestone events reach the UI in order — detection, recovery attempt with budget, success. Per-score updates never do. (SeededProject has no saved row — this also proves the legacy null-settings fallback stays enabled.)
    [Fact]
    public async Task DoomLoop_Recovery_MilestoneEventsInOrder()
    {
        var reported = new List<string>();
        _mockProgressService
            .Setup(x => x.Report(It.IsAny<WorkflowContext>(), It.IsAny<string>(), It.IsAny<WorkflowStage>(), It.IsAny<WorkflowEventType>()))
            .Callback<WorkflowContext, string, WorkflowStage, WorkflowEventType>((_, m, _, _) => reported.Add(m));

        var session = new DoomLoopScriptedSession(loops: [true, false], outputs: ["RECOVERED"]);
        var runtime = new DoomLoopScriptedRuntime(session);
        var service = BuildService(runtime);
        var issue = NewIssue("Doom Milestones");

        await service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>());

        int i1 = reported.FindIndex(m => m.StartsWith("Possible repetitive behavior detected (", StringComparison.Ordinal));
        int i2 = reported.FindIndex(m => m == "Attempting automatic recovery (1/2)");
        int i3 = reported.FindIndex(m => m == "Recovery successful");
        Assert.True(i1 >= 0, $"detection milestone missing from: {string.Join(" | ", reported)}");
        Assert.True(i2 > i1, "recovery attempt must follow detection");
        Assert.True(i3 > i2, "recovery success must follow the attempt");
    }

    // Phase 18: exhaustion reports its milestones before failing — detected again, second attempt, exhausted, stopped.
    [Fact]
    public async Task DoomLoop_Exhausted_MilestoneEventsReported()
    {
        var reported = new List<string>();
        _mockProgressService
            .Setup(x => x.Report(It.IsAny<WorkflowContext>(), It.IsAny<string>(), It.IsAny<WorkflowStage>(), It.IsAny<WorkflowEventType>()))
            .Callback<WorkflowContext, string, WorkflowStage, WorkflowEventType>((_, m, _, _) => reported.Add(m));

        var session = new DoomLoopScriptedSession(loops: [true, true, true], outputs: []);
        var runtime = new DoomLoopScriptedRuntime(session);
        var service = BuildService(runtime);
        var issue = NewIssue("Doom Exhaust Milestones");

        await Assert.ThrowsAsync<DoomLoopExhaustedException>(() =>
            service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>()));

        int i1 = reported.FindIndex(m => m.StartsWith("Possible repetitive behavior detected (", StringComparison.Ordinal));
        int i2 = reported.FindIndex(m => m == "Attempting automatic recovery (1/2)");
        int i3 = reported.FindIndex(m => m.StartsWith("Possible repetitive behavior detected again (", StringComparison.Ordinal));
        int i4 = reported.FindIndex(m => m == "Attempting automatic recovery (2/2)");
        int i5 = reported.FindIndex(m => m == "Automatic recovery exhausted");
        int i6 = reported.FindIndex(m => m == "Workflow attempt stopped");
        Assert.True(i1 >= 0 && i2 > i1 && i3 > i2 && i4 > i3 && i5 > i4 && i6 > i5,
            $"milestone order broken: {string.Join(" | ", reported)}");
    }

    // Phase 18: the UI's intervention budget is honored — MaximumAutomaticInterventions=1 means one recovery, then exhaustion.
    [Fact]
    public async Task DoomLoop_CustomInterventionBudget_Respected()
    {
        var original = _fixture.SeededProject.DoomLoopSettings;
        _fixture.SeededProject.DoomLoopSettings = new DoomLoopSettingsModel { MaximumAutomaticInterventions = 1 };
        try
        {
            var reported = new List<string>();
            _mockProgressService
                .Setup(x => x.Report(It.IsAny<WorkflowContext>(), It.IsAny<string>(), It.IsAny<WorkflowStage>(), It.IsAny<WorkflowEventType>()))
                .Callback<WorkflowContext, string, WorkflowStage, WorkflowEventType>((_, m, _, _) => reported.Add(m));

            var session = new DoomLoopScriptedSession(loops: [true, true], outputs: []);
            var runtime = new DoomLoopScriptedRuntime(session);
            var service = BuildService(runtime);
            var issue = NewIssue("Doom Budget 1");

            await Assert.ThrowsAsync<DoomLoopExhaustedException>(() =>
                service.ExecuteAsync(_fixture.SeededProject, new List<IssueModel> { issue }, new Dictionary<string, string>()));

            Assert.Equal(2, session.TurnMessages.Count);   // original + exactly one recovery prompt.
            Assert.Equal(2, session.AbortCount);           // the 2nd loop aborted with no budget left.
            Assert.Contains(reported, m => m == "Attempting automatic recovery (1/1)");
            Assert.DoesNotContain(reported, m => m.StartsWith("Attempting automatic recovery (2/", StringComparison.Ordinal));
        }
        finally { _fixture.SeededProject.DoomLoopSettings = original; }
    }
    #region Scripted fakes — model pi --mode rpc: one open session (stdin/stdout process) answering prompt turns, vs fresh per-call processes for everything else.

    // Stands in for PiProcessService as the runtime: OpenSession returns ONE live process-like object; ExecuteAsync models the legacy one-shot print mode that planner/reviewer/doc steps use on the same service.
    internal sealed class ScriptedPersistentRuntime : IPersistentAgentRuntime
    {
        public List<ScriptedAgentSession> Sessions { get; } = new();

        private readonly Queue<string> _oneShotResponses;   // one-shot responses (planner/reviewer/doc) in call order.
        public Queue<string> WorkerResults;   // test-only fake: the session needs to dequeue its raw outputs.       // raw outputs the live worker session returns per turn, in order.
        private int _oneShotCalls;

        public ScriptedPersistentRuntime(IReadOnlyList<string> oneShot, IReadOnlyList<string> workerTurns)
        {
            _oneShotResponses = new Queue<string>(oneShot);
            WorkerResults = new Queue<string>(workerTurns);
        }

        public int OneShotCalls => _oneShotCalls;   // sequential single-test-thread — no interlock needed.

        public event EventHandler<AgentProgressEventModel>? Progress { add { } remove { } }   // no-op: these tests assert flow, not progress bridging.

        public Task<IAgentSession> OpenSession(AgentExecutionRequestModel request, CancellationToken cancellationToken = default)
        {
            var session = new ScriptedAgentSession(this);
            Sessions.Add(session);   // every opened process recorded — the "one live worker" contract.
            return Task.FromResult<IAgentSession>(session);
        }

        public Task<AgentExecutionResultModel> ExecuteAsync(
            AgentExecutionRequestModel request,
            CancellationToken cancellationToken = default)
        {
            _oneShotCalls++;
            return Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = _oneShotResponses.Dequeue() });
        }
    }

    // One open session process: each SendPrompt is one prompt/answer round inside the same conversation; DisposeAsync models closing the process.
    internal sealed class ScriptedAgentSession : IAgentSession
    {
        private readonly ScriptedPersistentRuntime _owner;   // nested in the test class — visible there, so an explicit param would be dead ceremony.

        public List<string> TurnMessages { get; } = new();
        public bool Disposed { get; private set; }

        internal ScriptedAgentSession(ScriptedPersistentRuntime owner) => _owner = owner;

        public Task<AgentExecutionResultModel> SendPrompt(string message, CancellationToken cancellationToken = default)
        {
            TurnMessages.Add(message);   // what actually went into the still-open process for this turn.
            return Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = _owner.WorkerResults.Dequeue() });
        }

        public Task<bool> SteerAsync(string message)
        {
            TurnMessages.Add("[STEER] " + message);   // recorded so a test can assert steering flow; no real pi process behind this fake.
            return Task.FromResult(true);
}

        public Task<bool> AbortAsync(CancellationToken cancellationToken = default)
        {
            TurnMessages.Add("[ABORT]");   // recorded so a test can assert abort flow; no real pi process behind this fake.
            return Task.FromResult(true);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return default;   // no real process to tear down — the flag IS the observable contract.
        }
    }


    // Base for fake sessions that emit their own progress events (the real pi session's events flow through the runtime, which bridges them — these fakes model the same split).
    internal abstract class ProgressEmittingSession : IAgentSession
    {
        public event EventHandler<AgentProgressEventModel>? Progress;
        protected void Emit(AgentProgressEventModel e) => Progress?.Invoke(this, e);   // events may only fire from their declaring type — derived fakes route through this.
        public abstract Task<AgentExecutionResultModel> SendPrompt(string message, CancellationToken cancellationToken = default);
        public abstract Task<bool> SteerAsync(string message);
        public abstract Task<bool> AbortAsync(CancellationToken cancellationToken = default);
        public abstract ValueTask DisposeAsync();
    }

    // A session that simulates a doom-looping agent: "loop" turns emit enough identical tool starts to trip the detector to Critical, then stay in flight until AbortAsync is called (returning an aborted result); "complete" turns finish normally with the queued output.
    internal sealed class DoomLoopScriptedSession : ProgressEmittingSession
    {
        private readonly Queue<bool> _loops;   // per turn: true = loop (needs abort), false = complete normally.
        private readonly Queue<string> _outputs;   // raw output for completing turns.
        private TaskCompletionSource<AgentExecutionResultModel>? _inFlight;

        public List<string> TurnMessages { get; } = new();
        public int AbortCount { get; private set; }
        public bool Disposed { get; private set; }

        public DoomLoopScriptedSession(IEnumerable<bool> loops, IEnumerable<string> outputs)
        {
            _loops = new Queue<bool>(loops);
            _outputs = new Queue<string>(outputs);
        }

        public override Task<AgentExecutionResultModel> SendPrompt(string message, CancellationToken cancellationToken = default)
        {
            TurnMessages.Add(message);
            bool loop = _loops.Count > 0 ? _loops.Dequeue() : false;
            if (loop)
            {
                // Emit enough identical tool starts to push the detector to Critical (tool-repeat + cycle signals). Fired synchronously so the watchdog sees them before the turn "settles".
                for (int i = 0; i < 8; i++)
                    Emit(new AgentProgressEventModel { Activity = AgentActivity.ToolStarted, ToolName = "bash", ToolArgsJson = "{\"command\":\"loop\"}" });
                // Stay in flight until aborted — models a pi process stuck mid-loop.
                _inFlight = new TaskCompletionSource<AgentExecutionResultModel>(TaskCreationOptions.RunContinuationsAsynchronously);
                return _inFlight.Task;
            }
            string output = _outputs.Count > 0 ? _outputs.Dequeue() : "done";
            return Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = output });
        }

        public override Task<bool> AbortAsync(CancellationToken cancellationToken = default)
        {
            AbortCount++;
            _inFlight?.TrySetResult(new AgentExecutionResultModel { Success = false, Aborted = true, RawOutput = "aborted in-place" });
            return Task.FromResult(true);
        }

        public override Task<bool> SteerAsync(string message) => Task.FromResult(true);

        public override ValueTask DisposeAsync() { Disposed = true; return default; }
    }

    // Emits enough identical tool starts to trip a live detector, then completes normally — models a loop nobody is watching (detection disabled).
    internal sealed class LoopThenCompleteSession : ProgressEmittingSession
    {
        public List<string> TurnMessages { get; } = new();
        public int AbortCount { get; private set; }
        public bool Disposed { get; private set; }

        public override Task<AgentExecutionResultModel> SendPrompt(string message, CancellationToken cancellationToken = default)
        {
            TurnMessages.Add(message);
            for (int i = 0; i < 8; i++)
                Emit(new AgentProgressEventModel { Activity = AgentActivity.ToolStarted, ToolName = "bash", ToolArgsJson = "{\"command\":\"loop\"}" });
            return Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "done" });
        }

        public override Task<bool> AbortAsync(CancellationToken cancellationToken = default) { AbortCount++; return Task.FromResult(true); }
        public override Task<bool> SteerAsync(string message) => Task.FromResult(true);
        public override ValueTask DisposeAsync() { Disposed = true; return default; }
    }
    // Bridges the scripted session's progress events to its own Progress (mirrors PiProcessService.OpenSession), so the workflow's per-step detector sees them. Takes any ProgressEmittingSession so both the looping and the loop-then-complete fakes reuse it.
    internal sealed class DoomLoopScriptedRuntime : IPersistentAgentRuntime
    {
        private readonly ProgressEmittingSession _session;
        public List<IAgentSession> Sessions { get; } = new();
        public event EventHandler<AgentProgressEventModel>? Progress;

        public DoomLoopScriptedRuntime(ProgressEmittingSession session)
        {
            _session = session;
            _session.Progress += (s, e) => Progress?.Invoke(this, e);   // bridge session events to this runtime's Progress.
        }

        public Task<IAgentSession> OpenSession(AgentExecutionRequestModel request, CancellationToken cancellationToken = default)
        {
            Sessions.Add(_session);
            return Task.FromResult<IAgentSession>(_session);
        }

        public Task<AgentExecutionResultModel> ExecuteAsync(AgentExecutionRequestModel request, CancellationToken cancellationToken = default)
            => Task.FromResult(new AgentExecutionResultModel { Success = true, RawOutput = "one-shot" });
    }
    #endregion

}
