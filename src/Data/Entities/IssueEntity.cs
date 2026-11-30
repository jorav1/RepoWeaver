using System;
using System.Collections.Generic;

namespace RepoWeaver.Data.Entities;

public class IssueEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }

    public ProjectEntity Project { get; set; } = null!;

    public string RemoteIssueId { get; set; } = "";

    public string Title { get; set; } = "";

    public string Description { get; set; } = "";

    public string State { get; set; } = "";

    /// <summary>
    /// Workflow status of this issue. Completed only once the work is merged back to main.
    /// </summary>
    public WorkflowStatus Status { get; set; } = WorkflowStatus.Pending;

    public string Author { get; set; } = "";

    public List<string> Labels { get; set; } = new();

    public string Assignee { get; set; } = "";

    public List<IssueContextEntity> Context { get; set; } = new();

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public DateTime LastSynced { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// The hash of the remote issue content to detect changes.
    /// </summary>
    public string Hash { get; set; } = "";
}
