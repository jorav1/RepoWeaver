using System;
using RepoWeaver.Data;

namespace RepoWeaver.Data.Entities;

public class IssueSourceEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid IssueConfigurationId { get; set; }

    public IssueConfigurationEntity IssueConfiguration { get; set; } = null!;

    public string Name { get; set; } = "";

    public IssueProvider Provider { get; set; }

    /// <summary>
    /// Base server URL.
    /// Example:
    /// https://github.com
    /// https://jira.company.com
    /// </summary>
    public string BaseUrl { get; set; } = "";

    public string OwnerOrOrganization { get; set; } = "";

    public string RepositoryOrProject { get; set; } = "";

    public string Username { get; set; } = "";

    public string Password { get; set; } = "";

    public string AccessToken { get; set; } = "";

    public bool Enabled { get; set; } = true;

    public bool IsDefault { get; set; }

    /// <summary>
    /// Provider specific settings.
    /// Example:
    /// Jira board
    /// Azure organization
    /// etc.
    /// </summary>
    public string ProviderSettingsJson { get; set; } = "";

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
