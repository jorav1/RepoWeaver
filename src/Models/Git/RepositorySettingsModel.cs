using System;
using CommunityToolkit.Mvvm.ComponentModel;
using RepoWeaver.Data;

namespace RepoWeaver.Models;

public partial class RepositorySettingsModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id = Guid.NewGuid();

    [ObservableProperty]
    private RepositoryProvider _provider;

    [ObservableProperty]
    private string _repositoryUrl = "";

    [ObservableProperty]
    private string _owner = "";

    [ObservableProperty]
    private string _repositoryName = "";

    [ObservableProperty]
    private string _username = "";

    [ObservableProperty]
    private string _password = "";

    [ObservableProperty]
    private string _accessToken = "";

    [ObservableProperty]
    private bool _useSsh;

    [ObservableProperty]
    private string? _sshKeyPath = "";

    [ObservableProperty]
    private bool _enabled = true;

    [ObservableProperty]
    private string _defaultBranch = "main";

    [ObservableProperty]
    private string _branchPrefix = "ai/";

    [ObservableProperty]
    private bool _autoFetch;

    [ObservableProperty]
    private bool _autoPush;

    [ObservableProperty]
    private bool _autoPullRequest;
}