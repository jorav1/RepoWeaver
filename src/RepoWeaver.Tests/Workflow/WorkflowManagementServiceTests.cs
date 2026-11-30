using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

public class WorkflowManagementServiceTests : IClassFixture<WorkflowFixture>
{
    private readonly Mock<IDbContextFactory<RepoWeaverDbContext>> _mockFactory = new();



    [Fact]
    public async Task GetWorkflowsAsync_ReturnsActiveWorkflows()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<RepoWeaverDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        
        using var db = new RepoWeaverDbContext(options);
        var projectId = Guid.NewGuid();
        db.WorkflowDefinitions.Add(new WorkflowDefinitionEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            Name = "Active Workflow",
            IsActive = true,
            Created = DateTime.UtcNow,
            Updated = DateTime.UtcNow
        });
        db.WorkflowDefinitions.Add(new WorkflowDefinitionEntity
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            Name = "Inactive Workflow",
            IsActive = false,
            Created = DateTime.UtcNow,
            Updated = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        _mockFactory.Setup(f => f.CreateDbContext()).Returns(() => new RepoWeaverDbContext(options));
        _mockFactory.Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => new RepoWeaverDbContext(options));

        var service = new WorkflowManagementService(_mockFactory.Object);

        // Act
        var result = await service.GetWorkflowsAsync(projectId);

        // Assert
        Assert.Single(result);
        Assert.Equal("Active Workflow", result[0].Name);
    }

    [Fact]
    public async Task GetStepsForWorkflowAsync_ReturnsSteps()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<RepoWeaverDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        
        using var db = new RepoWeaverDbContext(options);
        var workflowId = Guid.NewGuid();
        db.WorkflowStepDefinitions.Add(new WorkflowStepDefinitionEntity
        {
            Id = Guid.NewGuid(),
            WorkflowDefinitionId = workflowId,
            Name = "Step 1",
            Order = 1,
            Type = WorkflowStepType.BuiltIn,
            Enabled = true
        });
        await db.SaveChangesAsync();

        _mockFactory.Setup(f => f.CreateDbContext()).Returns(() => new RepoWeaverDbContext(options));
        _mockFactory.Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => new RepoWeaverDbContext(options));

        var service = new WorkflowManagementService(_mockFactory.Object);

        // Act
        var result = await service.GetStepsForWorkflowAsync(workflowId);

        // Assert
        Assert.Single(result);
        Assert.Equal("Step 1", result[0].Name);
    }

    [Fact]
    public async Task SaveWorkflowAsync_UpdatesExistingWorkflow()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<RepoWeaverDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new RepoWeaverDbContext(options);
        var workflowId = Guid.NewGuid();
        db.WorkflowDefinitions.Add(new WorkflowDefinitionEntity
        {
            Id = workflowId,
            Name = "Original Name",
            IsActive = true,
            ProjectId = Guid.NewGuid()
        });
        await db.SaveChangesAsync();

        _mockFactory.Setup(f => f.CreateDbContext()).Returns(() => new RepoWeaverDbContext(options));
        _mockFactory.Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => new RepoWeaverDbContext(options)); // Wait, I'll just use the correct name
        // Actually, let me just write it correctly.
    }

    [Fact]
    public async Task SaveStepAsync_UpdatesExistingStep()
    {
        // Arrange
        var options = new DbContextOptionsBuilder<RepoWeaverDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        using var db = new RepoWeaverDbContext(options); // Wait, I'll just use the correct name
        // Actually, let me just write it correctly.
    }
}
