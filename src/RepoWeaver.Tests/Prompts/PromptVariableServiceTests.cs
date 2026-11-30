using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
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

public class PromptVariableServiceTests : IAsyncLifetime
{
    private readonly TestDatabase _testDb;
    private readonly Mock<IProjectSessionService> _mockProjectSessionService;
    private readonly PromptVariableService _service;
    private readonly Guid _projectId;

    public PromptVariableServiceTests()
    {
        _testDb = new TestDatabase();
        _mockProjectSessionService = new Mock<IProjectSessionService>();

        _projectId = Guid.NewGuid();
        _mockProjectSessionService.Setup(s => s.HasProject).Returns(true);
        _mockProjectSessionService
            .Setup(s => s.CurrentProject)
            .Returns(new ProjectModel { Id = _projectId });

        _service = new PromptVariableService(_testDb.DbFactory, _mockProjectSessionService.Object);
    }

    public async ValueTask InitializeAsync()
    {
        using var db = _testDb.CreateContext();
        var project = new ProjectEntity
        {
            Id = _projectId,
            Name = "Test Project",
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
    public async Task GetVariablesAsync_ReturnsEmptyWhenNoData()
    {
        var result = await _service.GetVariablesAsync();
        Assert.Empty(result);
    }

    [Fact]
    public async Task AddVariableAsync_AddsVariableToDatabase()
    {
        var variable = new PromptVariableDefinitionModel
        {
            Id = Guid.NewGuid(),
            ProjectId = _projectId,
            Name = "TestVar",
            DisplayName = "Test Display Name",
            Description = "Test Description",
            Type = PromptVariableType.UserEditable,
        };

        await _service.AddVariableAsync(variable);

        var result = await _service.GetVariablesAsync();
        Assert.Single(result);
        Assert.Equal("TestVar", result.First().Name);
    }

    [Fact]
    public async Task UpdateVariableAsync_UpdatesExistingVariable()
    {
        var variableId = Guid.NewGuid();
        var variable = new PromptVariableDefinitionModel
        {
            Id = variableId,
            ProjectId = _projectId,
            Name = "UpdateMe",
            DisplayName = "Old Display Name",
            Description = "Old Description",
            Type = PromptVariableType.UserEditable,
        };

        await _service.AddVariableAsync(variable);

        var updated = new PromptVariableDefinitionModel
        {
            Id = variableId,
            ProjectId = _projectId,
            Name = "UpdateMe",
            DisplayName = "New Display Name",
            Description = "New Description",
            Type = PromptVariableType.UserEditable,
        };

        await _service.UpdateVariableAsync(updated);

        var result = await _service.GetVariablesAsync();
        Assert.Single(result);
        Assert.Equal("New Display Name", result.First().DisplayName);
        Assert.Equal("New Description", result.First().Description);
    }

    [Fact]
    public async Task DeleteVariableAsync_RemovesVariable()
    {
        var variableId = Guid.NewGuid();
        var variable = new PromptVariableDefinitionModel
        {
            Id = variableId,
            ProjectId = _projectId,
            Name = "DeleteMe",
            DisplayName = "Delete Me",
            Description = "Desc",
            Type = PromptVariableType.UserEditable,
        };

        await _service.AddVariableAsync(variable);

        await _service.DeleteVariableAsync(variableId);

        var result = await _service.GetVariablesAsync();
        Assert.Empty(result);
    }

    [Fact]
    public async Task UpdateVariableAsync_ChangesNameSuccessfully()
    {
        var variableId = Guid.NewGuid();
        var variable = new PromptVariableDefinitionModel
        {
            Id = variableId,
            ProjectId = _projectId,
            Name = "OldName",
            DisplayName = "Old Display Name",
            Description = "Old Description",
            Type = PromptVariableType.UserEditable,
        };

        await _service.AddVariableAsync(variable);

        var updated = new PromptVariableDefinitionModel
        {
            Id = variableId,
            ProjectId = _projectId,
            Name = "NewName",
            DisplayName = "New Display Name",
            Description = "New Description",
            Type = PromptVariableType.UserEditable,
        };

        await _service.UpdateVariableAsync(updated);

        var result = await _service.GetVariablesAsync();
        Assert.Single(result);
        Assert.Equal("NewName", result.First().Name);
    }

    [Fact]
    public async Task GetVariablesAsync_FiltersCorrectlyByProject()
    {
        var otherProjectId = Guid.NewGuid();
        var variable1 = new PromptVariableDefinitionModel
        {
            Id = Guid.NewGuid(),
            ProjectId = _projectId,
            Name = "Var1",
            DisplayName = "Var1",
            Description = "Desc 1",
            Type = PromptVariableType.UserEditable,
        };
        var variable2 = new PromptVariableDefinitionModel
        {
            Id = Guid.NewGuid(),
            ProjectId = otherProjectId,
            Name = "Var2",
            DisplayName = "Var2",
            Description = "Desc 2",
            Type = PromptVariableType.UserEditable,
        };

        // We need to add them to the DB directly since AddVariableAsync uses _projectSessionService.CurrentProject.Id
        using (var db = _testDb.CreateContext())
        {
            db.Projects.Add(
                new ProjectEntity
                {
                    Id = otherProjectId,
                    Name = "Other Project",
                    ProjectFolder = "OtherFolder",
                }
            );
            db.PromptVariableDefinitions.Add(
                new PromptVariableDefinitionEntity
                {
                    Id = variable1.Id,
                    ProjectId = variable1.ProjectId,
                    Name = variable1.Name,
                    DisplayName = variable1.DisplayName,
                    Description = variable1.Description,
                    Type = variable1.Type,
                    Category = variable1.Category,
                    DefaultValue = variable1.DefaultValue,
                    ExampleValue = variable1.ExampleValue,
                    ValidationRegex = variable1.ValidationRegex,
                    AllowDelete = variable1.AllowDelete,
                    AllowEdit = variable1.AllowEdit,
                    IsHidden = variable1.IsHidden,
                    SortOrder = variable1.SortOrder,
                }
            );
            db.PromptVariableDefinitions.Add(
                new PromptVariableDefinitionEntity
                {
                    Id = variable2.Id,
                    ProjectId = variable2.ProjectId,
                    Name = variable2.Name,
                    DisplayName = variable2.DisplayName,
                    Description = variable2.Description,
                    Type = variable2.Type,
                    Category = variable2.Category,
                    DefaultValue = variable2.DefaultValue,
                    ExampleValue = variable2.ExampleValue,
                    ValidationRegex = variable2.ValidationRegex,
                    AllowDelete = variable2.AllowDelete,
                    AllowEdit = variable2.AllowEdit,
                    IsHidden = variable2.IsHidden,
                    SortOrder = variable2.SortOrder,
                }
            );
            await db.SaveChangesAsync();
        }

        var result = await _service.GetVariablesAsync();
        Assert.Single(result);
        Assert.Equal("Var1", result.First().Name);
    }
}
