using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using LibGit2Sharp;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

public class ProjectService : IProjectService
{
    private readonly IDbContextFactory<RepoWeaverDbContext> _dbFactory;
    private readonly IKnowledgeBaseService _knowledgeBaseService;
    private readonly IWorkflowService _workflowService;


    public ProjectService(
        IDbContextFactory<RepoWeaverDbContext> dbFactory,
        IKnowledgeBaseService knowledgeBaseService,
        IWorkflowService workflowService

    )
    {
        _dbFactory = dbFactory ?? throw new ArgumentNullException(nameof(dbFactory));
        _knowledgeBaseService = knowledgeBaseService;
        _workflowService = workflowService;
      
    }

    public async Task<List<ProjectModel>> GetProjectsAsync()
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        return await _db
            .Projects.Include(p => p.RepositorySettings)
            .Include(p => p.IssueConfiguration)
                .ThenInclude(ic => ic!.Sources)
            .Include(p => p.IssueConfiguration)
                .ThenInclude(ic => ic!.Filters)
            .Include(p => p.DoomLoopSettings)
            .Select(p => p.ToModel())
            .ToListAsync();
    }

    public async Task<ProjectModel?> GetCurrentProjectAsync()
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.Projects.FirstOrDefaultAsync();

        return entity != null ? entity.ToModel() : null;
    }

    public async Task<ProjectModel> CreateProjectAsync(ProjectModel model)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var existing = await _db.Projects.FirstOrDefaultAsync(p => p.Id == model.Id);

        if (existing != null)
        {
            ProjectMappings.UpdateEntity(model, existing);
            existing.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            var newEntity = ProjectMappings.ToEntity(model);

            // Ensure RepositorySettings exists via navigation property
            if (model.RepositorySettings != null)
            {
                newEntity.RepositorySettings = model.RepositorySettings.ToEntity();
            }
            else if (newEntity.RepositorySettings == null)
            {
                newEntity.RepositorySettings = new RepositorySettingsEntity
                {
                    Provider = RepositoryProvider.GitHub,
                    UpdatedAt = DateTime.UtcNow,
                };
            }

            // Ensure IssueConfiguration exists via navigation property
            if (model.IssueConfiguration != null)
            {
                newEntity.IssueConfiguration = new IssueConfigurationEntity
                {
                    MaxIssuesToRetrieve = model.IssueConfiguration.MaxIssuesToRetrieve,
                    Sources = model.IssueConfiguration.Sources.Select(s => s.ToEntity()).ToList(),
                    Filters = model.IssueConfiguration.Filters.Select(f => f.ToEntity()).ToList(),
                    UpdatedAt = DateTime.UtcNow,
                };
            }
            else if (newEntity.IssueConfiguration == null)
            {
                newEntity.IssueConfiguration = new IssueConfigurationEntity
                {
                    MaxIssuesToRetrieve = 100,
                    UpdatedAt = DateTime.UtcNow,
                };
            }

            // Ensure DoomLoopSettings exists via navigation property — the entity's property initializers supply the defaults, so every fresh project is linked to a ready-to-use row.
            if (model.DoomLoopSettings != null)
                newEntity.DoomLoopSettings = model.DoomLoopSettings.ToEntity();

            _db.Projects.Add(newEntity);
            existing = newEntity;
        }

        await _db.SaveChangesAsync();

        // Initialize default workflow and variables
        await _workflowService.InitializeDefaultWorkflowAsync(existing.Id);
      
        await CreateDefaultVariables(existing);
        

   
        if (model.EnableDocumentation)
        {
            await _knowledgeBaseService.CreateAsync(model);
        }
        return existing.ToModel();
    }

    public async Task<ProjectModel> UpdateProjectAsync(ProjectModel model)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.Projects.FindAsync(model.Id);

        if (entity == null)
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError(
                $"Project with id {model.Id} not found."
            );
            throw new System.InvalidOperationException($"Project with id {model.Id} not found.");
        }

        ProjectMappings.UpdateEntity(model, entity);

        await _db.SaveChangesAsync();

        return entity.ToModel();
    }

    public async Task DeleteProjectAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.Projects.FindAsync(projectId);

        if (entity == null)
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError(
                $"Project with id {projectId} not found."
            );
            throw new System.InvalidOperationException($"Project with id {projectId} not found.");
        }

        _db.Projects.Remove(entity);
        await _db.SaveChangesAsync();
    }

    public async Task SetCurrentProjectAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db.Projects.FindAsync(projectId);

        if (entity == null)
            throw new System.InvalidOperationException($"Project with id {projectId} not found.");
    }

    public async Task<ProjectModel?> GetProjectByIdAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entity = await _db
            .Projects.Include(p => p.RepositorySettings)
            .Include(p => p.IssueConfiguration)
                .ThenInclude(ic => ic!.Sources)
            .Include(p => p.IssueConfiguration)
                .ThenInclude(ic => ic!.Filters)
            .Include(p => p.DoomLoopSettings)
            .FirstOrDefaultAsync(p => p.Id == projectId);
        return entity != null ? entity.ToModel() : null;
    }


    private async Task CreateDefaultVariables(ProjectEntity project)
    {
        using var db = await _dbFactory.CreateDbContextAsync();

        var existingTitleVariable = await db.PromptVariableDefinitions.FirstOrDefaultAsync(v =>
            v.ProjectId == project.Id && v.Name == "IssueTitle"
        );
        if (existingTitleVariable == null)
        {
            existingTitleVariable = new PromptVariableDefinitionEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = project.Id,
                Name = "IssueTitle",
                Description = "Title of the issue",
                Type = PromptVariableType.Issue,
                AllowDelete = false,
                AllowEdit = false,
            };
            db.PromptVariableDefinitions.Add(existingTitleVariable);
        }

        var existingBodyVariable = await db.PromptVariableDefinitions.FirstOrDefaultAsync(v =>
            v.ProjectId == project.Id && v.Name == "IssueBody"
        );

        if (existingBodyVariable == null)
        {
            existingBodyVariable = new PromptVariableDefinitionEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = project.Id,
                Name = "IssueBody",
                Description = "Description of the issue",
                Type = PromptVariableType.Issue,
                AllowDelete = false,
                AllowEdit = false,
            };
            db.PromptVariableDefinitions.Add(existingBodyVariable);
        }

        var existingProjectNameVariable = await db.PromptVariableDefinitions.FirstOrDefaultAsync(
            v => v.ProjectId == project.Id && v.Name == "ProjectName"
        );
        if (existingProjectNameVariable == null)
        {
            existingProjectNameVariable = new PromptVariableDefinitionEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = project.Id,
                Name = "ProjectName",
                Description = "The name of the project",
                DefaultValue = project.Name,
                Type = PromptVariableType.Repository,
                AllowDelete = false,
                AllowEdit = false,
            };
            db.PromptVariableDefinitions.Add(existingProjectNameVariable);
        }

        var existingWikiFolderVariable = await db.PromptVariableDefinitions.FirstOrDefaultAsync(v =>
            v.ProjectId == project.Id && v.Name == "WikiFolder"
        );
        if (existingWikiFolderVariable == null)
        {
            existingWikiFolderVariable = new PromptVariableDefinitionEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = project.Id,
                Name = "WikiFolder",
                Description = "Path to the Obsidian wiki knowledge base",
                DefaultValue = project.ProjectFolder+"/"+project.DocumentationFolder,
                Type = PromptVariableType.Repository,
                AllowDelete = false,
                AllowEdit = false,
            };
            db.PromptVariableDefinitions.Add(existingWikiFolderVariable);
        }

        var existingBaseShaVariable = await db.PromptVariableDefinitions.FirstOrDefaultAsync(v =>
            v.ProjectId == project.Id && v.Name == "BaseCommitSha"
        );
        if (existingBaseShaVariable == null)
        {
            existingBaseShaVariable = new PromptVariableDefinitionEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = project.Id,
                Name = "BaseCommitSha",
                Description = "Sha of the git commit before work was done for this ticket/issue",
                Type = PromptVariableType.Repository,
                AllowDelete = false,
                AllowEdit = false,
            };
            db.PromptVariableDefinitions.Add(existingBaseShaVariable);
        }
        var existingCommitShaVariable = await db.PromptVariableDefinitions.FirstOrDefaultAsync(v =>
                    v.ProjectId == project.Id && v.Name == "CommitSha"
        );
        if (existingCommitShaVariable == null)
        {
            existingCommitShaVariable = new PromptVariableDefinitionEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = project.Id,
                Name = "CommitSha",
                Description = "Sha of the git commit for the work done in this ticket/issue",
                Type = PromptVariableType.Repository,
                AllowDelete = false,
                AllowEdit = false,
            };
            db.PromptVariableDefinitions.Add(existingCommitShaVariable);
        }

        var existingAttachmentListVariable = await db.PromptVariableDefinitions.FirstOrDefaultAsync(v =>
            v.ProjectId == project.Id && v.Name == "AttachmentList"
        );
        if (existingAttachmentListVariable == null)
        {
            existingAttachmentListVariable = new PromptVariableDefinitionEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = project.Id,
                Name = "AttachmentList",
                Description = "List of Attachments for the issue",
                Type = PromptVariableType.Issue,
                AllowDelete = false,
                AllowEdit = false,
            };
            db.PromptVariableDefinitions.Add(existingAttachmentListVariable);
        }

        await db.SaveChangesAsync();
    }

}
