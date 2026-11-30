using System;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data.Entities;

namespace RepoWeaver.Data.Entities;

public class PromptVariableValueEntity
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public ProjectEntity Project { get; set; } = null!;

    public Guid VariableDefinitionId { get; set; }
    public PromptVariableDefinitionEntity VariableDefinition { get; set; } = null!;

    public string Value { get; set; } = string.Empty;
    public DateTime Updated { get; set; }
}
