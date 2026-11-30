using CommunityToolkit.Mvvm.ComponentModel;

using RepoWeaver.ViewModels;

namespace RepoWeaver.Models;

public class NavigationItem : ObservableObject
{
    public string Title { get; set; } = string.Empty;

    public ViewModelBase ViewModel { get; set; } = null!;
}