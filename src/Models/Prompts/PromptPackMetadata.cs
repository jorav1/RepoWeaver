using System;

namespace RepoWeaver.Models;

public class PromptPackMetadata
{
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = "v1.0";
    public string Description { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public DateTime Created { get; set; } = DateTime.UtcNow;
}
