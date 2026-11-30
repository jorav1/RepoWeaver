using System;
using System.Collections.Generic;
using System.Linq;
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

public class WorkflowInitializationTests : IAsyncLifetime
{
    private readonly TestDatabase _testDb;
    private WorkflowService _workflowService;
    private readonly Mock<IRepositoryService> _mockGitService;
    private readonly Mock<IPromptService> _mockPromptService;

    public WorkflowInitializationTests()
    {
        _testDb = new TestDatabase();
        _mockGitService = new Mock<IRepositoryService>();
        _mockPromptService = new Mock<IPromptService>();
    }

    public async ValueTask InitializeAsync()
    {
        var mockGitService = new Mock<IGitWorkflowService>();
        var mockLogger = new Mock<IWorkflowLogger>();
        var mockProgress = new Mock<IProgress<AgentProgressEventModel>>();
        var mockProgressService = new Mock<IWorkflowProgressService>();
        var mockAgentRuntime = new Mock<IAgentRuntime>();

        var workflowServiceMock = new Mock<IGitWorkflowService>();
        _workflowService = new WorkflowService(
            gitService: _mockGitService.Object,
            dbFactory: _testDb.DbFactory,
            agentRuntime: mockAgentRuntime.Object,
            gitWorkflowService: workflowServiceMock.Object,
            logger: mockLogger.Object,
            progressService: mockProgressService.Object
        );
    }

    public async ValueTask DisposeAsync()
    {
        _testDb.Dispose();
    }

    [Fact]
    public async Task InitializeDefaultWorkflowAsync_CreatesDefaultStepsAndVariables()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        using (var db = _testDb.CreateContext())
        {
            db.Projects.Add(
                new ProjectEntity
                {
                    Id = projectId,
                    Name = "Test Project",
                    Description = "Test Description",
                }
            );
            await db.SaveChangesAsync();
        }

        // Act
        await _workflowService.InitializeDefaultWorkflowAsync(projectId);

        // Assert
        using var dbCheck = await _testDb.DbFactory.CreateDbContextAsync();
        var workflow = await dbCheck
            .WorkflowDefinitions.Include(w => w.Steps)
            .FirstOrDefaultAsync(w => w.ProjectId == projectId);

        Assert.NotNull(workflow);
        Assert.Equal("Default Workflow", workflow.Name);
        Assert.Equal(4, workflow.Steps.Count);

        // Check steps names and order
        var stepNames = workflow.Steps.OrderBy(s => s.Order).Select(s => s.Name).ToList();
        Assert.Equal(new[] { "Planner", "Worker", "Reviewer", "Documentation" }, stepNames);

        // Check variables
        var variables = await dbCheck
            .PromptVariableDefinitions.Where(v => v.ProjectId == projectId)
            .ToListAsync();

        // Each step has an OutputVariable: Name + "Output"
        Assert.Equal(4, variables.Count);
        Assert.Contains(variables, v => v.Name == "PlannerOutput");
        Assert.Contains(variables, v => v.Name == "WorkerOutput");
        Assert.Contains(variables, v => v.Name == "ReviewerOutput");
        Assert.Contains(variables, v => v.Name == "DocumentationOutput");
    }
}
