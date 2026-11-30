using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

public class WorkflowManagementService : IWorkflowManagementService
{
    private readonly IDbContextFactory<RepoWeaverDbContext> _dbFactory;

    public WorkflowManagementService(IDbContextFactory<RepoWeaverDbContext> dbFactory)
    {
        _dbFactory = dbFactory ?? throw new ArgumentNullException(nameof(dbFactory));
    }

    public async Task<List<WorkflowDefinitionModel>> GetWorkflowsAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        return await _db
            .WorkflowDefinitions.Where(w => w.ProjectId == projectId && w.IsActive)
            .Select(w => w.ToModel())
            .ToListAsync();
    }

    public async Task<List<WorkflowStepDefinitionModel>> GetStepsForWorkflowAsync(Guid workflowId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        return await _db
            .WorkflowStepDefinitions.Include(e => e.PromptTemplate)
            .Where(wf => wf.WorkflowDefinitionId == workflowId)
            .Select(e => e.ToModel())
            .ToListAsync();
    }

    public async Task SaveWorkflowAsync(WorkflowDefinitionModel workflow, CancellationToken ct)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.WorkflowDefinitions.FindAsync(workflow.Id);
        if (entity == null)
            throw new Exception("Workflow not found.");

        workflow.UpdateEntity(entity);
        await _db.SaveChangesAsync(ct);
    }

    public async Task SaveStepAsync(WorkflowStepDefinitionModel step, CancellationToken ct)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.WorkflowStepDefinitions.FindAsync(step.Id);
        if (entity == null)
            throw new Exception("Step not found.");

        entity.Name = step.Name;
        entity.Description = step.Description;
        entity.Order = step.Order;
        entity.Type = step.Type;
        entity.BuiltInStepName = step.BuiltInStepName;
        entity.PromptTemplateId = step.PromptTemplateId;
        entity.Role = step.Role;
        entity.ContinueOnFailure = step.ContinueOnFailure;
        entity.RetryCount = step.RetryCount;
        entity.Enabled = step.Enabled;
        entity.Condition = step.Condition;
        entity.OutputVariable = step.OutputVariable;

        await _db.SaveChangesAsync(ct);
    }
}
