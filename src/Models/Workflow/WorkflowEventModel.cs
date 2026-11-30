using System;
using System.Text.Json;
using RepoWeaver.Data;

namespace RepoWeaver.Models;

public sealed class WorkflowEventModel
{
    public Guid Id { get; set; }

    public Guid WorkflowRunId { get; set; }

    public WorkflowEventType Type { get; set; }

    public WorkflowStage Stage { get; set; }

    public DateTime Timestamp { get; set; }

    public bool Success { get; set; }

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    public string PayloadJson { get; set; } = "";

    public string StatusIcon => Success ? "✔" : "✖";

    // ---- Display properties (history view) — status colors mirror Themes/Colors.axaml. ----

    public string StatusColor => Success ? "#4CAF50" : "#D32F2F";

    /// <summary>Offset from run start, annotated by HistoryViewModel at load time.</summary>
    public string RelativeTime { get; set; } = "";

    public bool HasPayload => !string.IsNullOrEmpty(PayloadJson);

    /// <summary>Description shown in step details; empty when it just repeats the title.</summary>
    public string BodyText => Description == Title ? "" : Description;

    /// <summary>Payload as display text: JSON-quoted strings are unwrapped to raw text.</summary>
    public string? PayloadText
    {
        get
        {
            if (string.IsNullOrWhiteSpace(PayloadJson)) return null;
            try
            {
                var text = JsonSerializer.Deserialize<string>(PayloadJson);
                if (text is not null) return text;
            }
            catch (JsonException)
            {
                // Not a plain JSON string — the raw payload below is already displayable.
            }
            return PayloadJson;
        }
    }

    public string TimestampText => HistoryDisplay.FormatLocal(Timestamp);

    public string StageLabel =>
        Stage switch
        {
            WorkflowStage.None => "General",
            WorkflowStage.CreatingBranch => "Creating Branch",
            WorkflowStage.CreatingSnapshot => "Snapshot",
            WorkflowStage.Planning => "Planning",
            WorkflowStage.Coding => "Coding",
            WorkflowStage.Reviewing => "Reviewing",
            WorkflowStage.Building => "Building",
            WorkflowStage.Committing => "Committing",
            WorkflowStage.Merging => "Merging",

            WorkflowStage.Documentation => "Documentation",
            WorkflowStage.Completed => "Completed",
            WorkflowStage.Failed => "Failed",
            _ => Stage.ToString()
        };
}
