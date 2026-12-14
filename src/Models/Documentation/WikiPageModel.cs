using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.Models;

/// <summary>A single bundled wiki page. <see cref="Path"/> is the vault-relative resource path
/// (e.g. <c>Architecture/Overview.md</c>); <see cref="Content"/> is the page body with YAML frontmatter removed.</summary>
public partial class WikiPageModel : ObservableObject
{
    [ObservableProperty]
    private string path = "";

    [ObservableProperty]
    private string title = "";

    /// <summary>Owning folder's vault-relative path (empty for root-level pages).</summary>
    [ObservableProperty]
    private string folder = "";

    [ObservableProperty]
    private string content = "";
}