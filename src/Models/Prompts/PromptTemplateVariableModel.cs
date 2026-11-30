using System;

namespace RepoWeaver.Models;

public class PromptTemplateVariableModel
{
    public Guid Id { get; set; }
    public Guid PromptTemplateId { get; set; }
    public Guid PromptVariableDefinitionId { get; set; }
    public bool Required { get; set; }
    public int SortOrder { get; set; }
}
