using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.Models;

/// <summary>A top-level folder in the bundled wiki (e.g. <c>Architecture</c>).</summary>
public partial class WikiFolderModel : ObservableObject
{
    [ObservableProperty]
    private string name = "";

    /// <summary>Folder's vault-relative path (e.g. <c>Architecture</c>).</summary>
    [ObservableProperty]
    private string relativePath = "";

    [ObservableProperty]
    private ObservableCollection<WikiPageModel> pages = [];
}