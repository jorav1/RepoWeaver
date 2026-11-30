using System;
using System.Collections.Generic;

namespace RepoWeaver.Models;

public class PromptVariableDefinitionModel
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public PromptVariableType Type { get; set; }
    public string? DefaultValue { get; set; }
    public string? ExampleValue { get; set; }
    public string? ValidationRegex { get; set; }
    public bool AllowDelete { get; set; }
    public bool AllowEdit { get; set; }
    public bool IsHidden { get; set; }
    public int SortOrder { get; set; }

    /// <summary>
    /// Returns the DefaultValue if it has text, otherwise returns the Description.
    /// </summary>
    public string DisplayContent => !string.IsNullOrWhiteSpace(DefaultValue) ? DefaultValue : Description;

    public List<PromptVariableValueModel> Values { get; set; } = new();
}
