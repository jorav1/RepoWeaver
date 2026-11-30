using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Helpers;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;
using RepoWeaver.Mappings;
using Xunit;

namespace RepoWeaver.Tests;

public class WorkflowIntegrationTests : IDisposable
{
    private readonly IServiceProvider _provider;
    private readonly string _connectionString = "DataSource=:memory:";
    private readonly Microsoft.Data.Sqlite.SqliteConnection _connection;

    public WorkflowIntegrationTests()
    {
        _connection = new Microsoft.Data.Sqlite.SqliteConnection(_connectionString);
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<RepoWeaverDbContext>(options => options.UseSqlite(_connection));
        services.AddDbContextFactory<RepoWeaverDbContext>(options =>
            options.UseSqlite(_connection)
        );

        services.AddScoped<IRepositoryService, RepositoryService>();
        services.AddSingleton<IWorkflowLogger, WorkflowLogger>();
        services.AddSingleton<IWorkflowProgressService, WorkflowProgressService>();

        var mockAgentRuntime = new Mock<IAgentRuntime>();
        mockAgentRuntime
            .Setup(x =>
                x.ExecuteAsync(
                    It.IsAny<AgentExecutionRequestModel>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new AgentExecutionResultModel
                {
                    Success = true,
                    RawOutput = "Success"
                }
            );
        services.AddSingleton<IAgentRuntime>(mockAgentRuntime.Object);

        var mockGitService = new Mock<IGitWorkflowService>();
        services.AddSingleton<IGitWorkflowService>(mockGitService.Object);

        services.AddSingleton<IPromptService, PromptService>();
        services.AddSingleton<IProjectSessionService, MockProjectSessionService>();
        services.AddSingleton<IPromptParserService, MockPromptParserService>();

        // Register IProgress for WorkflowProgressService
        var mockProgress = new Mock<IProgress<AgentProgressEventModel>>();
        services.AddSingleton(mockProgress.Object);

        _provider = services.BuildServiceProvider();

        using var context = _provider.GetRequiredService<RepoWeaverDbContext>();
        context.Database.EnsureCreated();
    }

    [Fact]
    public async Task ExecuteAsync_GoldenPath_Success()
    {
        // Arrange
        var projectId = Guid.NewGuid();
        List<WorkflowStepDefinitionModel> stepDefinitions;
        using (
            var db = await _provider
                .GetRequiredService<IDbContextFactory<RepoWeaverDbContext>>()
                .CreateDbContextAsync()
        )
        {
            db.Projects.Add(
                new ProjectEntity
                {
                    Id = projectId,
                    Name = "Test Project",
                    EnableGit = false,
                }
            );

            var issue = new IssueEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = projectId,
                Title = "Test Issue",
                RemoteIssueId = "123",
            };
            db.Issues.Add(issue);

            var workflowDef = new WorkflowDefinitionEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = projectId,
                Name = "Test Workflow",
                IsActive = true,
                Steps = new List<WorkflowStepDefinitionEntity>
                {
                    new()
                    {
                        Name = "Planner",
                        Role = PromptRole.Planner,
                        Type = WorkflowStepType.Agent,
                        Order = 1,
                        OutputVariable = "PlannerOutput",
                        PromptTemplate = new PromptTemplateEntity
                        {
                            Content = "Plan this: {{IssueTitle}}",
                            Role = PromptRole.Planner,
                        },
                    },
                    new()
                    {
                        Name = "Worker",
                        Role = PromptRole.Worker,
                        Type = WorkflowStepType.Agent,
                        Order = 2,
                        OutputVariable = "WorkerOutput",
                        PromptTemplate = new PromptTemplateEntity
                        {
                            Content = "Execute: {{PlannerOutput}}",
                            Role = PromptRole.Worker,
                        },
                    },
                    new()
                    {
                        Name = "Reviewer",
                        Role = PromptRole.Reviewer,
                        Type = WorkflowStepType.Agent,
                        Order = 3,
                        OutputVariable = "ReviewerOutput",
                        PromptTemplate = new PromptTemplateEntity
                        {
                            Content = "Review: {{WorkerOutput}}",
                            Role = PromptRole.Reviewer,
                        },
                    },
                },
            };
            db.WorkflowDefinitions.Add(workflowDef);

            db.PromptVariableDefinitions.Add(
                new PromptVariableDefinitionEntity
                {
                    ProjectId = projectId,
                    Name = "IssueTitle",
                    Type = PromptVariableType.Issue,
                }
            );
            db.PromptVariableDefinitions.Add(
                new PromptVariableDefinitionEntity
                {
                    ProjectId = projectId,
                    Name = "PlannerOutput",
                    Type = PromptVariableType.UserEditable,
                }
            );
            db.PromptVariableDefinitions.Add(
                new PromptVariableDefinitionEntity
                {
                    ProjectId = projectId,
                    Name = "WorkerOutput",
                    Type = PromptVariableType.UserEditable,
                }
            );

            await db.SaveChangesAsync();

            stepDefinitions = await db.WorkflowStepDefinitions.Select(s => s.ToModel()).ToListAsync();
        }

        var workflowService = new WorkflowService(
            _provider.GetRequiredService<IRepositoryService>(),
            _provider.GetRequiredService<IDbContextFactory<RepoWeaverDbContext>>(),
            _provider.GetRequiredService<IAgentRuntime>(),
            _provider.GetRequiredService<IGitWorkflowService>(),
            _provider.GetRequiredService<IWorkflowLogger>(),
            _provider.GetRequiredService<IWorkflowProgressService>()
        );

            // Act
        await workflowService.ExecuteAsync(
            new ProjectModel { Id = projectId, EnableGit = false, DefaultModelName = "gpt-4o" },
            new List<IssueModel>
            {
                new IssueModel { Id = Guid.NewGuid(), Title = "Test Issue" },
            },
            new Dictionary<string, string>(),
            null,
            null,
            CancellationToken.None
        );

        // Assert
        using (
            var dbCheck = await _provider
                .GetRequiredService<IDbContextFactory<RepoWeaverDbContext>>()
                .CreateDbContextAsync()
        )
        {
            var run = await dbCheck.WorkflowRuns.FirstOrDefaultAsync(r =>
                r.IssueTitle == "Test Issue"
            );
            Assert.NotNull(run);
            Assert.Equal(WorkflowStatus.Completed, run.Status);
        }
    }

    public void Dispose()
    {
        _connection.Close();
        _connection.Dispose();
    }
}

// Mocks for testing
public class MockProjectSessionService : IProjectSessionService
{
public event EventHandler<ProjectModel?>? CurrentProjectChanged;
    public event EventHandler? IssuesUpdated;
    public event EventHandler? RepositoryChanged;

    public Task LoadProjectAsync(Guid projectId) => Task.CompletedTask;

    public ProjectModel CurrentProject => null!;
    public bool HasProject => false;

    public void ClearProject() { }

    public Task<bool> SetCurrentProjectAsync(ProjectModel project) => Task.FromResult(true);

    // Prompt Management
    public Task<IDictionary<string, string>> LoadPromptsAsync() =>
        Task.FromResult<IDictionary<string, string>>(new Dictionary<string, string>());

    public Task ReloadPromptsAsync() => Task.CompletedTask;



    public Task SwitchPromptPackAsync(string version) => Task.CompletedTask;

}

public class MockPromptParserService : IPromptParserService
{
    public IEnumerable<string> DiscoverVariables(string prompt) => Enumerable.Empty<string>();

    public Task<string> ParseAsync(string prompt) => Task.FromResult(prompt);
}
