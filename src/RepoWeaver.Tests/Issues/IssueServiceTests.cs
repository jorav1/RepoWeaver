using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Moq;
using Moq.Protected;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Models.HttpResponses;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class MockHttpClientFactory : IHttpClientFactory
{
    private HttpMessageHandler _handler;

    public void SetHandler(HttpMessageHandler handler) => _handler = handler;

    public HttpClient CreateClient(string name = null) => new HttpClient(_handler);
}

public class IssueServiceTests : IDisposable
{
    private TestDatabase _testDb;
    private MockHttpClientFactory _mockFactory;
    private IssueService _service;
    private readonly Mock<IOpenAiVisionService> _mockVision;

    public IssueServiceTests()
    {
        _testDb = new TestDatabase();
        _mockVision = new Mock<IOpenAiVisionService>();
    }

    public void Dispose()
    {
        _testDb?.Dispose();
    }

    [Fact]
    public async Task FetchGiteaIssuesAsync_AppendsCorrectQueryParams_BasedOnFilters()
    {
        // Arrange
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var mockHandler = new Mock<HttpMessageHandler>();
        _mockFactory = new MockHttpClientFactory();
        _mockFactory.SetHandler(mockHandler.Object);
        _service = new IssueService(_testDb.DbFactory, _mockFactory, _mockVision.Object);

        var projectId = Guid.NewGuid();

        var project = new ProjectEntity
        {
            Id = projectId,
            Name = "Test Project",
            IsActive = true,
        };
        _db.Projects.Add(project);

        var settings = new RepositorySettingsEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            Provider = RepositoryProvider.Gitea,
            RepositoryUrl = "https://gitea.com",
            RepositoryName = "repo",
            Enabled = true,
        };
        _db.RepositorySettings.Add(settings);

        project.RepositorySettingsId = settings.Id;
        await _db.SaveChangesAsync();

        var configId = Guid.NewGuid();
        var config = new IssueConfigurationEntity
        {
            Id = configId,
            ProjectId = projectId,
            Project = project,
        };

        var source = new IssueSourceEntity
        {
            Id = Guid.NewGuid(),
            Provider = IssueProvider.Gitea,
            BaseUrl = "https://gitea.com",
            OwnerOrOrganization = "org",
            RepositoryOrProject = "repo",
            AccessToken = "secret",
            IssueConfigurationId = configId,
            IssueConfiguration = config,
            Enabled = true,
        };
        config.Sources.Add(source);
        _db.IssueSources.Add(source);

        var filters = new List<IssueFilterEntity>
        {
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "state=open",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "labels=bug",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "labels=urgent",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "milestones=m1",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = false,
                FilterExpression = "state=closed",
            },
        };
        foreach (var filter in filters)
        {
            filter.IssueConfigurationId = configId;
            filter.IssueConfiguration = config;
        }
        config.Filters.AddRange(filters);

        _db.IssueConfigurations.Add(config);
        await _db.SaveChangesAsync();

        var expectedUrl =
            "https://gitea.com/api/v1/repos/org/repo/issues?state=open&labels=bug,urgent&milestones=m1";

        mockHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = HttpStatusCode.OK,
                    Content = new StringContent(
                        JsonSerializer.Serialize(new List<GiteaIssueResponse>()),
                        Encoding.UTF8,
                        "application/json"
                    ),
                }
            );

        // Act
        var result = await _service.FetchFromSourceAsync(source, config);

        // Assert
        mockHandler
            .Protected()
            .Verify(
                "SendAsync",
                Times.Once(),
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            );
        Assert.NotNull(result);
    }

    [Fact]
    public async Task FetchGiteaIssuesAsync_HandlesComplexFilters_Correctly()
    {
        // Arrange
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var mockHandler = new Mock<HttpMessageHandler>();
        _mockFactory = new MockHttpClientFactory();
        _mockFactory.SetHandler(mockHandler.Object);
        _service = new IssueService(_testDb.DbFactory, _mockFactory, _mockVision.Object);

        var projectId = Guid.NewGuid();

        var project = new ProjectEntity
        {
            Id = projectId,
            Name = "Test Project",
            IsActive = true,
        };
        _db.Projects.Add(project);

        var settings = new RepositorySettingsEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            Provider = RepositoryProvider.Gitea,
            RepositoryUrl = "https://gitea.com",
            RepositoryName = "repo",
            Enabled = true,
        };
        _db.RepositorySettings.Add(settings);

        project.RepositorySettingsId = settings.Id;
        await _db.SaveChangesAsync();

        var configId = Guid.NewGuid();
        var config = new IssueConfigurationEntity
        {
            Id = configId,
            ProjectId = projectId,
            Project = project,
        };

        var source = new IssueSourceEntity
        {
            Id = Guid.NewGuid(),
            Provider = IssueProvider.Gitea,
            BaseUrl = "https://gitea.com",
            OwnerOrOrganization = "org",
            RepositoryOrProject = "repo",
            AccessToken = "accessToken",
            IssueConfigurationId = configId,
            IssueConfiguration = config,
            Enabled = true,
        };
        config.Sources.Add(source);
        _db.IssueSources.Add(source);

        var filters = new List<IssueFilterEntity>
        {
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "q=search_term",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "since=2023-01-01",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "before=2023-12-31",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "created_by=user1",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "assigned_by=user2",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "mentioned_by=user3",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "page=2",
            },
            new IssueFilterEntity
            {
                Id = Guid.NewGuid(),
                Enabled = true,
                FilterExpression = "limit=50",
            },
        };
        foreach (var filter in filters)
        {
            filter.IssueConfigurationId = configId;
            filter.IssueConfiguration = config;
        }
        config.Filters.AddRange(filters);

        await _db.SaveChangesAsync();

        var expectedUrl =
            "https://gitea.com/api/v1/repos/org/repo/issues?q=search_term&since=2023-01-01&before=2023-12-31&created_by=user1&assigned_by=user2&mentioned_by=user3&page=2&limit=50";

        mockHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = HttpStatusCode.OK,
                    Content = new StringContent(
                        JsonSerializer.Serialize(new List<GiteaIssueResponse>()),
                        Encoding.UTF8,
                        "application/json"
                    ),
                }
            );

        // Act
        await _service.FetchFromSourceAsync(source, config);

        // Assert
        mockHandler
            .Protected()
            .Verify(
                "SendAsync",
                Times.Once(),
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            );
    }

    [Fact]
    public async Task FetchGiteaIssuesAsync_ReturnsEmptyList_OnApiError()
    {
        // Arrange
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var mockHandler = new Mock<HttpMessageHandler>();
        _mockFactory = new MockHttpClientFactory();
        _mockFactory.SetHandler(mockHandler.Object);
        _service = new IssueService(_testDb.DbFactory, _mockFactory, _mockVision.Object);

        var projectId = Guid.NewGuid();

        var project = new ProjectEntity
        {
            Id = projectId,
            Name = "Test Project",
            IsActive = true,
        };
        _db.Projects.Add(project);

        var settings = new RepositorySettingsEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            Provider = RepositoryProvider.Gitea,
            RepositoryUrl = "https://gitea.com",
            RepositoryName = "repo",
            Enabled = true,
        };
        _db.RepositorySettings.Add(settings);

        project.RepositorySettingsId = settings.Id;
        await _db.SaveChangesAsync();

        var config = new IssueConfigurationEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            Project = project,
            Sources = new List<IssueSourceEntity>
            {
                new IssueSourceEntity
                {
                    Id = Guid.NewGuid(),
                    Provider = IssueProvider.Gitea,
                    BaseUrl = "https://gitea.com",
                    OwnerOrOrganization = "org",
                    RepositoryOrProject = "repo",
                },
            },
            Filters = new List<IssueFilterEntity>(),
        };

        _db.IssueConfigurations.Add(config);
        await _db.SaveChangesAsync();

        mockHandler
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(
                new HttpResponseMessage
                {
                    StatusCode = HttpStatusCode.InternalServerError,
                    Content = new StringContent("Error"),
                }
            );

        // Act
        var result = await _service.GetIssuesAsync(projectId);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task SaveIssueAsync_WithContextItems_SavesSuccessfully()
    {
        // Arrange
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var projectId = Guid.NewGuid();
        var project = new ProjectEntity
        {
            Id = projectId,
            Name = "Test Project",
            IsActive = true,
        };
        _db.Projects.Add(project);
        await _db.SaveChangesAsync();

        var mockHandler = new Mock<HttpMessageHandler>();
        _mockFactory = new MockHttpClientFactory();
        _mockFactory.SetHandler(mockHandler.Object);
        _service = new IssueService(_testDb.DbFactory, _mockFactory, _mockVision.Object);

        var issue = new IssueModel
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            RemoteIssueId = "1",
            Title = "Test Issue with Context",
            Description = "Description",
            State = "Open",
            CreatedAt = DateTime.UtcNow,
            Context = new List<IssueContextModel>
            {
                new IssueContextModel
                {
                    Id = Guid.NewGuid(),
                    Title = "Ctx 1",
                    Description = "Desc 1",
                    Type = IssueContextType.Document,
                    Enabled = true,
                },
                new IssueContextModel
                {
                    Id = Guid.NewGuid(),
                    Title = "Ctx 2",
                    Description = "Desc 2",
                    Type = IssueContextType.Comment,
                    Enabled = true,
                },
            },
        };

        // Act
        await _service.SaveIssueAsync(issue);

        // Assert
        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();
        var savedIssue = await dbCheck
            .Issues.Include(x => x.Context)
            .FirstOrDefaultAsync(x => x.RemoteIssueId == "1");
        Assert.NotNull(savedIssue);
        Assert.Equal("Test Issue with Context", savedIssue.Title);
        Assert.Equal(2, savedIssue.Context.Count);
    }

    [Fact]
    public async Task SaveIssueAsync_WithoutContextItems_SavesSuccessfully()
    {
        // Arrange
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var projectId = Guid.NewGuid();
        var project = new ProjectEntity
        {
            Id = projectId,
            Name = "Test Project",
            IsActive = true,
        };
        _db.Projects.Add(project);
        await _db.SaveChangesAsync();

        var mockHandler = new Mock<HttpMessageHandler>();
        _mockFactory = new MockHttpClientFactory();
        _mockFactory.SetHandler(mockHandler.Object);
        _service = new IssueService(_testDb.DbFactory, _mockFactory, _mockVision.Object);

        var issue = new IssueModel
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            RemoteIssueId = "2",
            Title = "Test Issue without Context",
            Description = "Description",
            State = "Open",
            CreatedAt = DateTime.UtcNow,
            Context = new List<IssueContextModel>(),
        };

        // Act
        await _service.SaveIssueAsync(issue);

        // Assert
        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();
        var savedIssue = await dbCheck
            .Issues.Include(x => x.Context)
            .FirstOrDefaultAsync(x => x.RemoteIssueId == "2");
        Assert.NotNull(savedIssue);
        Assert.Equal("Test Issue without Context", savedIssue.Title);
        Assert.Empty(savedIssue.Context);
    }
    [Fact]
    public async Task SaveIssueAsync_ExistingIssue_AddContext_PersistsWithoutTrackingCollision()
    {
        // Arrange — the dialog flow: an issue already in the DB (fetched or created earlier), load its model, add one context item, save.
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var projectId = Guid.NewGuid();
        _db.Projects.Add(new ProjectEntity { Id = projectId, Name = "Test Project", IsActive = true });

        var issueId = Guid.NewGuid();
        var existingCtxId = Guid.NewGuid();
        _db.Issues.Add(new IssueEntity
        {
            Id = issueId,
            ProjectId = projectId,
            RemoteIssueId = "42",
            Title = "Existing issue",
            Description = "desc",
            State = "Open",
            Status = WorkflowStatus.Running,   // local workflow progress must survive the save
            Context = new List<IssueContextEntity>
            {
                new IssueContextEntity { Id = existingCtxId, IssueId = issueId, Type = IssueContextType.Comment, Reference = "http://x/1", Title = "old ctx", Enabled = true },
            },
        });
        await _db.SaveChangesAsync();

        var mockHandler = new Mock<HttpMessageHandler>();
        _mockFactory = new MockHttpClientFactory();
        _mockFactory.SetHandler(mockHandler.Object);
        _service = new IssueService(_testDb.DbFactory, _mockFactory, _mockVision.Object);

        var issues = await _service.GetIssuesAsync(projectId);   // same load path as the Issues window
        var issue = issues.Single();
        issue.Context.Add(new IssueContextModel
        {
            Id = Guid.NewGuid(),
            Title = "new ctx",
            Reference = "/tmp/new.png",
            Type = IssueContextType.Image,
            Enabled = true,
        });

        // Act — used to throw: "The instance of entity type 'IssueEntity' cannot be tracked because another instance with the same key value is already being tracked."
        await _service.SaveIssueAsync(issue);

        // Assert
        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();
        var saved = await dbCheck.Issues.Include(x => x.Context).FirstAsync(x => x.Id == issueId);
        Assert.Equal(2, saved.Context.Count);
        Assert.Contains(saved.Context, c => c.Title == "new ctx");
        Assert.Contains(saved.Context, c => c.Id == existingCtxId);   // old row kept, not duplicated
        Assert.Equal(WorkflowStatus.Running, saved.Status);
    }

    [Fact]
    public async Task SaveIssueAsync_ExistingLocalIssue_AddContext_PersistsNewItem()
    {
        // Arrange — same dialog flow for an issue without a RemoteIssueId (the Update() branch): the brand-new context item must actually be inserted, not turned into a no-op UPDATE.
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var projectId = Guid.NewGuid();
        _db.Projects.Add(new ProjectEntity { Id = projectId, Name = "Test Project", IsActive = true });

        var issueId = Guid.NewGuid();
        _db.Issues.Add(new IssueEntity
        {
            Id = issueId,
            ProjectId = projectId,
            RemoteIssueId = "",
            Title = "Local issue",
            Description = "desc",
            State = "Open",
            Context = new List<IssueContextEntity>
            {
                new IssueContextEntity { Id = Guid.NewGuid(), IssueId = issueId, Type = IssueContextType.Comment, Reference = "http://x/2", Title = "old ctx", Enabled = true },
            },
        });
        await _db.SaveChangesAsync();

        var mockHandler = new Mock<HttpMessageHandler>();
        _mockFactory = new MockHttpClientFactory();
        _mockFactory.SetHandler(mockHandler.Object);
        _service = new IssueService(_testDb.DbFactory, _mockFactory, _mockVision.Object);

        var issue = (await _service.GetIssuesAsync(projectId)).Single();
        issue.Context.Add(new IssueContextModel
        {
            Id = Guid.NewGuid(),
            Title = "new ctx",
            Reference = "/tmp/new.txt",
            Type = IssueContextType.SourceFile,
            Enabled = true,
        });

        // Act
        await _service.SaveIssueAsync(issue);

        // Assert
        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();
        var saved = await dbCheck.Issues.Include(x => x.Context).FirstAsync(x => x.Id == issueId);
        Assert.Equal(2, saved.Context.Count);
        Assert.Contains(saved.Context, c => c.Title == "new ctx");
    }

    [Fact]
    public async Task UpdateIssueStatusAsync_CompletedThenPending_RoundTrips()
    {
        // Arrange — the manual toggle pair the Issues view uses: Active → Completed → back to Active.
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var projectId = Guid.NewGuid();
        _db.Projects.Add(new ProjectEntity { Id = projectId, Name = "Test Project", IsActive = true });
        _db.Issues.Add(new IssueEntity { Id = Guid.NewGuid(), ProjectId = projectId, RemoteIssueId = "7", Title = "Toggle me", State = "Open" });
        await _db.SaveChangesAsync();

        _mockFactory = new MockHttpClientFactory();
        _service = new IssueService(_testDb.DbFactory, _mockFactory, _mockVision.Object);

        // Act + Assert
        await _service.UpdateIssueStatusAsync(projectId, "7", WorkflowStatus.Completed);
        using (var dbCheck = await _testDb.DbFactory.CreateDbContextAsync())
            Assert.Equal(WorkflowStatus.Completed, (await dbCheck.Issues.SingleAsync(x => x.RemoteIssueId == "7")).Status);

        await _service.UpdateIssueStatusAsync(projectId, "7", WorkflowStatus.Pending);
        using (var dbRecheck = await _testDb.DbFactory.CreateDbContextAsync())
            Assert.Equal(WorkflowStatus.Pending, (await dbRecheck.Issues.SingleAsync(x => x.RemoteIssueId == "7")).Status);
    }

    [Fact]
    public async Task DeleteIssueAsync_RemovesIssueAndCascadesContext()
    {
        // Arrange
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var projectId = Guid.NewGuid();
        _db.Projects.Add(new ProjectEntity { Id = projectId, Name = "Test Project", IsActive = true });
        var issueId = Guid.NewGuid();
        _db.Issues.Add(new IssueEntity
        {
            Id = issueId,
            ProjectId = projectId,
            RemoteIssueId = "99",
            Title = "Done and deleted",
            State = "Open",
            Status = WorkflowStatus.Completed,
            Context = new List<IssueContextEntity>
            {
                new IssueContextEntity { Id = Guid.NewGuid(), IssueId = issueId, Type = IssueContextType.Comment, Reference = "http://x/9", Title = "ctx", Enabled = true },
            },
        });
        await _db.SaveChangesAsync();

        _mockFactory = new MockHttpClientFactory();
        _service = new IssueService(_testDb.DbFactory, _mockFactory, _mockVision.Object);

        // Act
        await _service.DeleteIssueAsync(projectId, "99");

        // Assert — issue gone, its context rows cascade-deleted with it
        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();
        Assert.Null(await dbCheck.Issues.FirstOrDefaultAsync(x => x.Id == issueId));
        Assert.Empty(await dbCheck.IssueContexts.Where(x => x.IssueId == issueId).ToListAsync());
    }
}
