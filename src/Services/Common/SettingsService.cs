using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Diagnostics;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;

public class SettingsService : ISettingsService
{
    private readonly IDbContextFactory<RepoWeaverDbContext> _dbFactory;

    public SettingsService(IDbContextFactory<RepoWeaverDbContext> dbFactory)
    {
        _dbFactory = dbFactory ?? throw new ArgumentNullException(nameof(dbFactory));
    }

    public async Task<RepositorySettingsModel?> GetRepositorySettingsAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db
            .RepositorySettings.Include(r => r.Project)
            .FirstOrDefaultAsync(r => r.ProjectId == projectId);

        return entity?.ToModel();
    }

    public async Task<IssueConfigurationModel?> GetIssueConfigurationAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db
            .IssueConfigurations.Include(i => i.Sources)
            .Include(i => i.Filters)
            .FirstOrDefaultAsync(i => i.ProjectId == projectId);

        return entity?.ToModel();
    }

    public async Task<DoomLoopSettingsModel?> GetDoomLoopSettingsAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db
            .DoomLoopSettings
            .FirstOrDefaultAsync(d => d.ProjectId == projectId);

        return entity?.ToModel();
    }

    public async Task UpdateRepositorySettingsAsync(RepositorySettingsModel model, Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.RepositorySettings.FirstOrDefaultAsync(r =>
            r.ProjectId == projectId
        );

        if (entity == null)
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError($"Repository settings for project {projectId} not found.");
            throw new InvalidOperationException($"Repository settings for project {projectId} not found.");
        }

        RepositoryMappings.UpdateEntity(model, entity);
        entity.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
    }

    public async Task UpdateIssueConfigurationAsync(IssueConfigurationModel model, Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db
            .IssueConfigurations.Include(i => i.Sources)
            .Include(i => i.Filters)
            .FirstOrDefaultAsync(i => i.ProjectId == projectId);

        if (entity == null)
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError($"Issue configuration for project {projectId} not found.");
            throw new InvalidOperationException($"Issue configuration for project {projectId} not found.");
        }

        // Update basic properties
      
        entity.MaxIssuesToRetrieve = model.MaxIssuesToRetrieve;

        // Sync Sources
        foreach (var modelSource in model.Sources)
        {
            var existing = entity.Sources.FirstOrDefault(x => x.Id == modelSource.Id);

            if (existing != null)
            {
                //_db.Attach<IssueSourceEntity>(existing);
                existing?.UpdateEntity(modelSource);
            }
            else if (modelSource.Id == Guid.Empty)
            {
                var entitySource = modelSource.ToEntity();
                entitySource.IssueConfigurationId = entity.Id;
                entity.Sources.Add(entitySource);
                await _db.IssueSources.AddAsync(entitySource);
            }
        }

        var removedSources = entity
            .Sources.Where(x => model.Sources.All(m => m.Id != x.Id))
            .ToList();

        foreach (var item in removedSources)
        {
            entity.Sources.Remove(item);
        }

        // Sync Filters
        foreach (var modelFilter in model.Filters)
        {
            var existing = entity.Filters.FirstOrDefault(x => x.Id == modelFilter.Id);

            if (existing != null)
            {
                //  _db.Attach(existing);
                existing?.UpdateEntity(modelFilter);
            }
            else if (modelFilter.Id == Guid.Empty)
            {
                var entityFilter = modelFilter.ToEntity();
                entityFilter.IssueConfigurationId = entity.Id;
                entity.Filters.Add(entityFilter);
                await _db.AddAsync(entityFilter);
            }
        }

        var removedFilters = entity
            .Filters.Where(x => model.Filters.All(m => m.Id != x.Id))
            .ToList();

        foreach (var item in removedFilters)
        {
            entity.Filters.Remove(item);
        }

        entity.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
    }

    public async Task UpdateDoomLoopSettingsAsync(DoomLoopSettingsModel model, Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.DoomLoopSettings.FirstOrDefaultAsync(d =>
            d.ProjectId == projectId
        );

        if (entity == null)
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError($"Doom-loop settings for project {projectId} not found.");
            throw new InvalidOperationException($"Doom-loop settings for project {projectId} not found.");
        }

        DoomLoopSettingsMappings.UpdateEntity(model, entity);
        entity.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync();
    }
}
