using CommunityToolkit.Mvvm.ComponentModel;
using RepoWeaver.Models;
using RepoWeaver.ViewModels;
namespace RepoWeaver.ViewModels;
public partial class RepositorySettingsViewModel : ViewModelBase
{
    [ObservableProperty]
    private RepositorySettingsModel? _settings;

    [ObservableProperty]
    private ProjectModel? _project;

    public void SetProject(ProjectModel? project)
    {
        Project = project;
        Settings = project?.RepositorySettings;
    }
}