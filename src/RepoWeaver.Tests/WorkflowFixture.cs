using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;
using Xunit;

namespace RepoWeaver.Tests;

public sealed class WorkflowFixture : IAsyncLifetime
{
    public TestDatabase Database { get; } = new();

    public ProjectModel SeededProject { get; private set; } = null!;

        public async ValueTask InitializeAsync()
        {
            await using var db = await Database.DbFactory.CreateDbContextAsync();

            var projectId = Guid.NewGuid();

            var projectEntity = new ProjectEntity
            {
                Id = projectId,
                Name = "Seeded Project",
                DefaultModelName = "gpt-4o",
                EnableDocumentation = true,
                EnableGit = true,
                EnableRemoteIssues = false,
                RetryCount = 0,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
            };

            var repoSettings = TestData.CreateRepositorySettings(projectId);
            var issueConfig = TestData.CreateIssueConfiguration(projectId);

            projectEntity.RepositorySettings = repoSettings;
            projectEntity.IssueConfiguration = issueConfig;

            db.Projects.Add(projectEntity);

            // Canonical role-anchored workflow, mirroring the production seeder:
            // Planner -> Worker (RetryCount=3) -> Reviewer -> Documentation.
            var stepDefinitions = new List<WorkflowStepDefinitionEntity>
            {
                new()
                {
                    Name = "Planner",
                    Type = WorkflowStepType.Agent,
                    Role = PromptRole.Planner,
                    Order = 1,
                    Enabled = true,
                    OutputVariable = "PlannerOutput",
                    PromptTemplate = new PromptTemplateEntity { Role = PromptRole.Planner, Content = $"Plan for {{IssueTitle}}." },
                },
                new()
                {
                    Name = "Worker",
                    Type = WorkflowStepType.Agent,
                    Role = PromptRole.Worker,
                    Order = 2,
                    Enabled = true,
                    RetryCount = 3,
                    OutputVariable = "WorkerOutput",
                    PromptTemplate = new PromptTemplateEntity { Role = PromptRole.Worker, Content = $"Implement per {{PlannerOutput}}." },
                },
                new()
                {
                    Name = "Reviewer",
                    Type = WorkflowStepType.Agent,
                    Role = PromptRole.Reviewer,
                    Order = 3,
                    Enabled = true,
                    OutputVariable = "ReviewerOutput",
                    PromptTemplate = new PromptTemplateEntity
                    {
                        Role = PromptRole.Reviewer,
                        Content = $"Review base={{BaseCommitSha}} commit={{CommitSha}}; work: {{WorkerOutput}}"
                    },
                },
                new()
                {
                    Name = "Documentation",
                    Type = WorkflowStepType.Agent,
                    Role = PromptRole.Documenter,
                    Order = 4,
                    Enabled = true,
                    OutputVariable = "DocumentationOutput",
                    PromptTemplate = new PromptTemplateEntity { Role = PromptRole.Documenter, Content = $"Document in {{WikiFolder}}." },
                }
            };

            db.WorkflowDefinitions.Add(
                new WorkflowDefinitionEntity
                {
                    ProjectId = projectId,
                    Name = "Test Default Workflow",
                    Description = "Seeded for testing",
                    Created = DateTime.UtcNow,
                    Updated = DateTime.UtcNow,
                    IsActive = true,
                    Steps = stepDefinitions,
                }
            );

            // Variable definitions so cross-step placeholders resolve like in production.
            foreach (var outputVariable in new[] { "PlannerOutput", "WorkerOutput", "ReviewerOutput", "DocumentationOutput" })
            {
                db.PromptVariableDefinitions.Add(
                    new PromptVariableDefinitionEntity
                    {
                        ProjectId = projectId,
                        Name = outputVariable,
                        Type = PromptVariableType.UserEditable,
                    }
                );
            }

            await db.SaveChangesAsync();

            // Expose the model version of the seeded data
            SeededProject = RepoWeaver.Mappings.ProjectMappings.ToModel(projectEntity);
        }

    public async ValueTask DisposeAsync()
    {
        Database.Dispose();
        await Task.CompletedTask;
    }
}
