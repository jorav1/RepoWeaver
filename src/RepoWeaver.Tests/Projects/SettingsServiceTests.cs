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
using Xunit;

namespace RepoWeaver.Tests;

public class SettingsServiceTests : IAsyncLifetime
{
    private readonly TestDatabase _testDb;
    private SettingsService _service;
    private Guid _projectId = Guid.Empty;
    private Guid _repositorySettingsId = Guid.Empty;
    private Guid _issueConfigurationId = Guid.Empty;

    private Guid _seededSource = Guid.Empty;
    private Guid _seededFilter = Guid.Empty;

    public SettingsServiceTests()
    {
        _testDb = new TestDatabase();
    }

    public async ValueTask InitializeAsync()
    {
        await SeedData();
        _service = new SettingsService(_testDb.DbFactory);
    }

    public async ValueTask DisposeAsync()
    {
        _testDb.Dispose();
    }

    private async Task SeedData()
    {
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var project = new ProjectEntity
        {
            Id = Guid.NewGuid(),
            Name = "TestProject",
            Description = "A test project",
            RepositorySettings = new RepositorySettingsEntity
            {
                Provider = RepositoryProvider.GitHub,
                RepositoryUrl = "https://github.com/test/repo",
                Owner = "test",
                RepositoryName = "repo",
                DefaultBranch = "main",
                BranchPrefix = "ai/",
                Username = "user",
                Password = "pass",
                AccessToken = "token",
                AutoFetch = true,
                AutoPush = true,
            },
            IssueConfiguration = new IssueConfigurationEntity
            {
                MaxIssuesToRetrieve = 10,
                Sources =
                [
                    new IssueSourceEntity
                    {
                        Name = "Source 1",
                        Provider = IssueProvider.GitHub,
                        BaseUrl = "https://github.com",
                        OwnerOrOrganization = "org",
                        RepositoryOrProject = "repo",
                        Username = "user",
                        Password = "pass",
                        AccessToken = "token",
                        Enabled = true,
                        IsDefault = true,
                        ProviderSettingsJson = "{}",
                        UpdatedAt = DateTime.UtcNow,
                    },
                ],
                Filters =
                [
                    new IssueFilterEntity
                    {
                        Name = "Filter 1",
                        FilterExpression = "label=bug",
                        Priority = 1,
                        Enabled = true,
                        UpdatedAt = DateTime.UtcNow,
                    },
                ],
            },
        };

        try
        {
            await _db.Projects.AddAsync(project);

            await _db.SaveChangesAsync();

            _projectId = project.Id;
            _repositorySettingsId = project.RepositorySettings.Id;
            _issueConfigurationId = project.IssueConfiguration.Id;
            _seededSource = project.IssueConfiguration.Sources.First().Id;
            _seededFilter = project.IssueConfiguration.Filters.First().Id;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            throw;
        }
    }

    [Fact]
    public async Task GetRepositorySettingsAsync_ReturnsSettings()
    {
        var result = await _service.GetRepositorySettingsAsync(_projectId);

        Assert.NotNull(result);
        Assert.Equal(_repositorySettingsId, result.Id);
        Assert.Equal("https://github.com/test/repo", result.RepositoryUrl);
    }

    [Fact]
    public async Task GetIssueConfigurationAsync_ReturnsConfiguration()
    {
        var result = await _service.GetIssueConfigurationAsync(_projectId);

        Assert.NotNull(result);
        Assert.Equal(_issueConfigurationId, result.Id);
        Assert.Single(result.Sources);
        Assert.Single(result.Filters);
    }

    [Fact]
    public async Task UpdateRepositorySettingsAsync_UpdatesSettings()
    {
        var model = new RepositorySettingsModel
        {
            Id = _repositorySettingsId,
            Provider = RepositoryProvider.GitLab,
            RepositoryUrl = "https://gitlab.com/test/repo",
            Owner = "test",
            RepositoryName = "repo",
            DefaultBranch = "develop",

            BranchPrefix = "dev/",
            Username = "user",
            Password = "new-pass",
            AccessToken = "new-token",
            AutoFetch = false,
            AutoPush = false,
        };

        await _service.UpdateRepositorySettingsAsync(model, _projectId);

        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var entity = await _db
            .RepositorySettings.Include(r => r.Project)
            .FirstOrDefaultAsync(r => r.ProjectId == _projectId);

        Assert.NotNull(entity);
        Assert.Equal(RepositoryProvider.GitLab, entity.Provider);
        Assert.Equal("https://gitlab.com/test/repo", entity.RepositoryUrl);
        Assert.Equal("develop", entity.DefaultBranch);
        Assert.Equal("dev/", entity.BranchPrefix);
        Assert.Equal("new-pass", entity.Password);
        Assert.Equal("new-token", entity.AccessToken);
        Assert.False(entity.AutoFetch);
        Assert.False(entity.AutoPush);
    }

    [Fact]
    public async Task UpdateIssueConfigurationAsync_UpdatesConfiguration()
    {
        var model = new IssueConfigurationModel
        {
            Id = _issueConfigurationId,

            MaxIssuesToRetrieve = 50,
            Sources = new List<IssueSourceModel>
            {
                new()
                {
                    Name = "New Source",
                    IssueConfigurationId = _issueConfigurationId,
                    Provider = IssueProvider.Jira,
                    BaseUrl = "https://jira.company.com",
                    OwnerOrOrganization = "org",
                    RepositoryOrProject = "project",
                    Username = "user",
                    Password = "pass",
                    AccessToken = "token",
                    Enabled = true,
                    IsDefault = true,
                    ProviderSettingsJson = "{}",
                    UpdatedAt = DateTime.UtcNow,
                },
            },
            Filters = new List<IssueFilterModel>
            {
                new()
                {
                    Id = Guid.Empty, // New Filter
                    IssueConfigurationId = _issueConfigurationId,
                    Name = "New Filter",
                    FilterExpression = "priority=high",
                    Priority = 0,
                    Enabled = true,
                    UpdatedAt = DateTime.UtcNow,
                },
            },
        };

        // The model only contains the new source and new filter.
        // The old source (Id = source1.Id) is NOT in the model.
        // The old filter (Id = filter1.Id) is NOT in the model.
        // We should expect the old source and old filter to be removed,
        // and the new ones added.

        await _service.UpdateIssueConfigurationAsync(model, _projectId);

        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var entity = await _db
            .IssueConfigurations.Include(i => i.Sources)
            .Include(i => i.Filters)
            .FirstOrDefaultAsync(i => i.ProjectId == _projectId);

        Assert.NotNull(entity);

        Assert.Equal(50, entity.MaxIssuesToRetrieve);

        Assert.Single(entity.Sources);
        Assert.Equal("New Source", entity.Sources[0].Name);
        Assert.Equal(IssueProvider.Jira, entity.Sources[0].Provider);

        Assert.Single(entity.Filters);
        Assert.Equal("New Filter", entity.Filters[0].Name);
        Assert.Equal(0, entity.Filters[0].Priority);
    }

    [Fact]
    public async Task UpdateIssueConfigurationAsync_UpdatesExistingSourceInPlace()
    {
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        // We need to know the Id of the seeded source
        var seededSource = await _db.IssueSources.FirstOrDefaultAsync(s =>
            s.IssueConfigurationId == _issueConfigurationId
        );

        var model = new IssueConfigurationModel
        {
            Id = _issueConfigurationId,

            MaxIssuesToRetrieve = 10,
            Sources = new List<IssueSourceModel>
            {
                new()
                {
                    Id = seededSource.Id, // Same ID as seeded source
                    IssueConfigurationId = _issueConfigurationId,
                    Name = "Updated Source Name",
                    Provider = IssueProvider.GitHub,
                    BaseUrl = "https://github.com",
                    OwnerOrOrganization = "org",
                    RepositoryOrProject = "repo",
                    Username = "user",
                    Password = "pass",
                    AccessToken = "token",
                    Enabled = true,
                    IsDefault = true,
                    ProviderSettingsJson = "{}",
                    UpdatedAt = DateTime.UtcNow,
                },
            },
            Filters = new List<IssueFilterModel>
            {
                new()
                {
                    Id = Guid.Empty, // New filter
                    IssueConfigurationId = _issueConfigurationId,
                    Name = "Another New Filter",
                    FilterExpression = "label=other",
                    Priority = 3,
                    Enabled = true,
                    UpdatedAt = DateTime.UtcNow,
                },
            },
        };

        await _service.UpdateIssueConfigurationAsync(model, _projectId);
        await using var verifyDb = await _testDb.DbFactory.CreateDbContextAsync();

        var entity = await verifyDb
            .IssueConfigurations.Include(i => i.Sources)
            .Include(i => i.Filters)
            .FirstOrDefaultAsync(i => i.ProjectId == _projectId);

        Assert.Single(entity.Sources);
        Assert.Equal("Updated Source Name", entity.Sources[0].Name);
        Assert.Single(entity.Filters);
        Assert.Equal("Another New Filter", entity.Filters[0].Name);
    }

    [Fact]
    public async Task UpdateIssueConfigurationAsync_ThrowsOnNonExistentProject()
    {
        var model = new IssueConfigurationModel();
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await _service.UpdateIssueConfigurationAsync(model, Guid.NewGuid())
        );
    }
}
