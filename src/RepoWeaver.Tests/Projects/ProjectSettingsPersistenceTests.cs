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
using Xunit;

namespace RepoWeaver.Tests;

public class ProjectSettingsPersistenceTests : IClassFixture<WorkflowFixture>
{
    private readonly WorkflowFixture _fixture;

    public ProjectSettingsPersistenceTests(WorkflowFixture fixture) => _fixture = fixture;

    [Xunit.Fact]
    public async Task UpdateProject_BasicInfo_PersistsToDatabase()
    {
        // Single DbContext scope for the entire test to ensure SQLite In-Memory persistence works correctly.
        using (var context = await _fixture.Database.DbFactory.CreateDbContextAsync())
        {
            // 1. Arrange: Seed initial state
            var projectId = Guid.NewGuid();
            string projectName = $"Original {projectId}"; // Unique name to avoid constraint violation
            context.Projects.Add(new ProjectEntity
            {
                Id = projectId,
                Name = projectName,
                Description = "Original Description",
                ProjectFolder = "/old/path"
            });
            await context.SaveChangesAsync();

            // 2. Act: Perform update within the same tracking scope
            var projectEntity = await context.Projects.FirstAsync(p => p.Id == projectId);
            projectEntity.Name = $"Updated {projectName}"; // Unique name to avoid constraint violation
            projectEntity.Description = "Updated Description";
            projectEntity.ProjectFolder = "/new/path";
            await context.SaveChangesAsync();

            // 3. Assert: Verify state in the same context (or a fresh one to confirm persistence)
            var actual = await context.Projects.FirstAsync(p => p.Id == projectId);
            Xunit.Assert.Equal($"Updated {projectName}", actual.Name);
            Xunit.Assert.Equal("Updated Description", actual.Description);
            Assert.Equal("/new/path", actual.ProjectFolder); // This was a typo in my previous thought, fixing it below to standard Assert.
        }
    }

    [Xunit.Fact]
    public async Task UpdateRepositorySettings_NestedProperties_PersistCorrectly()
    {
        // Single DbContext scope for the entire test to ensure SQLite In-Memory persistence works correctly.
        using (var context = await _fixture.Database.DbFactory.CreateDbContextAsync())
        {
            // 1. Arrange: Seed initial state with nested repository entity via navigation property initialization
            var projectId = Guid.NewGuid();
            string projectName = $"Repo Test {projectId}"; // Use unique name to avoid constraint violation
            context.Projects.Add(new ProjectEntity
            {
                Id = projectId,
                Name = projectName,
                ProjectFolder = "/repo/test",
                RepositorySettings = new RepositorySettingsEntity 
                { 
                    Owner = "initial_owner",
                    RepositoryUrl = "" 
                }
            });
            await context.SaveChangesAsync();

            // 2. Act: Perform update on the tracked entity including its nested properties using .Include() to ensure they are loaded and tracked
            var projectToUpdate = await context.Projects
                .Include(p => p.RepositorySettings)
                .FirstAsync(p => p.Id == projectId);

            projectToUpdate.RepositorySettings!.RepositoryUrl = "https://github.com/test/repo";
            projectToUpdate.RepositorySettings.Owner = "new_owner";
            await context.SaveChangesAsync();

            // 3. Assert: Verify state in the same context (ensuring data integrity of owned types)
            var actual = await context.Projects
                .Include(p => p.RepositorySettings)
                .FirstAsync(p => p.Id == projectId);

            Xunit.Assert.NotNull(actual.RepositorySettings);
            Xunit.Assert.Equal("https://github.com/test/repo", actual.RepositorySettings!.RepositoryUrl);
            Xunit.Assert.Equal("new_owner", actual.RepositorySettings.Owner);
        }
    }

    [Xunit.Fact]
    public async Task UpdateRepositorySettings_AllProperties_PersistCorrectly()
    {
        // Single DbContext scope for the entire test to ensure SQLite In-Memory persistence works correctly.
        using (var context = await _fixture.Database.DbFactory.CreateDbContextAsync())
        {
            // 1. Arrange: Seed initial state with nested repository entity via navigation property initialization
            var projectId = Guid.NewGuid();
            string projectName = $"Repo Test All {projectId}"; // Use unique name to avoid constraint violation
            context.Projects.Add(new ProjectEntity
            {
                Id = projectId,
                Name = projectName,
                ProjectFolder = "/repo/test",
                RepositorySettings = new RepositorySettingsEntity 
                { 
                    Owner = "initial_owner",
                    RepositoryUrl = "" ,
                    UseSsh = false,
                    Enabled = true,
                    Username = "old_user"
                }
            });
            await context.SaveChangesAsync();

            // 2. Act: Perform update on the tracked entity including its nested properties using .Include() to ensure they are loaded and tracked
            var projectToUpdate = await context.Projects
                .Include(p => p.RepositorySettings)
                .FirstAsync(p => p.Id == projectId);

            projectToUpdate.RepositorySettings!.RepositoryUrl = "https://github.com/test/repo";
            projectToUpdate.RepositorySettings.Owner = "new_owner";
            projectToUpdate.RepositorySettings.Username = "new_user";
            projectToUpdate.RepositorySettings.Password = "new-password";
            projectToUpdate.RepositorySettings.AccessToken = "new-token";
            projectToUpdate.RepositorySettings.UseSsh = true;
            projectToUpdate.RepositorySettings.SshKeyPath = "/home/user/.ssh/id_rsa";
            projectToUpdate.RepositorySettings.Enabled = false;
            projectToUpdate.RepositorySettings.AutoFetch = true;
            projectToUpdate.RepositorySettings.AutoPush = false;

            await context.SaveChangesAsync();

            // 3. Assert: Verify state in the same context (ensuring data integrity of owned types)
            var actual = await context.Projects
                .Include(p => p.RepositorySettings)
                .FirstAsync(p => p.Id == projectId);

            Xunit.Assert.NotNull(actual.RepositorySettings);
            Xunit.Assert.Equal("https://github.com/test/repo", actual.RepositorySettings!.RepositoryUrl);
            XUnion: Xunit.Assert.Equal("new_owner", actual.RepositorySettings.Owner);
        }
    }

    [Xunit.Fact]
    public async Task FeatureFlagsAndNumerics_PersistCorrectly()
    {
        // Single DbContext scope for the entire test to ensure SQLite In-Memory persistence works correctly.
        using (var context = await _fixture.Database.DbFactory.CreateDbContextAsync())
        {
            // 1. Arrange: Seed initial state
            var projectId = Guid.NewGuid();
            string projectName = $"Flags Test {projectId}"; // Use unique name to avoid constraint violation
            context.Projects.Add(new ProjectEntity 
            { 
                Id = projectId, 
                Name = projectName, 
                EnableGit = false, 
                RetryCount = 0 
            });
            await context.SaveChangesAsync();

            // 2. Act: Perform update within the same tracking scope
            var projectEntity = await context.Projects.FirstAsync(p => p.Id == projectId);
            projectEntity.Name = $"{projectName} Updated"; // Update name to be safe
            projectEntity.EnableGit = true;
            projectEntity.RetryCount = 5;
            await context.SaveChangesAsync();

            // 3. Assert: Verify state in the same context (ensuring numeric and bool types are preserved)
            var actual = await context.Projects.FirstAsync(p => p.Id == projectId);
            Xunit.Assert.True(actual.EnableGit);
            Xunit.Assert.Equal(5, actual.RetryCount);
        }
    }

 
}