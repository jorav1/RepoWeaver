using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Models;

namespace RepoWeaver.Data.Entities;

public class PromptVariableDefinitionEntity
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public ProjectEntity Project { get; set; } = null!;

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

    public ICollection<PromptVariableValueEntity> Values { get; set; } =
        new List<PromptVariableValueEntity>();
}
