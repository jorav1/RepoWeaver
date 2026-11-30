using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.Models;

public partial class ProjectModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id = Guid.NewGuid();

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private bool _isActive = true;

    [ObservableProperty]
    private string _projectFolder = "";


    [ObservableProperty]
    private bool _enableDocumentation;

    [ObservableProperty]
    private string _documentationFolder = "";

    [ObservableProperty]
    private bool _enableImageContext;

     [ObservableProperty]
    private string _llmEndPoint = "";

     [ObservableProperty]
    private string _llmAuthToken = "";
    
    [ObservableProperty]
    private string _visionModelName = "";

    [ObservableProperty]
    private string _issueEnhancementEndpoint = "";

    [ObservableProperty]
    private string _issueEnhancementAuthToken = "";

    [ObservableProperty]
    private string _issueEnhancementModelName = "";

    [ObservableProperty]
     private string _defaultModelName = "";

    [ObservableProperty]
    private bool _enableGit;

    [ObservableProperty]
    private bool _enableRemoteIssues;

    [ObservableProperty]
    private int _retryCount;

    [ObservableProperty]
    private DateTime _createdAt = DateTime.UtcNow;

    [ObservableProperty]
    private DateTime _updatedAt = DateTime.UtcNow;


    public RepositorySettingsModel? RepositorySettings { get; set; }
    public IssueConfigurationModel? IssueConfiguration { get; set; }
    public DoomLoopSettingsModel? DoomLoopSettings { get; set; }

    public WorkflowRunModel[] WorkflowRuns { get; set; } = Array.Empty<WorkflowRunModel>();

    public IssueModel[] Issues { get; set; } = Array.Empty<IssueModel>();
}
