using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class DoomLoopRecoveryPromptBuilderTests
{
    private static DoomLoopRecoveryPromptBuilder New() => new();

    // The prompt carries the detector's fired signals verbatim (the "- " bullets from SignalSummary) plus the fixed redirect framing — and nothing else from the summary (no Score line, no "Signals:" header).
    [Fact]
    public void Build_ProducesRecoveryPromptWithDetectedSignals()
    {
        var analysis = new DoomLoopAnalysis(
            State: DoomLoopState.Critical,
            Streak: 3,
            Score: 70,
            SignalSummary: "Score: 70\n\nSignals:\n- Repeated tool invocation\n- Repeated tool cycle\n");

        string prompt = New().Build(analysis, 1);

        string expected =
            "The previous attempt appears to be repeating the same actions.\n" +
            "\n" +
            "Detected signals:\n" +
            "- Repeated tool invocation\n" +
            "- Repeated tool cycle\n" +
            "\n" +
            "Take a deep breath and review what you have already attempted.\n" +
            "Do not repeat the same failed approach.\n" +
            "Choose a materially different approach.\n" +
            "Continue working toward the original task.";
        Assert.Equal(expected, prompt);
    }

    // A reading with no individual "- " bullets (e.g. tripped on combined score alone) still yields a well-formed prompt — the evidence line falls back to a note rather than an empty block.
    [Fact]
    public void Build_WithNoSignalBullets_FallsBackToCombinedScoreNote()
    {
        var analysis = new DoomLoopAnalysis(
            State: DoomLoopState.Critical,
            Streak: 0,
            Score: 70,
            SignalSummary: "Score: 70");   // no "- " lines.

        string prompt = New().Build(analysis, 1);

        Assert.Contains("Detected signals:", prompt);
        Assert.Contains("- (no individual signal recorded — combined score tripped the loop)", prompt);
        Assert.Contains("Continue working toward the original task.", prompt);
    }

    // Second intervention escalates to the stronger prompt (ticket #15): same evidence, harder language — names the repeat and demands a fundamentally different strategy.
    [Fact]
    public void Build_SecondIntervention_UsesStrongerPrompt()
    {
        var analysis = new DoomLoopAnalysis(
            State: DoomLoopState.Critical,
            Streak: 3,
            Score: 90,
            SignalSummary: "Score: 90\n\nSignals:\n- Repeated tool invocation\n");

        string prompt = New().Build(analysis, 2);

        Assert.Contains("this is the second time it has happened", prompt);
        Assert.Contains("- Repeated tool invocation", prompt);
        Assert.Contains("Change strategy fundamentally", prompt);
        // The strong variant must NOT be the gentle first-redirect framing.
        Assert.DoesNotContain("The previous attempt appears to be repeating", prompt);
    }
}
