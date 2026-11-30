using RepoWeaver.Data;

namespace RepoWeaver.Models;

public class AgentProgressEventModel
{
    public string SessionId { get; set; } = "";

    public AgentType AgentType { get; set; }

    public AgentProgressType ProgressType { get; set; }

    public WorkflowStage Stage { get; set; }

    public WorkflowEventType EventType { get; set; }

    // What this event is carrying (assistant text by default); ToolName rides along for tool_* events.
    public AgentActivity Activity { get; set; } = AgentActivity.Text;

    /// <summary>Pi-reported usage for one completed response batch (Activity == UsageReported) — prompt/prefill tokens. Nullable: no counts ride on content deltas or log lines.</summary>
    public long? InputTokens { get; set; }

    /// <summary>Generation-side counterpart of <see cref="InputTokens"/>.</summary>
    public long? OutputTokens { get; set; }

    public string? ToolName { get; set; }

    // Serialized tool input (the frame's args, as pi sent it) — stays a plain string here so protocol JSON never crosses out of the session layer.
    public string? ToolArgsJson { get; set; }

    public string Message { get; set; } = "";

    public string CurrentBranch { get; set; } = "";

    public string HistoryTitle { get; set; } = "";

    public bool Success { get; set; }

    // Session RPC frame (streaming text/thinking delta or tool start/update/complete): feeds only the live stream tab — never Logs/history.
    public bool IsSessionFrame => ProgressType == AgentProgressType.Streaming || Activity != AgentActivity.Text;
}
