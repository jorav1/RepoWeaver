using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using RepoWeaver.Data;

namespace RepoWeaver.Models;

public partial class IssueConfigurationModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id;

    [ObservableProperty]
    private int _maxIssuesToRetrieve;

    public List<IssueSourceModel> Sources { get; set; } = new();

    public List<IssueFilterModel> Filters { get; set; } = new();
}

public partial class IssueSourceModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id = Guid.Empty;

    [ObservableProperty]
    private Guid _issueConfigurationId;

    public IssueConfigurationModel? IssueConfiguration { get; set; }

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private IssueProvider _provider;

    public string BaseUrl { get; set; } = "";

    public string OwnerOrOrganization { get; set; } = "";

    public string RepositoryOrProject { get; set; } = "";

    public string Username { get; set; } = "";

    public string Password { get; set; } = "";

    public string AccessToken { get; set; } = "";

    [ObservableProperty]
    private bool _enabled = true;

    [ObservableProperty]
    private bool _isDefault;

    public string ProviderSettingsJson { get; set; } = "";

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public partial class IssueFilterModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id = Guid.Empty;

    [ObservableProperty]
    private Guid _issueConfigurationId;

    public IssueConfigurationModel? IssueConfiguration { get; set; }

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _filterExpression = "";

    public int Priority { get; set; }

    [ObservableProperty]
    private bool _enabled = true;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
