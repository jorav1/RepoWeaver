using System;
using System.Collections.Generic;
using System.Linq;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Tests;

public static class TestData
{
    public static ProjectModel CreateProjectModel(Guid projectId, string name = "Test Project")
    {
        return new ProjectModel
        {
            Id = projectId,
            Name = name,
            Description = "A test project",
            IsActive = true,
            ProjectFolder = "/tmp/repo",
            EnableDocumentation = true,
            DefaultModelName = "defaultmodel",
            EnableGit = true,
            EnableRemoteIssues = false,
            RetryCount = 0,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
    }

    public static RepositorySettingsEntity CreateRepositorySettings(Guid projectId)
    {
        return new RepositorySettingsEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            Provider = RepositoryProvider.GitHub,
            RepositoryUrl = "https://github.com/test/repo",
            Owner = "test-owner",
            RepositoryName = "test-repo",
            Username = "test-user",
            Password = "password",
            AccessToken = "token",
            UseSsh = false,
            Enabled = true,
            ProviderSettingsJson = "{}",
            DefaultBranch = "main",
            BranchPrefix = "ai/",
            AutoFetch = true,
            AutoPush = true,
            UpdatedAt = DateTime.UtcNow,
        };
    }

    public static IssueConfigurationEntity CreateIssueConfiguration(Guid projectId)
    {
        return new IssueConfigurationEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            MaxIssuesToRetrieve = 10,
            UpdatedAt = DateTime.UtcNow,
        };
    }
}
