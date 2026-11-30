using System;
using System.Collections.Generic;
using RepoWeaver.Data;

namespace RepoWeaver.Models;

public sealed class WorkflowRunModel
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    /// <summary>
    /// Id of the issue in local database
    /// </summary>
    public Guid IssueId {get;set;}


    /// <summary>
    /// Externally fetched issue from jira/gitea etc
    /// </summary>
    public string RemoteIssueId { get; set; } = "";

    public string IssueTitle { get; set; } = "";

    public string Branch { get; set; } = "";

    public WorkflowStatus Status { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? FinishedAt { get; set; }

    public string FinalCommitSha { get; set; } = "";

    public string Summary { get; set; } = "";

    public List<WorkflowEventModel> Events { get; set; } = [];

    // ---- Display properties (history view) — status colors mirror Themes/Colors.axaml. ----

    public string StatusColor =>
        Status switch
        {
            WorkflowStatus.Completed => "#4CAF50",
            WorkflowStatus.Failed or WorkflowStatus.Cancelled => "#D32F2F",
            WorkflowStatus.Running => "#FFB300",
            _ => "#C0C0C0"
        };

    public string IssueRef => string.IsNullOrEmpty(RemoteIssueId) ? "" : $"#{RemoteIssueId}";

    public string StartedText => HistoryDisplay.FormatLocal(StartedAt);

    public string FinishedText => FinishedAt is { } f ? HistoryDisplay.FormatLocal(f) : "";

    public string DurationText => FinishedAt is { } f ? HistoryDisplay.FormatSpan(f - StartedAt) : "—";

    public string StatusIcon =>
        Status switch
        {
            WorkflowStatus.Completed => "✔",
            WorkflowStatus.Failed => "✖",
            WorkflowStatus.Running => "▶",
            _ => "●",
        };
}
