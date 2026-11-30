using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.ViewModels;

public partial class SettingsViewModel : ViewModelBase, IDisposable
{
    [ObservableProperty]
    private ProjectModel? _selectedProject;

    public ICommand SaveSettingsCommand => new RelayCommand(async () => await SaveSettingsAsync());

    public ICommand CreateProjectCommand =>
        new RelayCommand(async () => await CreateProjectAsync());

    private readonly IProjectSessionService _projectSessionService;
    private readonly IProjectService _projectService;
    private readonly ISettingsService _settingsService;

    [ObservableProperty]
    private IssueConfigurationViewModel? _issueConfiguration;

    [ObservableProperty]
    private ProjectSettingsViewModel? _projectSettings;

    [ObservableProperty]
    private DoomLoopDetectorSettingsViewModel? _doomLoopDetectorSettings;

    [ObservableProperty]
    private SecuritySettingsViewModel? _securitySettings;

    public SettingsViewModel(
        IProjectSessionService projectSessionService,
        IProjectService projectService,
        ISettingsService settingsService,
        IssueConfigurationViewModel issueConfigurationViewModel,
        ProjectSettingsViewModel projectSettingsViewModel,
        DoomLoopDetectorSettingsViewModel doomLoopDetectorSettingsViewModel,
        SecuritySettingsViewModel securitySettingsViewModel
    )
    {
        _projectSessionService =
            projectSessionService ?? throw new ArgumentNullException(nameof(projectSessionService));
        _projectService = projectService ?? throw new ArgumentNullException(nameof(projectService));
        _settingsService =
            settingsService ?? throw new ArgumentNullException(nameof(settingsService));

        // Subscribe to MainWindowViewModel's ProjectChanged event
        _projectSessionService.CurrentProjectChanged += OnCurrentProjectChanged;

        IssueConfiguration = issueConfigurationViewModel;
        ProjectSettings = projectSettingsViewModel;
        DoomLoopDetectorSettings = doomLoopDetectorSettingsViewModel;
        SecuritySettings = securitySettingsViewModel;
    }

    public void Dispose()
    {
        _projectSessionService.CurrentProjectChanged -= OnCurrentProjectChanged;
    }

    private async void OnCurrentProjectChanged(object? sender, ProjectModel? project)
    {
        if (project == null)
            return;
        SelectedProject = project;
    }

    public void UpdateSelectedProjectId()
    {
        SelectedProject = _projectSessionService.CurrentProject;
    }

    private async Task SaveSettingsAsync()
    {
        if (SelectedProject != null)
        {
            // 1. Persist the project and get the new instance from the service
            var updatedProject = await _projectService.UpdateProjectAsync(SelectedProject);

            if (updatedProject.RepositorySettings != null)
            {
                await _settingsService.UpdateRepositorySettingsAsync(
                    updatedProject.RepositorySettings,
                    updatedProject.Id
                );
            }

            if (IssueConfiguration?.IssueConfig != null)
            {
                await _settingsService.UpdateIssueConfigurationAsync(
                    IssueConfiguration.IssueConfig,
                    updatedProject.Id
                );
            }

            if (DoomLoopDetectorSettings?.DoomLoopSettings != null)
            {
                await _settingsService.UpdateDoomLoopSettingsAsync(
                    DoomLoopDetectorSettings.DoomLoopSettings,
                    updatedProject.Id
                );
            }

            // 3. Sync the session service to ensure all other view models are notified correctly
            await _projectSessionService.SetCurrentProjectAsync(updatedProject);

            // 4. Finally, update the local selected project property and trigger a refresh
            SelectedProject = updatedProject;
            // OnCurrentProjectChanged(null, updatedProject);
        }
    }

    private async Task CreateProjectAsync()
    {
        if (SelectedProject == null)
            return;

        var model = new ProjectModel
        {
            Name = SelectedProject.Name,
            Description = SelectedProject.Description,
            ProjectFolder = SelectedProject.ProjectFolder,
        };

        await _projectService.CreateProjectAsync(model);
    }
}
