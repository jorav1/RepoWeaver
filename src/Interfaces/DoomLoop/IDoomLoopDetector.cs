using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

/// <summary>Folds normalized Pi session events into doom-loop readings — O(1) state, one instance per live Pi session; each threshold accumulates weight per occurrence so a single stuck signal can reach critical (Phase-10 revision), no abort or recovery behavior.</summary>
public interface IDoomLoopDetector
{
    /// <summary>Current view without consuming anything — Score 0 / Normal until the first start frame; SignalSummary reports why any state was reached.</summary>
    DoomLoopAnalysis Current { get; }

    /// <summary>Folds one normalized event into bounded per-signal state (tool repeat, error fingerprint streak, short name cycles, text similarity, action rate) and returns the current readings.</summary>
    DoomLoopAnalysis Update(AgentProgressEventModel e);

    /// <summary>Drops session state — reuse this instance for another Pi session (call before feeding it).</summary>
    void Reset();
}
