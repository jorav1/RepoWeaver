using CommunityToolkit.Mvvm.ComponentModel;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.ViewModels;

public partial class DoomLoopDetectorSettingsViewModel : ViewModelBase
{
    [ObservableProperty]
    private DoomLoopSettingsModel? _doomLoopSettings;

    private readonly IProjectSessionService _projectSessionService;

    public DoomLoopDetectorSettingsViewModel(IProjectSessionService projectSessionService)
    {
        _projectSessionService = projectSessionService;
        // Subscribe to MainWindowViewModel's ProjectChanged event
        _projectSessionService.CurrentProjectChanged += OnCurrentProjectChanged;
    }

    private void OnCurrentProjectChanged(object? sender, ProjectModel? project)
    {
        if (project == null)
            return;
        // Projects created before this feature have no row — fall back to the defaults so the tab is always editable.
        DoomLoopSettings = project.DoomLoopSettings ?? new DoomLoopSettingsModel();
    }
}
