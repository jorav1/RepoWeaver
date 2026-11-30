using System;
using System.Collections.Generic;

namespace RepoWeaver.Models;

public class PromptTemplateModel
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid PromptPackId { get; set; }
    public PromptRole Role { get; set; }
    public string Content { get; set; } = string.Empty;
    public string ContentHash { get; set; } = string.Empty;
    public DateTime Updated { get; set; }

    public List<PromptTemplateVariableModel> TemplateVariables { get; set; } = new();
    public List<string> DiscoveredVariables { get; set; } = new();
}
