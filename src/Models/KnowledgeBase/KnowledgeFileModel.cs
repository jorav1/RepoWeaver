using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.Models;

public partial class KnowledgeFileModel : ObservableObject
{
    [ObservableProperty]
    private string name = "";

    [ObservableProperty]
    private string relativePath = "";

    [ObservableProperty]
    private bool isMarkdown = true;

    public override string ToString() => Name;
}