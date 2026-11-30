using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

/// <summary>Builds the same-session recovery prompt sent after a doom-loop abort (tickets #12/#15). The prompt is delivered in the SAME pi session — after abort + idle — so the original task and prior context are already present; it only needs to carry the detector's evidence and the redirect instruction. Escalates with the intervention number: the first redirect is gentle, the second (after the agent has already looped once and been redirected) is stronger.</summary>
public interface IDoomLoopRecoveryPromptBuilder
{
    /// <summary>Produces the recovery prompt for one detected doom loop. <paramref name="interventionNumber"/> is 1-based: 1 = standard redirect, 2+ = stronger (the previous redirect already failed). The fired signals come from <see cref="DoomLoopAnalysis.SignalSummary"/> so the prompt always matches what actually tripped the loop.</summary>
    string Build(DoomLoopAnalysis analysis, int interventionNumber);
}
