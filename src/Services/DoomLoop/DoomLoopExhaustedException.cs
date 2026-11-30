using System;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

/// <summary>
/// Thrown when a persistent worker turn keeps doom-looping and the automatic recovery budget is exhausted (ticket #16).
/// Carries the detector's final reading so the failure path can record WHY the attempt failed. Routed through the
/// existing workflow failure path: the run is marked Failed with this message as its summary, the diagnostic stream is
/// already persisted, and no partial assistant output is ever recorded as successful step output (the aborted turns all
/// returned Success=false). A normal retry of the issue opens a fresh Pi RPC session — never this exhausted one.
/// </summary>
public sealed class DoomLoopExhaustedException : Exception
{
    /// <summary>The stop reason recorded on the failed run — stable string so callers/queries can match it.</summary>
    public const string StopReason = "doom-loop-exhausted";

    /// <summary>The detector reading at the moment recovery was exhausted (score + fired signals) — diagnostic evidence.</summary>
    public DoomLoopAnalysis Analysis { get; }

    public DoomLoopExhaustedException(DoomLoopAnalysis analysis)
        : base($"Doom-loop recovery exhausted ({StopReason}): state={analysis.State}, score={analysis.Score}. {analysis.SignalSummary}")
    {
        Analysis = analysis;
    }
}
