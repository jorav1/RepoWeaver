using System;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

public class WorkflowStepDefinitionEntity
{
    public Guid Id { get; set; }
    public Guid WorkflowDefinitionId { get; set; }
    public WorkflowDefinitionEntity WorkflowDefinition { get; set; } = null!;

    public int Order { get; set; }
    public WorkflowStepType Type { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public string ModelName{get;set;} = string.Empty;

    public string? BuiltInStepName { get; set; }
    public Guid? PromptTemplateId { get; set; }
    public PromptTemplateEntity? PromptTemplate { get; set; }
    public PromptRole? Role { get; set; }

    public bool ContinueOnFailure { get; set; }
    public int RetryCount { get; set; }
    public bool Enabled { get; set; } = true;
    public string? Condition { get; set; }

    // Required case-sensitive substring of the step named by Condition's raw output (fork gates); empty = off.
    public string? RequiredString { get; set; }

    public string OutputVariable { get; set; } = string.Empty;
}
