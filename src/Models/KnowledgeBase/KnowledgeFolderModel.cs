using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;

namespace RepoWeaver.Models;

public partial class KnowledgeFolderModel : ObservableObject
{
    [ObservableProperty]
    private string name = "";

    [ObservableProperty]
    private string relativePath = "";

    [ObservableProperty]
    private ObservableCollection<KnowledgeFileModel> files = [];

    public override string ToString() => Name;
}