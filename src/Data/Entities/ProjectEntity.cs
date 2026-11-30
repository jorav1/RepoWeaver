using System;
using System.Collections.Generic;
using System.Dynamic;

namespace RepoWeaver.Data.Entities;

public class ProjectEntity
{
    public Guid Id { get; set; } = Guid.Empty;

    public string Name { get; set; } = "";

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Brief overview of the project's purpose and scope.
    /// </summary>
    public string? Description { get; set; }


    public string ProjectFolder { get; set; } = "";


    public bool EnableDocumentation { get; set; }

    public string DocumentationFolder { get; set; } = "";


    public bool EnableImageContext {get;set;}

    public bool EnableGit { get; set; }
    public bool EnableRemoteIssues { get; set; } = true;
    public int RetryCount { get; set; }

    public string LlmEndpoint {get;set;} ="";
    public string LlmAuthToken {get;set;} ="";
    public string VisionModelName{get;set;} ="";
    public string IssueEnhancementEndpoint { get; set; } = "";
    public string IssueEnhancementAuthToken { get; set; } = "";
    public string IssueEnhancementModelName { get; set; } = "";

    public string DefaultModelName{get;set;} ="";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation

    public Guid? RepositorySettingsId { get; set; }
    public RepositorySettingsEntity? RepositorySettings { get; set; } = new();

    public Guid? IssueConfigurationId { get; set; }
    public IssueConfigurationEntity? IssueConfiguration { get; set; } = new();

    public Guid? DoomLoopSettingsId { get; set; }
    public DoomLoopSettingsEntity? DoomLoopSettings { get; set; } = new();

    public List<WorkflowRunEntity> WorkflowRuns { get; set; } = new();

    public List<IssueEntity> Issues { get; set; } = new();
}
