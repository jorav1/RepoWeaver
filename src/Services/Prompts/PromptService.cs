using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Helpers;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;
using RepoWeaver.Services;

namespace RepoWeaver.Services;

public class PromptService : IPromptService
{
    private readonly IDbContextFactory<RepoWeaverDbContext> _dbFactory;
    private readonly IProjectSessionService _sessionService;
    private readonly IPromptParserService _parserService;

    public PromptService(
        IDbContextFactory<RepoWeaverDbContext> dbFactory,
        IProjectSessionService sessionService,
        IPromptParserService parserService
    )
    {
        _dbFactory = dbFactory ?? throw new ArgumentNullException(nameof(dbFactory));
        _sessionService = sessionService ?? throw new ArgumentNullException(nameof(sessionService));
        _parserService = parserService ?? throw new ArgumentNullException(nameof(parserService));
    }

    public async Task<IDictionary<string, string>> GetPromptsAsync()
    {
        return await _sessionService.LoadPromptsAsync();
    }

    public async Task UpdateTemplateAsync(Guid templateId, string content)
    {
        if (_sessionService.CurrentProject == null)
            return;

        using var _db = await _dbFactory.CreateDbContextAsync();
        var template = await _db.PromptTemplates.FirstOrDefaultAsync(t => t.Id == templateId);

        if (template != null)
        {
            template.Content = content;
            template.Updated = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
    }

    /// <summary>Returns the current saved content of a prompt template (null when no such row exists).</summary>
    public async Task<string?> GetTemplateContentAsync(Guid templateId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.PromptTemplates.FirstOrDefaultAsync(t => t.Id == templateId);

        return entity?.Content;
    }

    public async Task<List<WorkflowDefinitionModel>> GetWorkflowsAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        return await _db
            .WorkflowDefinitions.Where(w => w.ProjectId == projectId && w.IsActive)
            .Select(w => w.ToModel())
            .ToListAsync();
    }

    public async Task<WorkflowDefinitionModel> CreateWorkflowAsync(Guid projectId, string name, string description)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();

        // Active on purpose: the setup view only lists active definitions.
        var entity = new WorkflowDefinitionEntity
        {
            ProjectId = projectId,
            Name = name.Trim(),
            Description = description ?? "",
            Created = DateTime.UtcNow,
            Updated = DateTime.UtcNow,
            IsActive = true,
        };

        _db.WorkflowDefinitions.Add(entity);
        await _db.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task<List<WorkflowStepDefinitionModel>> GetStepsForWorkflowAsync(Guid workflowId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var steps = await _db
            .WorkflowStepDefinitions.Include(e => e.PromptTemplate)
            .Where(wf => wf.WorkflowDefinitionId == workflowId)
            .Select(e => e.ToModel())
            .ToListAsync();

        return steps;
    }

    public async Task<WorkflowStepDefinitionModel> CreateStepAsync(Guid projectId, Guid workflowId, WorkflowStepDefinitionModel step, CancellationToken ct)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();

        int nextOrder = (await _db.WorkflowStepDefinitions.Where(s => s.WorkflowDefinitionId == workflowId).MaxAsync(s => (int?)s.Order)) ?? 0;

        string stepName = step.Name.Trim();
        // Same shape as the seeded steps' PlannerOutput/WorkerOutput — later prompts interpolate {{<name>}}.
        string outputVariable = $"{stepName}Output";

        var entity = new WorkflowStepDefinitionEntity
        {
            Name = stepName,
            WorkflowDefinitionId = workflowId,
            Description = step.Description ?? "",
            Order = nextOrder + 1,
            Type = WorkflowStepType.Agent,   // custom steps are agent turns (BuiltIn marks the seeded pipeline roles).
            Role = step.Role,
            Enabled = true,
            ContinueOnFailure = false,
            OutputVariable = outputVariable,
            PromptTemplate = new PromptTemplateEntity
            {
                Name = stepName,
                Role = step.Role ?? PromptRole.Custom,   // custom roles report no stage — the runtime treats them as None.
                Content = string.IsNullOrWhiteSpace(step.Description) ? "Describe what this step does." : step.Description.Trim(),
                Updated = DateTime.UtcNow,
            },
        };

        if (!await _db.PromptVariableDefinitions.AnyAsync(v => v.ProjectId == projectId && v.Name == outputVariable))
            _db.PromptVariableDefinitions.Add(new PromptVariableDefinitionEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = projectId,
                Name = outputVariable,
                Description = $"Output from {stepName} step",
                Type = PromptVariableType.UserEditable,   // exactly what seeding registers for the default steps.
                AllowDelete = false,
                AllowEdit = false,
            });

        _db.WorkflowStepDefinitions.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity.ToModel();
    }

 
    public async Task<List<PromptTemplateModel>> GetPromptTemplatesAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        return await _db
            .PromptTemplates.Where(t =>
                t.WorkflowStepId == null
                || _db.WorkflowStepDefinitions.Any(s =>
                    s.Id == t.WorkflowStepId && s.WorkflowDefinition.ProjectId == projectId
                )
            )
            .Select(t => new PromptTemplateModel
            {
                Id = t.Id,
                Name = t.Name,
                Role = t.Role,
                Content = t.Content,
                ContentHash = t.ContentHash,
                Updated = t.Updated,
            })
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
        entity.RequiredString = step.RequiredString;
        entity.OutputVariable = step.OutputVariable;

        await _db.SaveChangesAsync(ct);
    }
}
