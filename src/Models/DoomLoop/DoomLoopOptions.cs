using System;

namespace RepoWeaver.Models;

// Detector configuration — per-signal thresholds (one each): repeated tool invocations, repeated errors, short name cycles, text similarity and no-progress action rate. Phase 8 combines the signals; until then every value gates exactly one reading.
public sealed class DoomLoopOptions
{
    /// <summary>Suspicious one call below, critical (strong) from this many consecutive starts of an effectively-identical tool call. Keep it >= 2; default 4 fires on the fourth read_file("Foo.cs").</summary>
    public int ToolRepeatThreshold { get; set; } = 4;

    // Legacy phase-2 fields kept while detector tests still reference them — no live signal reads these.
      public int  SuspiciousAfter { get; set; } = 3;  
      public int CriticalAfter { get; set; } = 5;

    /// <summary>Strong repeated-error signal from this many consecutive effectively-identical failed tool results. Keep it >= 2.</summary>
    public int ErrorRepeatThreshold { get; set; } = 3;

    /// <summary>Longest period (in tool calls) to look for when scanning short cycles — the cycle length is configurable per session via this value.</summary>
    public int CycleWindow { get; set; } = 8;

    /// <summary>Strong repeated-cycle signal from this many full repetitions of one period in a row.</summary>
    public int CycleRepeatThreshold { get; set; } = 3;

    /// <summary>Dice similarity at/above which recent text counts as repetitive — supporting evidence only, never sufficient alone (doc §8).</summary>
    public double ThinkingSimilarityThreshold { get; set; } = 0.8;

    /// <summary>No-progress signal from this many tool starts inside NoProgressTimeThreshold.</summary>
    public int NoProgressActionThreshold { get; set; } = 12;

    /// <summary>Window over which no-progress actions are counted — the doc's initial default of 90 seconds as a span so it stays configurable in any unit.</summary>
    public TimeSpan NoProgressTimeThreshold { get; set; } = TimeSpan.FromSeconds(90);

    // Score weights (Phase 18): each occurrence past a signal's firing point adds its penalty to the combined score. Defaults match the former hardcoded Build() weights.
    /// <summary>Score added per identical-call trigger (tool-repeat signal).</summary>
    public int ToolRepeatPenalty { get; set; } = 30;

    /// <summary>Score added per same-fingerprint failure past threshold (repeated-error signal).</summary>
    public int ErrorRepeatPenalty { get; set; } = 15;

    /// <summary>Score added per short-loop repetition past threshold (cycle signal).</summary>
    public int CyclePenalty { get; set; } = 20;

    /// <summary>Score added per repeated text/thinking block (similarity signal — supporting evidence).</summary>
    public int SimilarityPenalty { get; set; } = 15;

    /// <summary>Score added per in-window start past threshold (no-progress signal).</summary>
    public int NoProgressPenalty { get; set; } = 15;

    /// <summary>Combined score at/above which the state is Critical — the abort/auto-correction trigger. The Suspicious band stays fixed below it.</summary>
    public int CriticalScoreThreshold { get; set; } = 70;
}
