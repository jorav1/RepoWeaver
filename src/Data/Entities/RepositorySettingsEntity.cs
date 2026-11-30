using System;
using RepoWeaver.Data;

namespace RepoWeaver.Data.Entities;

public class RepositorySettingsEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ProjectId { get; set; }

    public ProjectEntity Project { get; set; } = null!;

    public RepositoryProvider Provider { get; set; }

    public string RepositoryUrl { get; set; } = "";

    public string Owner { get; set; } = "";

    public string RepositoryName { get; set; } = "";

    public string Username { get; set; } = "";

    public string Password { get; set; } = "";

    public string AccessToken { get; set; } = "";

    /// <summary>
    /// Optional SSH private key path.
    /// </summary>
    public string SshKeyPath { get; set; } = "";

    public bool UseSsh { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Provider specific JSON.
    /// Keeps schema simple.
    /// </summary>
    public string ProviderSettingsJson { get; set; } = "";

    public string DefaultBranch { get; set; } = "main";


    /// <summary>
    /// Prefix for generated branches.
    /// Example: ai/
    /// </summary>
    public string BranchPrefix { get; set; } = "ai/";

    public bool AutoFetch { get; set; }

    public bool AutoPush { get; set; }

    public bool AutoPullRequest { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
