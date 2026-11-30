using System;
using Microsoft.EntityFrameworkCore;

namespace RepoWeaver.Data.Entities;

public class PromptTemplateVariableEntity
{
    public Guid Id { get; set; }
    public Guid PromptTemplateId { get; set; }
    public PromptTemplateEntity PromptTemplate { get; set; } = null!;

    public Guid PromptVariableDefinitionId { get; set; }
    public PromptVariableDefinitionEntity PromptVariableDefinition { get; set; } = null!;

    public bool Required { get; set; }
    public int SortOrder { get; set; }
}
