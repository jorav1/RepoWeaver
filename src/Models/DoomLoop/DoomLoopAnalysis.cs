namespace RepoWeaver.Models;

// Point-in-time readings from one doom-loop detector — immutable. State is the combined score band (Phase-10 revision: <40 Normal, 40–69 Suspicious, ≥70 Critical; a single stuck signal can reach it by re-firing, and the score decays to zero after five minutes without growth); Streak and the trailing fields are raw per-signal readings whose thresholds live on DoomLoopOptions.
public sealed record DoomLoopAnalysis(
    DoomLoopState State, int Streak,
    int RepeatedErrors = 0,   // consecutive effectively-identical failed tool results (error-fingerprint streak).
    int CycleLength = 0,     // best repeated period among recent starts; 0 while none exists yet.
    int CycleRepeats = 0,    // full repetitions of that period ending at the tail.
    double TextSimilarity = 0.0,   // max Dice similarity of the latest closed text/thinking block vs earlier ones — supporting evidence only.
    int RecentActions = 0,        // tool starts inside NoProgressTimeThreshold.
    int Score = 0,                // combined weighted score — per-occurrence accumulation clamped to the spec ceiling of 95; zeroed after five minutes without growth (Phase-10 revision).
    string SignalSummary = "");   // human why-report — exact ticket format: Score line + fired signal list in ticket order.
