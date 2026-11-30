using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IWorkflowManagementService
{
    Task<List<WorkflowDefinitionModel>> GetWorkflowsAsync(Guid projectId);
    Task<List<WorkflowStepDefinitionModel>> GetStepsForWorkflowAsync(Guid workflowId);
    Task SaveWorkflowAsync(WorkflowDefinitionModel workflow, CancellationToken ct);
    Task SaveStepAsync(WorkflowStepDefinitionModel step, CancellationToken ct);
}
