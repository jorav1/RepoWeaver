using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;

namespace RepoWeaver.ViewModels;

public partial class CreateNewProjectViewModel : ViewModelBase
{
    private readonly IProjectService _projectService;
    private readonly IProjectSessionService _projectSessionService;
    private readonly IStorageService _storageService;

    public CreateNewProjectViewModel(
        IProjectService projectService,
        IProjectSessionService projectSessionService,
        IStorageService storageService
    )
    {
        _projectService = projectService ?? throw new ArgumentNullException(nameof(projectService));
        _projectSessionService =
            projectSessionService ?? throw new ArgumentNullException(nameof(projectSessionService));
        _storageService = storageService;

        // Initialize the model with default sub-models to avoid null reference exceptions in UI
        ProjectModel model = new ProjectModel
        {
            ProjectFolder = "Path-to-project",
            RepositorySettings = new RepositorySettingsModel
            {
                Provider = RepositoryProvider.Gitea,
            },
            IssueConfiguration = new IssueConfigurationModel
            {
                Sources = new List<IssueSourceModel> { new IssueSourceModel() },
                Filters = new List<IssueFilterModel> { new IssueFilterModel() },
            },
        };

        _projectModel = model;
    }

    public ObservableCollection<IssueProvider> IssueProviders { get; } =
        new()
        {
            IssueProvider.GitHub,
            IssueProvider.Gitea,
            IssueProvider.Jira,
            IssueProvider.AzureDevOps,
            IssueProvider.GitLab,
        };

    public ObservableCollection<RepositoryProvider> RepositoryProviders { get; } =
        new()
        {
            RepositoryProvider.GitHub,
            RepositoryProvider.Gitea,
            RepositoryProvider.Bitbucket,
            RepositoryProvider.AzureDevOps,
            RepositoryProvider.GitLab,
        };

    [ObservableProperty]
    private ProjectModel _projectModel = new();

    [ObservableProperty]
    private bool _isBusy;

    public event EventHandler? RequestClose;

    [RelayCommand]
    private async Task SelectFolderAsync()
    {
        var folder = await _storageService.OpenFolderAsync();
        if (!string.IsNullOrWhiteSpace(folder))
        {
            ProjectModel.ProjectFolder = folder;
        }
    }

    [RelayCommand]
    private async Task CreateProjectAsync()
    {
        IsBusy = true;
        try
        {
            var result = await _projectService.CreateProjectAsync(ProjectModel);
            await _projectSessionService.SetCurrentProjectAsync(result);
            RequestClose?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ErrorService.Instance.ReportError("Failed to create project.", ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        RequestClose?.Invoke(this, EventArgs.Empty);
    }
}
