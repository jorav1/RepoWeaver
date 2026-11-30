using System.Collections.Generic;
using RepoWeaver.Data;

namespace RepoWeaver.Models;

public class PromptFileModel
{
    public string Name { get; set; } = string.Empty;
    public PromptType Type { get; set; }
    public string FullPrompt { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public List<string> DiscoveredVariables { get; set; } = new();
}
