using RepoWeaver.Data;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class DoomLoopDetectorTests
{
    // Mutable clock so time-dependent signals (no-progress window, score decay) are deterministic.
    private sealed class Clock
    {
        public DateTimeOffset Now { get; set; } = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public void Advance(TimeSpan t) => Now += t;
    }

    private static DoomLoopDetector New(Clock clock) => new(now: () => clock.Now);

    // --- event factories ---------------------------------------------------

    private static AgentProgressEventModel ToolStart(string name, string? args = null) =>
        new() { Activity = AgentActivity.ToolStarted, ToolName = name, ToolArgsJson = args };

    private static AgentProgressEventModel ToolFail(string message) =>
        new() { Activity = AgentActivity.ToolCompleted, Success = false, Message = message };

    private static AgentProgressEventModel StreamText(string text) =>
        new() { Activity = AgentActivity.Text, ProgressType = AgentProgressType.Streaming, Message = text };

    // UsageReported routes to the detector's default branch: it closes an open text block with no other side effects.
    private static AgentProgressEventModel CloseBlock() =>
        new() { Activity = AgentActivity.UsageReported };

    // --- fresh state -------------------------------------------------------

    [Fact]
    public void FreshDetector_ReadsZeroAndNormal()
    {
        var d = new DoomLoopDetector();
        var a = d.Current;

        Assert.Equal(DoomLoopState.Normal, a.State);
        Assert.Equal(0, a.Score);
        Assert.Equal("Score: 0", a.SignalSummary);
    }

    // --- tool-repeat signal (Signal A) ------------------------------------

    [Fact]
    public void ToolRepeat_StreakCountsConsecutiveIdenticalStarts()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 4; i++) d.Update(ToolStart("read_file", "{\"path\":\"Foo.cs\"}"));

        Assert.Equal(4, d.Current.Streak);   // threshold reached on the 4th identical start
    }

    [Fact]
    public void IdenticalCalls_CoFireRepeatAndCycleSignals()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 4; i++) d.Update(ToolStart("read_file", "{\"path\":\"Foo.cs\"}"));

        var a = d.Current;
        // A run of one identical call is BOTH a tool-repeat streak AND a period-1 cycle — they co-fire by design.
        Assert.Equal(30 + 40, a.Score);      // Units(4,4)=1*30 + Units(4,3)=2*20
        Assert.Equal(DoomLoopState.Critical, a.State);
        Assert.Contains("Repeated tool invocation", a.SignalSummary);
        Assert.Contains("Repeated tool cycle", a.SignalSummary);
    }

    [Fact]
    public void ToolRepeat_DifferentArgs_BreakStreak()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 3; i++) d.Update(ToolStart("read_file", "{\"path\":\"Foo.cs\"}"));
        d.Update(ToolStart("read_file", "{\"path\":\"Bar.cs\"}"));

        Assert.Equal(1, d.Current.Streak);
    }

    [Fact]
    public void ToolRepeat_ArgKeyOrder_Ignored()
    {
        var clock = new Clock();
        var d = New(clock);
        d.Update(ToolStart("t", "{\"a\":1,\"b\":2}"));
        d.Update(ToolStart("t", "{\"b\":2,\"a\":1}"));   // same canonical form -> same key

        Assert.Equal(2, d.Current.Streak);
    }

    [Fact]
    public void ToolRepeat_OnlyStartFramesCounted()
    {
        var clock = new Clock();
        var d = New(clock);
        d.Update(ToolStart("read_file", "{\"path\":\"Foo.cs\"}"));
        d.Update(new AgentProgressEventModel { Activity = AgentActivity.ToolUpdate, ProgressType = AgentProgressType.Streaming, ToolName = "read_file", ToolArgsJson = "{\"path\":\"Foo.cs\"}" });
        d.Update(new AgentProgressEventModel { Activity = AgentActivity.ToolCompleted, ProgressType = AgentProgressType.Streaming, Success = true, Message = "ok" });

        Assert.Equal(1, d.Current.Streak);   // update + success do not extend the streak
    }

    // --- repeated-error signal (Signal C) ---------------------------------

    [Fact]
    public void RepeatedError_FiresAtThreshold()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 3; i++) d.Update(ToolFail("connection refused"));

        var a = d.Current;
        Assert.Equal(3, a.RepeatedErrors);
        Assert.Equal(15, a.Score);           // Units(3,3)=1 * 15 — errors are isolated (no names/times touched)
        Assert.Contains("Repeated error", a.SignalSummary);
    }

    [Fact]
    public void RepeatedError_AccumulatesPerOccurrence()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 5; i++) d.Update(ToolFail("connection refused"));

        var a = d.Current;
        Assert.Equal(5, a.RepeatedErrors);
        Assert.Equal(45, a.Score);           // Units(5,3)=3 * 15 — each failure past the threshold adds weight
        Assert.Equal(DoomLoopState.Suspicious, a.State);
    }

    [Fact]
    public void RepeatedError_TimestampNoise_Ignored()
    {
        var clock = new Clock();
        var d = New(clock);
        d.Update(ToolFail("failed at 2024-01-01"));
        d.Update(ToolFail("failed at 2024-02-02"));   // date stripped -> same fingerprint

        Assert.Equal(2, d.Current.RepeatedErrors);
    }

    [Fact]
    public void RepeatedError_DifferentMessage_BreaksStreak()
    {
        var clock = new Clock();
        var d = New(clock);
        d.Update(ToolFail("connection refused"));
        d.Update(ToolFail("timeout exceeded"));

        Assert.Equal(1, d.Current.RepeatedErrors);
    }

    // --- short-cycle signal (Signal B) ------------------------------------

    [Fact]
    public void Cycle_MultiToolSequence_FiresAtThreshold()
    {
        var clock = new Clock();
        var d = New(clock);
        var seq = new[] { "read_file", "edit_file", "build" };
        for (int i = 0; i < 9; i++) d.Update(ToolStart(seq[i % 3]));   // read edit build ×3

        var a = d.Current;
        Assert.Equal(3, a.CycleLength);
        Assert.Equal(3, a.CycleRepeats);
        Assert.Equal(20, a.Score);         // Units(3,3)=1 * 20 — distinct names keep the streak at 1, so no Signal A
    }

    // --- no-progress signal (Signal E) ------------------------------------

    [Fact]
    public void NoProgress_FiresAtThreshold()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 12; i++) d.Update(ToolStart("t" + i));   // distinct names: no repeat/cycle

        var a = d.Current;
        Assert.Equal(12, a.RecentActions);
        Assert.Equal(15, a.Score);         // Units(12,12)=1 * 15
        Assert.Contains("No meaningful progress", a.SignalSummary);
    }

    [Fact]
    public void NoProgress_OldActions_PrunedFromWindow()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 6; i++) d.Update(ToolStart("t" + i));
        clock.Advance(TimeSpan.FromSeconds(100));   // beyond the 90s window
        for (int i = 0; i < 6; i++) d.Update(ToolStart("u" + i));

        Assert.Equal(6, d.Current.RecentActions);   // first six fell out of the window
        Assert.Equal(0, d.Current.Score);
    }

    // --- repetitive-text signal (Signal D) --------------------------------

    [Fact]
    public void RepeatedText_SimilarBlock_Fires()
    {
        var clock = new Clock();
        var d = New(clock);
        const string text = "I am going to read the file now";
        d.Update(StreamText(text));
        d.Update(CloseBlock());                          // close block 1
        d.Update(StreamText(text));
        d.Update(CloseBlock());                          // close block 2 -> identical to block 1

        var a = d.Current;
        Assert.Equal(1.0, a.TextSimilarity);
        Assert.Equal(DoomLoopState.Normal, a.State);     // 15 < 40
        Assert.Contains("Similar reasoning", a.SignalSummary);
    }

    [Fact]
    public void RepeatedText_DifferentBlock_ResetsCounter()
    {
        var clock = new Clock();
        var d = New(clock);
        d.Update(StreamText("alpha beta gamma delta"));
        d.Update(CloseBlock());
        d.Update(StreamText("alpha beta gamma delta"));
        d.Update(CloseBlock());                          // _repeatedTextBlocks -> 1
        d.Update(StreamText("completely unrelated words here today"));
        d.Update(CloseBlock());                          // dissimilar -> counter resets to 0

        Assert.Equal(0, d.Current.Score);
    }

    [Fact]
    public void PlainText_NonStreaming_DoesNotFeedTextSignal()
    {
        var clock = new Clock();
        var d = New(clock);
        // A plain (non-streaming) Text line routes to the default branch and never accumulates.
        d.Update(new AgentProgressEventModel { Activity = AgentActivity.Text, ProgressType = AgentProgressType.Finished, Message = "hello world hello world" });

        Assert.Equal(0.0, d.Current.TextSimilarity);
        Assert.Equal(0, d.Current.Score);
    }

    [Fact]
    public void SimilarReasoning_Alone_CanReachCritical()
    {
        var clock = new Clock();
        var d = New(clock);
        const string text = "I am going to read the file now";
        for (int i = 0; i < 6; i++) { d.Update(StreamText(text)); d.Update(CloseBlock()); }   // 5 crossing closes

        var a = d.Current;
        // Current behavior: with the Phase-10 gate removed, similar reasoning alone reaches Critical.
        // NOTE: spec §8 says similar reasoning must NEVER be sufficient on its own — revisit when recovery is wired up.
        Assert.Equal(75, a.Score);
        Assert.Equal(DoomLoopState.Critical, a.State);
    }

    // --- combined scoring: clamp + summary format -------------------------

    [Fact]
    public void SignalSummary_ExactFormat_SingleSignal()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 3; i++) d.Update(ToolFail("connection refused"));   // isolated single signal

        Assert.Equal("Score: 15\n\nSignals:\n- Repeated error\n", d.Current.SignalSummary);
    }

    [Fact]
    public void Score_ClampsToCeiling_AndListsAllFiredSignals()
    {
        var clock = new Clock();
        var d = New(clock);
        // Twelve identical starts fire tool-repeat, a period-1 cycle, and the no-progress rate at once.
        for (int i = 0; i < 12; i++) d.Update(ToolStart("read_file", "{\"path\":\"Foo.cs\"}"));

        var a = d.Current;
        Assert.Equal(95, a.Score);                       // raw far exceeds the 95 ceiling
        Assert.Equal(DoomLoopState.Critical, a.State);
        Assert.Equal("Score: 95\n\nSignals:\n- Repeated tool invocation\n- Repeated tool cycle\n- No meaningful progress\n", a.SignalSummary);
    }

    // --- score decay -------------------------------------------------------

    [Fact]
    public void Score_DecaysToZero_AfterFiveQuietMinutes()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 3; i++) d.Update(ToolFail("connection refused"));
        Assert.Equal(15, d.Current.Score);               // growth stamped at t=0

        clock.Advance(TimeSpan.FromMinutes(6));          // > 5 min without growth
        Assert.Equal(0, d.Current.Score);
    }

    [Fact]
    public void Score_Growth_ResetsDecayClock()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 3; i++) d.Update(ToolFail("connection refused"));   // score 15 at t=0
        Assert.Equal(15, d.Current.Score);

        clock.Advance(TimeSpan.FromMinutes(4));          // under the 5-min decay window
        d.Update(ToolFail("connection refused"));        // 4th identical failure -> raw 30
        d.Update(ToolFail("connection refused"));        // 5th -> raw 45 > 15: growth restarts the clock

        var a = d.Current;
        Assert.Equal(45, a.Score);
        Assert.Equal(DoomLoopState.Suspicious, a.State);
    }

    // --- reset -------------------------------------------------------------

    [Fact]
    public void Reset_ClearsAllState()
    {
        var clock = new Clock();
        var d = New(clock);
        for (int i = 0; i < 6; i++) d.Update(ToolStart("read_file", "{\"path\":\"Foo.cs\"}"));
        Assert.True(d.Current.Score > 0);

        d.Reset();

        var a = d.Current;
        Assert.Equal(0, a.Score);
        Assert.Equal(DoomLoopState.Normal, a.State);
        Assert.Equal(0, a.Streak);
        Assert.Equal(0, a.RecentActions);
        Assert.Equal("Score: 0", a.SignalSummary);
    }
    // --- Phase 18: settings-driven options ----------------------------------

    [Fact]
    public void Options_CustomPenaltyAndThreshold_AreRespected()
    {
        var clock = new Clock();
        var d = new DoomLoopDetector(new DoomLoopOptions { ToolRepeatPenalty = 0, CriticalScoreThreshold = 40 }, now: () => clock.Now);
        for (int i = 0; i < 4; i++) d.Update(ToolStart("read_file", "{\"path\":\"Foo.cs\"}"));

        var a = d.Current;
        Assert.Equal(40, a.Score);   // tool-repeat penalty zeroed — only the co-fired cycle signal scores (Units(4,3)=2*20).
        Assert.Equal(DoomLoopState.Critical, a.State);   // lowered threshold promotes that same score to Critical (default 70 would leave it Suspicious).
        Assert.DoesNotContain("Repeated tool invocation", a.SignalSummary);   // zero-penalty signal still fires but contributes nothing.
    }
}
