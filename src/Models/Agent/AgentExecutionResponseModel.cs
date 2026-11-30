using System.Collections.Generic;

namespace RepoWeaver.Models;

public class AgentExecutionResultModel
{
    public bool Success { get; set; }
    /// <summary>True when this turn was aborted in-place (doom-loop recovery) — its partial assistant text and tool output are live-stream only and must NOT be treated as the step's authoritative output.</summary>
    public bool Aborted { get; set; }

    public string RawOutput { get; set; } = "";

    public string SessionId { get; set; } = "";

    public string Model { get; set; } = "";

    /// <summary>Pi-reported usage for this send — prompt/prefill side (summed across the run's LLM responses).</summary>
    public long? InputTokens { get; set; }

    /// <summary>Generation-side counterpart of <see cref="InputTokens"/>.</summary>
    public long? OutputTokens { get; set; }

    public decimal? EstimatedCost { get; set; }

    public List<string> ToolCalls { get; set; } = new();

    public List<string> Warnings { get; set; } = new();
}