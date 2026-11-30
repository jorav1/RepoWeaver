using System.Collections.ObjectModel;

namespace RepoWeaver.Models;

public class PromptTreeItem
{
    public string Name { get; set; } = string.Empty;
    public bool IsFolder { get; set; }
    public ObservableCollection<PromptTreeItem> Children { get; set; } = new();
    public string? FileName { get; set; } // Only for leaf nodes (prompts)
}
