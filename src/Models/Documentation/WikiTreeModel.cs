using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.Models;

/// <summary>The bundled wiki's navigation tree: top-level folders plus root-level pages,
/// mirroring <see cref="KnowledgeBaseModel"/>'s folder/file shape (read-only).</summary>
public partial class WikiTreeModel : ObservableObject
{
    [ObservableProperty]
    private ObservableCollection<WikiFolderModel> folders = [];

    /// <summary>Pages at the vault root (e.g. <c>index.md</c>, <c>Project Overview.md</c>).</summary>
    [ObservableProperty]
    private ObservableCollection<WikiPageModel> rootPages = [];

    [ObservableProperty]
    private WikiFolderModel? _selectedFolder;

    partial void OnSelectedFolderChanged(WikiFolderModel? value) => SelectedPage = null;

    [ObservableProperty]
    private WikiPageModel? _selectedPage;
}