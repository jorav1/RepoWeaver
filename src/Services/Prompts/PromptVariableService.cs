using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

public interface IPromptVariableService
{
    Task<IEnumerable<PromptVariableDefinitionModel>> GetVariablesAsync();
    Task AddVariableAsync(PromptVariableDefinitionModel variable);
    Task UpdateVariableAsync(PromptVariableDefinitionModel variable);
    Task DeleteVariableAsync(Guid variableId);
}

public class PromptVariableService : IPromptVariableService
{
    private readonly IDbContextFactory<RepoWeaverDbContext> _dbFactory;
    private readonly IProjectSessionService _projectSessionService;

    public PromptVariableService(
        IDbContextFactory<RepoWeaverDbContext> dbFactory,
        IProjectSessionService projectSessionService
    )
    {
        _dbFactory = dbFactory ?? throw new ArgumentNullException(nameof(dbFactory));
        _projectSessionService =
            projectSessionService ?? throw new ArgumentNullException(nameof(projectSessionService));
    }

    public async Task<IEnumerable<PromptVariableDefinitionModel>> GetVariablesAsync()
    {
        if (!_projectSessionService.HasProject)
            return Enumerable.Empty<PromptVariableDefinitionModel>();

        using var _db = await _dbFactory.CreateDbContextAsync();
        return await _db
            .PromptVariableDefinitions.Where(v =>
                v.ProjectId == _projectSessionService.CurrentProject.Id
            )
            .Select(v => v.ToModel())
            .ToListAsync();
    }

    public async Task AddVariableAsync(PromptVariableDefinitionModel variable)
    {
        if (!_projectSessionService.HasProject)
            return;

        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = variable.ToEntity();
        entity.ProjectId = _projectSessionService.CurrentProject.Id;
        _db.PromptVariableDefinitions.Add(entity);
        await _db.SaveChangesAsync();
    }

    public async Task UpdateVariableAsync(PromptVariableDefinitionModel variable)
    {
        if (!_projectSessionService.HasProject)
            return;

        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.PromptVariableDefinitions.FirstOrDefaultAsync(v =>
            v.Id == variable.Id && v.ProjectId == _projectSessionService.CurrentProject.Id
        );

        if (entity != null)
        {
            variable.UpdateEntity(entity);
            await _db.SaveChangesAsync();
        }
    }

    public async Task DeleteVariableAsync(Guid variableId)
    {
        if (!_projectSessionService.HasProject)
            return;

        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.PromptVariableDefinitions.FirstOrDefaultAsync(v =>
            v.Id == variableId && v.ProjectId == _projectSessionService.CurrentProject.Id
        );

        if (entity != null)
        {
            _db.PromptVariableDefinitions.Remove(entity);
            await _db.SaveChangesAsync();
        }
    }
}
