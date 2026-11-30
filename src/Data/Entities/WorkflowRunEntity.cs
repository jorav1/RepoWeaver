using System;
using System.Collections.Generic;
using RepoWeaver.Data;

namespace RepoWeaver.Data.Entities;

public class WorkflowRunEntity
{
    public Guid Id { get; set; } = Guid.Empty;

    public Guid ProjectId { get; set; }

    public ProjectEntity Project { get; set; } = null!;

    /// <summary>
    /// IssueId in local database
    /// </summary>
    public Guid IssueId {get;set;}

    /// <summary>
    /// External issue identifier.
    /// Example:
    /// 123
    /// BS-42
    /// PROJ-101
    /// </summary>
    public string RemoteIssueId { get; set; } = "";

    public string IssueTitle { get; set; } = "";

    public string Branch { get; set; } = "";

    public WorkflowStatus Status { get; set; }

    public int TotalRetries { get; set; }

    /// <summary>
    /// Final git commit hash.
    /// </summary>
    public string FinalCommitSha { get; set; } = "";

    /// <summary>
    /// Human readable summary.
    /// </summary>
    public string Summary { get; set; } = "";

    /// <summary>Pi-reported usage summed across every send in this run — the prompt/prefill side.</summary>
    public long InputTokens { get; set; }

    /// <summary>Generation-side counterpart of <see cref="InputTokens"/> (same sum, output tokens).</summary>
    public long OutputTokens { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? FinishedAt { get; set; }

    public TimeSpan? Duration => FinishedAt is null ? null : FinishedAt - StartedAt;

    public ICollection<WorkflowEventEntity> Events { get; set; } = [];
}
