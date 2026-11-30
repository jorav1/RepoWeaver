using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class PromptServiceTests : IAsyncLifetime
{
    private readonly TestDatabase _testDb;
    private readonly Mock<IProjectSessionService> _mockSessionService;
    private readonly Mock<IPromptParserService> _mockParserService;
    private PromptService _service;
    private Guid _projectId;

    public PromptServiceTests()
    {
        _testDb = new TestDatabase();
        _mockSessionService = new Mock<IProjectSessionService>();
        _mockParserService = new Mock<IPromptParserService>();

        _projectId = Guid.NewGuid();
        _mockSessionService.Setup(s => s.HasProject).Returns(true);
        _mockSessionService
            .Setup(s => s.CurrentProject)
            .Returns(new ProjectModel { Id = _projectId });

        _service = new PromptService(
            _testDb.DbFactory,
            _mockSessionService.Object,
            _mockParserService.Object
        );
    }

    public async ValueTask InitializeAsync()
    {
        using var db = _testDb.CreateContext();
        var project = new ProjectEntity
        {
            Id = _projectId,
            Name = "TestProject",
            Description = "Test Description",
        };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        _testDb.Dispose();
    }

    [Fact]
    public async Task UpdateTemplateAsync_UpdatesTemplateInDatabase()
    {
        Guid templateId;
        using (var db = _testDb.CreateContext())
        {
            var template = new PromptTemplateEntity
            {
                Id = Guid.NewGuid(),
                Role = PromptRole.Planner,
                Content = "Old Content",
                Updated = DateTime.UtcNow,
            };
            db.PromptTemplates.Add(template);
            await db.SaveChangesAsync();
            templateId = template.Id;
        }

        await _service.UpdateTemplateAsync(templateId, "New Content");

        using (var db = _testDb.CreateContext())
        {
            var updatedTemplate = await db.PromptTemplates.FindAsync(templateId);
            Assert.NotNull(updatedTemplate);
            Assert.Equal("New Content", updatedTemplate.Content);
        }
    }

    [Fact]
    public async Task GetTemplateContentAsync_ReturnsSavedContent_AndNullForMissingId()
    {
        Guid id;
        using (var db = _testDb.CreateContext())
        {
            var template = new PromptTemplateEntity
            {
                Id = Guid.NewGuid(),
                Role = PromptRole.Planner,
                Content = "Seed",
            };
            db.PromptTemplates.Add(template);
            await db.SaveChangesAsync();
            id = template.Id;
        }

        Assert.Equal("Seed", await _service.GetTemplateContentAsync(id));

        // The save-then-fresh-read pair that backs PromptsView loading after a Save.
        await _service.UpdateTemplateAsync(id, "Saved");
        Assert.Equal("Saved", await _service.GetTemplateContentAsync(id));

        Assert.Null(await _service.GetTemplateContentAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetWorkflowsAsync_ReturnsWorkflowsForProject()
    {
        using (var db = _testDb.CreateContext())
        {
            db.WorkflowDefinitions.Add(
                new WorkflowDefinitionEntity
                {
                    Id = Guid.NewGuid(),
                    ProjectId = _projectId,
                    Name = "Test Workflow",
                    Description = "Test Description",
                    IsActive = true,
                    Created = DateTime.UtcNow,
                    Updated = DateTime.UtcNow,
                }
            );
            await db.SaveChangesAsync();
        }

        var result = await _service.GetWorkflowsAsync(_projectId);

        Assert.Single(result);
        Assert.Equal("Test Workflow", result.First().Name);
    }

    [Fact]
    public async Task GetStepsForWorkflowAsync_ReturnsStepsForWorkflow()
    {
        Guid workflowId;
        using (var db = _testDb.CreateContext())
        {
            var workflowIdEntity = Guid.NewGuid();
            var templateId = Guid.NewGuid();

            var workflow = new WorkflowDefinitionEntity
            {
                Id = workflowIdEntity,
                ProjectId = _projectId,
                Name = "Test Workflow",
                IsActive = true,
            };
            db.WorkflowDefinitions.Add(workflow);

            var template = new PromptTemplateEntity
            {
                Id = templateId,
                Role = PromptRole.Planner,
                Content = "Code Content",
            };
            db.PromptTemplates.Add(template);

            var step = new WorkflowStepDefinitionEntity
            {
                Id = Guid.NewGuid(),
                WorkflowDefinitionId = workflowIdEntity,
                Name = "Test Step",
                Role = PromptRole.Planner,
                PromptTemplateId = templateId,
                Order = 1,
                Enabled = true,
                Type = WorkflowStepType.Agent,
            };
            db.WorkflowStepDefinitions.Add(step);

            await db.SaveChangesAsync();
            workflowId = workflowIdEntity;
        }

        var result = await _service.GetStepsForWorkflowAsync(workflowId);

        Assert.Single(result);
        Assert.Equal("Test Step", result.First().Name);
        Assert.Equal("Code Content", result.First().PromptContent);
    }

    [Fact]
    public async Task CreateWorkflowAsync_CreatesActiveDefinition()
    {
        var model = await _service.CreateWorkflowAsync(_projectId, "My Flow", "a custom flow");

        Assert.Equal("My Flow", model.Name);
        Assert.True(model.IsActive);

        using (var db = _testDb.CreateContext())
        {
            var stored = await db.WorkflowDefinitions.SingleAsync(w => w.ProjectId == _projectId && w.Name == "My Flow");
            Assert.True(stored.IsActive);   // listed by GetWorkflowsAsync, which filters on IsActive.
        }
    }

    [Fact]
    public async Task CreateStepAsync_PersistsStepTemplateAndOutputVariable_AndSkipsDuplicate()
    {
        var workflow = await _service.CreateWorkflowAsync(_projectId, "Flow", "");

        var step = await _service.CreateStepAsync(
            _projectId, workflow.Id,
            new WorkflowStepDefinitionModel { Name = "Test", Description = "does the thing" }, CancellationToken.None);

        Assert.Equal("TestOutput", step.OutputVariable);
        Assert.True(step.Enabled);
        Assert.Equal(1, step.Order);
        Assert.Equal("does the thing", step.PromptContent);   // default template content is the description.

        using (var db = _testDb.CreateContext())
        {
            var entity = await db.WorkflowStepDefinitions.Include(e => e.PromptTemplate)
                .SingleAsync(e => e.Id == step.Id);

            Assert.NotNull(entity.PromptTemplate);   // same link seeding uses (step nav + PromptTemplateId).
            Assert.Equal(entity.PromptTemplate!.Id, entity.PromptTemplateId);

            // '<Name>Output' registered as a project variable exactly like the seeded defaults (locked).
            var variable = await db.PromptVariableDefinitions.SingleAsync(v => v.Name == "TestOutput");
            Assert.False(variable.AllowDelete);
            Assert.False(variable.AllowEdit);
        }

        // Second step with the same output name: no duplicate definition, order advances.
        var again = await _service.CreateStepAsync(
            _projectId, workflow.Id,
            new WorkflowStepDefinitionModel { Name = "Test" }, CancellationToken.None);

        Assert.Equal(2, again.Order);

        using (var db = _testDb.CreateContext())
        {
            var count = await db.PromptVariableDefinitions.CountAsync(v => v.Name == "TestOutput");
            Assert.Equal(1, count);   // two steps share the output name; still one definition.
        }
    }
}
