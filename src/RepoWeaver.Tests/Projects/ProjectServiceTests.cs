using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Helpers;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class ProjectServiceTests : IAsyncLifetime
{
    private readonly TestDatabase _testDb;
    private ProjectService _service;
    private readonly Mock<IKnowledgeBaseService> _mockKnowledgeBase;
    private readonly Mock<IWorkflowService> _mockWorkflowService;

    public ProjectServiceTests()
    {
        _testDb = new TestDatabase();
        _mockKnowledgeBase = new Mock<IKnowledgeBaseService>();
        _mockWorkflowService = new Mock<IWorkflowService>();
    }

    public async ValueTask InitializeAsync()
    {
        await SeedData();
        _service = new ProjectService(
            _testDb.DbFactory,
            _mockKnowledgeBase.Object,
            _mockWorkflowService.Object
        );
    }

    public async ValueTask DisposeAsync()
    {
        _testDb.Dispose();
    }

    private async Task SeedData()
    {
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();

        var project1 = new ProjectEntity
        {
            Id = Guid.NewGuid(),
            Name = "TestProject",
            Description = "A test project",
            RepositorySettings = new RepositorySettingsEntity
            {
                Provider = RepositoryProvider.GitHub,
                UpdatedAt = DateTime.UtcNow,
            },
            IssueConfiguration = new IssueConfigurationEntity
            {
                MaxIssuesToRetrieve = 100,
                UpdatedAt = DateTime.UtcNow,
            },
        };

        var project2 = new ProjectEntity
        {
            Id = Guid.NewGuid(),
            Name = "AnotherProject",
            Description = "Another test project",
            RepositorySettings = new RepositorySettingsEntity
            {
                Provider = RepositoryProvider.GitHub,
                UpdatedAt = DateTime.UtcNow,
            },
            IssueConfiguration = new IssueConfigurationEntity
            {
                MaxIssuesToRetrieve = 100,
                UpdatedAt = DateTime.UtcNow,
            },
        };

        await _db.Projects.AddRangeAsync(project1, project2);
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task GetProjectsAsync_ReturnsAllProjects()
    {
        var result = await _service.GetProjectsAsync();

        Assert.Equal(2, result.Count);
        Assert.Contains(result, p => p.Name == "TestProject");
        Assert.Contains(result, p => p.Name == "AnotherProject");
    }

    [Fact]
    public async Task GetCurrentProjectAsync_ReturnsFirstProject()
    {
        var result = await _service.GetCurrentProjectAsync();

        Assert.NotNull(result);
        Assert.True(result.Name == "TestProject" || result.Name == "AnotherProject");
    }

    [Fact]
    public async Task CreateProjectAsync_AddsNewProjectAndCallsDependencies()
    {
        var projectFolder = "/repo/newproject";
        var model = new ProjectModel
        {
            Name = "NewProject",
            Description = "A new project",
            ProjectFolder = projectFolder,
            EnableDocumentation = true,
            RepositorySettings = new RepositorySettingsModel
            {
                Provider = RepositoryProvider.GitHub,
                RepositoryUrl = "https://github.com/user/repo",
                Owner = "user",
                RepositoryName = "repo",
                DefaultBranch = "main",
                Username = "user",
                AccessToken = "token",
            },
            IssueConfiguration = new IssueConfigurationModel
            {
                MaxIssuesToRetrieve = 50,
                Sources = new List<IssueSourceModel>
                {
                    new() { Name = "GitHub", Provider = IssueProvider.GitHub },
                },
                Filters = new List<IssueFilterModel> { new() { Name = "Open Only" } },
            },
        };

        var result = await _service.CreateProjectAsync(model);

        // Verify DB insertion
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var dbProject = await _db.Projects.FirstOrDefaultAsync(p => p.Name == "NewProject");
        Assert.NotNull(dbProject);
        Assert.Equal(model.Description, dbProject.Description);

        // Verify dependency calls
        _mockKnowledgeBase.Verify(m => m.CreateAsync(It.IsAny<ProjectModel>()), Times.Once);
        _mockWorkflowService.Verify(
            m => m.InitializeDefaultWorkflowAsync(dbProject.Id),
            Times.Once
        );
    }

    [Fact]
    public async Task UpdateProjectAsync_UpdatesExistingProject()
    {
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var project = await _db.Projects.FirstAsync();
        var projectId = project.Id;

        var model = new ProjectModel
        {
            Id = projectId,
            Name = "UpdatedName",
            Description = "Updated description",
            ProjectFolder = "/repo/updated",
        };

        var result = await _service.UpdateProjectAsync(model);

        Assert.Equal("UpdatedName", result.Name);
        Assert.Equal("Updated description", result.Description);
    }

    [Fact]
    public async Task DeleteProjectAsync_RemovesProject()
    {
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var project = await _db.Projects.FirstAsync(p => p.Name == "TestProject");
        var projectId = project.Id;

        await _service.DeleteProjectAsync(projectId);

        // Use a fresh context to check if it's gone
        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();
        var result = await dbCheck.Projects.FindAsync(projectId);
        Assert.Null(result);
    }

    [Fact]
    public async Task SetCurrentProjectAsync_ThrowsOnNonExistentId()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await _service.SetCurrentProjectAsync(Guid.NewGuid())
        );
    }

    [Fact]
    public async Task GetProjectByIdAsync_ReturnsCorrectProject()
    {
        await using var _db = await _testDb.DbFactory.CreateDbContextAsync();
        var project = await _db.Projects.FirstAsync();
        var projectId = project.Id;

        var result = await _service.GetProjectByIdAsync(projectId);

        Assert.NotNull(result);
        Assert.Equal(projectId, result.Id);
    }


    [Fact]
    public async Task CreateProjectAsync_SeedsDefaultWorkflowStepsPromptsAndVariables()
    {
        // Real WorkflowService (not a mock) so the seeding actually persists into _testDb and can be asserted below.
        var workflow = new WorkflowService(
            gitService: new Mock<IRepositoryService>().Object,
            dbFactory: _testDb.DbFactory,
            gitWorkflowService: new Mock<IGitWorkflowService>().Object,
            logger: new Mock<IWorkflowLogger>().Object,
            progressService: new Mock<IWorkflowProgressService>().Object
        );
        var service = new ProjectService(_testDb.DbFactory, _mockKnowledgeBase.Object, workflow);

        // EnableDocumentation=false keeps knowledge-base side effects out; the seeding itself is unconditional.
        var model = new ProjectModel
        {
            Name = "Seeded",
            Description = "",
            ProjectFolder = "/repo/seeded",
            DocumentationFolder = "Wiki",
        };

        var result = await service.CreateProjectAsync(model);

        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();

        // Default workflow: four steps in role order, each carrying its canonical full prompt.
        var def = await dbCheck.WorkflowDefinitions.Include(w => w.Steps).ThenInclude(s => s.PromptTemplate)
            .FirstOrDefaultAsync(w => w.ProjectId == result.Id);
        Assert.NotNull(def);
        Assert.Equal("Default Workflow", def.Name);

        var steps = def!.Steps.OrderBy(s => s.Order).ToList();
        Assert.Equal(4, steps.Count);
        var expectedSteps = new (string Name, PromptRole Role, string OutputVariable, string Content)[]
        {
            ("Planner", PromptRole.Planner, "PlannerOutput", FullPrompts.GetFullPlannerPrompt()),
            ("Worker", PromptRole.Worker, "WorkerOutput", FullPrompts.GetFullWorkerPrompt()),
            ("Reviewer", PromptRole.Reviewer, "ReviewerOutput", FullPrompts.GetFullReviewerPrompt()),
            ("Documentation", PromptRole.Documenter, "DocumentationOutput", FullPrompts.GetFullDocumenterPrompt())
        };

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            Assert.True(step.Enabled);
            Assert.Equal(expectedSteps[i].Name, step.Name);
            Assert.Equal(expectedSteps[i].Role, step.Role);
            Assert.Equal(expectedSteps[i].OutputVariable, step.OutputVariable);

            var template = step.PromptTemplate;   // default prompt attached to the step — not a placeholder.
            Assert.NotNull(template);
            Assert.Equal(expectedSteps[i].Content, template.Content);
        }
        Assert.Equal(3, steps[1].RetryCount);   // Worker's default retry cap

        // 7 built-ins + 4 step outputs; all locked so the user cannot delete or rename them.
        var variables = await dbCheck.PromptVariableDefinitions.Where(v => v.ProjectId == result.Id).ToListAsync();
        var byName = variables.ToDictionary(v => v.Name);
        Assert.Equal(11, variables.Count());

        foreach (var name in new[]
        {
            "IssueTitle", "IssueBody", "ProjectName", "WikiFolder", "BaseCommitSha", "CommitSha", "AttachmentList",
            "PlannerOutput", "WorkerOutput", "ReviewerOutput", "DocumentationOutput"
        })
        {
            Assert.False(byName[name].AllowDelete, name);
            Assert.False(byName[name].AllowEdit, name);
        }

        // Types and default values the built-ins ship with.
        Assert.Equal(PromptVariableType.Issue, byName["IssueTitle"].Type);
        Assert.Equal(PromptVariableType.Repository, byName["ProjectName"].Type);
        Assert.Equal("Seeded", byName["ProjectName"].DefaultValue);
        Assert.Equal("/repo/seeded/Wiki", byName["WikiFolder"].DefaultValue);
    }


    [Fact]
    public async Task CreateProjectAsync_LinksDoomLoopSettingsWithDefaults()
    {
        var model = new ProjectModel
        {
            Name = "DoomLoopProject",
            Description = "",
            ProjectFolder = "/repo/doomloop",
        };

        var result = await _service.CreateProjectAsync(model);

        Assert.NotNull(result.DoomLoopSettings);

        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();
        var entity = await dbCheck.DoomLoopSettings.FirstOrDefaultAsync(d => d.ProjectId == result.Id);

        Assert.NotNull(entity);
        Assert.True(entity.Enabled);
        Assert.Equal(2, entity.MaximumAutomaticInterventions);
        Assert.Equal(70, entity.MaximumThreshold);
        Assert.Equal(30, entity.ToolRepeatPenalty);
        Assert.Equal(15, entity.ErrorRepeatPenalty);
        Assert.Equal(20, entity.CyclePenalty);
        Assert.Equal(15, entity.SimilarityPenalty);
        Assert.Equal(15, entity.NoProgressPenalty);
    }

    [Fact]
    public async Task DoomLoopSettings_RoundtripThroughSettingsService()
    {
        var model = new ProjectModel
        {
            Name = "DoomLoopRoundtrip",
            Description = "",
            ProjectFolder = "/repo/doomloop-rt",
        };
        var project = await _service.CreateProjectAsync(model);

        var settingsService = new SettingsService(_testDb.DbFactory);
        var fetched = await settingsService.GetDoomLoopSettingsAsync(project.Id);
        Assert.NotNull(fetched);

        fetched.Enabled = false;
        fetched.MaximumAutomaticInterventions = 5;
        fetched.MaximumThreshold = 40;
        fetched.ToolRepeatPenalty = 10;
        fetched.ErrorRepeatPenalty = 20;
        fetched.CyclePenalty = 30;
        fetched.SimilarityPenalty = 5;
        fetched.NoProgressPenalty = 25;

        await settingsService.UpdateDoomLoopSettingsAsync(fetched, project.Id);

        var reloaded = await settingsService.GetDoomLoopSettingsAsync(project.Id);
        Assert.NotNull(reloaded);
        Assert.False(reloaded.Enabled);
        Assert.Equal(5, reloaded.MaximumAutomaticInterventions);
        Assert.Equal(40, reloaded.MaximumThreshold);
        Assert.Equal(10, reloaded.ToolRepeatPenalty);
        Assert.Equal(20, reloaded.ErrorRepeatPenalty);
        Assert.Equal(30, reloaded.CyclePenalty);
        Assert.Equal(5, reloaded.SimilarityPenalty);
        Assert.Equal(25, reloaded.NoProgressPenalty);
    }

    // Regression: PromptVariableDefinitions used to carry a global UNIQUE(Name) index while every project seeds its own PlannerOutput/IssueTitle/etc. — the second project's creation violated it. The index is now per-project.
    [Fact]
    public async Task CreateProjectAsync_SecondProjectDoesNotViolateVariableNameUniqueness()
    {
        var workflow = new WorkflowService(
            gitService: new Mock<IRepositoryService>().Object,
            dbFactory: _testDb.DbFactory,
            gitWorkflowService: new Mock<IGitWorkflowService>().Object,
            logger: new Mock<IWorkflowLogger>().Object,
            progressService: new Mock<IWorkflowProgressService>().Object
        );
        var service = new ProjectService(_testDb.DbFactory, _mockKnowledgeBase.Object, workflow);

        var first = await service.CreateProjectAsync(new ProjectModel { Name = "Alpha", Description = "", ProjectFolder = "/repo/alpha", DocumentationFolder = "Wiki" });
        var second = await service.CreateProjectAsync(new ProjectModel { Name = "Beta", Description = "", ProjectFolder = "/repo/beta", DocumentationFolder = "Wiki" });

        Assert.NotEqual(first.Id, second.Id);

        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();
        // Both projects own a same-named variable — legal only under the composite (ProjectId, Name) index.
        Assert.Equal(2, await dbCheck.PromptVariableDefinitions.CountAsync(v => v.Name == "PlannerOutput"));
    }
}
