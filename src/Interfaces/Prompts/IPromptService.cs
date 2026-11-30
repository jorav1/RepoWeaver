using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IPromptService
{
    Task<IDictionary<string, string>> GetPromptsAsync();
    Task UpdateTemplateAsync(Guid templateId, string content);

    /// <summary>Returns the current saved content of a prompt template (null when no such row exists).</summary>
    Task<string?> GetTemplateContentAsync(Guid templateId);
    Task<List<WorkflowDefinitionModel>> GetWorkflowsAsync(Guid projectId);
    Task<WorkflowDefinitionModel> CreateWorkflowAsync(Guid projectId, string name, string description);

    Task<List<WorkflowStepDefinitionModel>> GetStepsForWorkflowAsync(Guid workflowId);

    /// <summary>Adds a step to the given workflow; creates its prompt template (linked both ways) and registers '<Name>Output' as a project variable when missing.</summary>
    Task<WorkflowStepDefinitionModel> CreateStepAsync(Guid projectId, Guid workflowId, WorkflowStepDefinitionModel step, CancellationToken ct);
    Task SaveWorkflowAsync(WorkflowDefinitionModel workflow, CancellationToken ct);
    Task SaveStepAsync(WorkflowStepDefinitionModel step, CancellationToken ct);
    Task<List<PromptTemplateModel>> GetPromptTemplatesAsync(Guid projectId);
}
