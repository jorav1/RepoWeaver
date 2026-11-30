using System;

namespace RepoWeaver.Models;

public class PromptVariableValueModel
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid VariableDefinitionId { get; set; }
    public string Value { get; set; } = string.Empty;
    public DateTime Updated { get; set; }
}
