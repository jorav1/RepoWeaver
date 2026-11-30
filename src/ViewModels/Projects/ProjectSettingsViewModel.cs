using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.ViewModels;

namespace RepoWeaver.ViewModels;

public partial class ProjectSettingsViewModel : ViewModelBase
{
    [ObservableProperty]
    private ProjectModel? _projectSettings;

    [ObservableProperty]
    private bool _secretsNeedReentry;

    private readonly IProjectSessionService _projectSessionService;
    private readonly IStorageService _storageService;
    private readonly ISecretFieldProtector _secretProtector;

    public ProjectSettingsViewModel(
        IProjectSessionService projectSessionService,
        IStorageService storageService,
        ISecretFieldProtector secretProtector
    )
    {
        _projectSessionService = projectSessionService;
        _storageService = storageService;
        _secretProtector = secretProtector;
        SecretsNeedReentry = _secretProtector.HasDecryptFailure;
        _secretProtector.DecryptFailed += () => SecretsNeedReentry = true;
        // Subscribe to MainWindowViewModel's ProjectChanged event
        _projectSessionService.CurrentProjectChanged += OnCurrentProjectChanged;
    }

    private async void OnCurrentProjectChanged(object? sender, ProjectModel? project)
    {
        if (project == null)
            return;
        ProjectSettings = project;
    }

    [RelayCommand]
    private async Task SelectFolderAsync()
    {
        var folder = await _storageService.OpenFolderAsync();
        if (!string.IsNullOrWhiteSpace(folder) && ProjectSettings != null)
        {
            ProjectSettings.ProjectFolder = folder;
        }
    }
}
