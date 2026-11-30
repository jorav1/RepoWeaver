using System.Collections.Generic;
using RepoWeaver.Helpers;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

/// <summary>Builds the same-session doom-loop recovery prompt from a detector reading (ticket #12). Reuses the detector's own fired-signal list — the "- " bullets in <see cref="DoomLoopAnalysis.SignalSummary"/> — as the evidence, so the prompt always matches what actually tripped the loop instead of re-deriving thresholds here.</summary>
public sealed class DoomLoopRecoveryPromptBuilder : IDoomLoopRecoveryPromptBuilder
{
    public string Build(DoomLoopAnalysis analysis, int interventionNumber)
    {
        var signals = ExtractSignalLines(analysis.SignalSummary);
        // First redirect is gentle; once the agent has already looped and been redirected, escalate to the stronger prompt (ticket #15).
        return interventionNumber >= 2
            ? FullPrompts.GetDoomLoopRecoveryPromptStrong(signals)
            : FullPrompts.GetDoomLoopRecoveryPrompt(signals);
    }

    // The detector's SignalSummary is "Score: N\n\nSignals:\n- name1\n- name2\n" — the fired signals are exactly the "- " lines. Reusing them keeps the prompt's evidence in lockstep with the detector.
    private static string ExtractSignalLines(string signalSummary)
    {
        var bullets = new List<string>();
        foreach (var raw in signalSummary.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("- "))
                bullets.Add(line);
        }
        return bullets.Count > 0 ? string.Join("\n", bullets) : "- (no individual signal recorded — combined score tripped the loop)";
    }
}
