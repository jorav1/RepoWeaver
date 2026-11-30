using System;

namespace RepoWeaver.Data.Entities;

public class IssueFilterEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid IssueConfigurationId { get; set; }

    public IssueConfigurationEntity IssueConfiguration { get; set; } = null!;

    public string Name { get; set; } = "";

    /// <summary>
    /// Human-readable filter expression.
    /// Examples:
    ///
    /// label=ready
    /// state=open
    /// milestone=v1
    /// assignee=none
    /// </summary>
    public string FilterExpression { get; set; } = "";

    public int Priority { get; set; }

    public bool Enabled { get; set; } = true;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
