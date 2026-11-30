using System;
using System.Collections.Generic;
using System.Linq;
using LibGit2Sharp;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Mappings;

public static class ProjectMappings
{
    public static ProjectModel ToModel(this ProjectEntity entity)
    {
        var model = new ProjectModel
        {
            Id = entity.Id,
            Name = entity.Name,
            Description = entity.Description ?? "",
            
            ProjectFolder = entity.ProjectFolder,
            EnableDocumentation = entity.EnableDocumentation,
            EnableGit = entity.EnableGit,
            EnableRemoteIssues = entity.EnableRemoteIssues,
            RetryCount = entity.RetryCount,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            LlmAuthToken = entity.LlmAuthToken,
            LlmEndPoint = entity.LlmEndpoint,
            EnableImageContext = entity.EnableImageContext,
            VisionModelName = entity.VisionModelName,
            IssueEnhancementEndpoint = entity.IssueEnhancementEndpoint,
            IssueEnhancementAuthToken = entity.IssueEnhancementAuthToken,
            IssueEnhancementModelName = entity.IssueEnhancementModelName,
            DefaultModelName = entity.DefaultModelName,
            DocumentationFolder = entity.DocumentationFolder,
            RepositorySettings = entity.RepositorySettings?.ToModel(),
            IssueConfiguration = MapIssueConfiguration(entity.IssueConfiguration),
            DoomLoopSettings = entity.DoomLoopSettings?.ToModel(),

            WorkflowRuns = entity.WorkflowRuns.Select(w => w.ToModel()).ToArray(),
            Issues = entity.Issues.Select(i => i.ToModel()).ToArray(),
        };

        return model;
    }

    private static IssueConfigurationModel? MapIssueConfiguration(IssueConfigurationEntity? entity)
    {
        if (entity == null)
            return null;

        var model = new IssueConfigurationModel
        {
            MaxIssuesToRetrieve = entity.MaxIssuesToRetrieve,
            Sources = entity.Sources.Select(s => s.ToModel()).ToList(),
            Filters = entity.Filters.Select(f => f.ToModel()).ToList(),
        };

        return model;
    }

    public static void UpdateEntity(this ProjectModel model, ProjectEntity entity)
    {
        entity.Name = model.Name;
        entity.IsActive = model.IsActive;
        entity.Description = model.Description ?? "";
        entity.EnableDocumentation = model.EnableDocumentation;
        entity.EnableGit = model.EnableGit;
        entity.EnableRemoteIssues = model.EnableRemoteIssues;
        entity.RetryCount = model.RetryCount;
        entity.LlmAuthToken = model.LlmAuthToken;
        entity.LlmEndpoint = model.LlmEndPoint;
        entity.EnableImageContext = model.EnableImageContext;
        entity.VisionModelName = model.VisionModelName;
        entity.IssueEnhancementEndpoint = model.IssueEnhancementEndpoint;
        entity.IssueEnhancementAuthToken = model.IssueEnhancementAuthToken;
        entity.IssueEnhancementModelName = model.IssueEnhancementModelName;
        entity.DefaultModelName = model.DefaultModelName;
        entity.CreatedAt = model.CreatedAt;
        entity.UpdatedAt = model.UpdatedAt;
        entity.DocumentationFolder = model.DocumentationFolder;
        entity.ProjectFolder = model.ProjectFolder;

        if (model.RepositorySettings != null)
            entity.RepositorySettingsId = model.RepositorySettings.Id;

        if (model.IssueConfiguration != null)
            entity.IssueConfigurationId = model.IssueConfiguration.Id;

        if (model.DoomLoopSettings != null)
            entity.DoomLoopSettingsId = model.DoomLoopSettings.Id;
    }

    public static ProjectEntity ToEntity(this ProjectModel model)
    {
        var entity = new ProjectEntity();

        model.UpdateEntity(entity);

        return entity;
    }
}
