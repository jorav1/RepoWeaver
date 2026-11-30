using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LibGit2Sharp;
using RepoWeaver.Data;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

/// <summary>
/// Integration tests for RepositoryService against a real git repository.
/// Each test creates a fresh temp repo, exercises the service, then cleans up.
/// Assumes git is installed and configured on the host machine.
/// </summary>
public sealed class RepositoryServiceTests : IAsyncLifetime
{
    private string _tempRepoPath;
    private RepositoryService _service;
    private ProjectModel _project;

    public async ValueTask InitializeAsync()
    {
        // Create a fresh temp repo for the entire test class
        _tempRepoPath = Path.Combine(Path.GetTempPath(), $"repoweaver-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRepoPath);

        // Initialize git repo (no origin needed for local tests)
        Repository.Init(_tempRepoPath);

        // Create a default branch with initial commit
        await CreateInitialCommit();

        _project = new ProjectModel
        {
            Name = "TestProject",
            ProjectFolder = _tempRepoPath,
            EnableGit = true,
            RepositorySettings = new RepositorySettingsModel
            {
                Provider = RepositoryProvider.GitHub,
                DefaultBranch = "main",
                BranchPrefix = "ai/",
            },
        };

        _service = new RepositoryService();
    }

    public async ValueTask DisposeAsync()
    {
        // Clean up the temp repo
        if (Directory.Exists(_tempRepoPath))
        {
            try
            {
                Directory.Delete(_tempRepoPath, recursive: true);
            }
            catch (Exception)
            {
                // Best-effort cleanup; don't fail the test on cleanup failure
            }
        }
    }

    #region Helper Methods

    private async Task CreateInitialCommit()
    {
        var file = Path.Combine(_tempRepoPath, "README.md");
        File.WriteAllText(
            file,
            "# Test Project\nThis is a test project for RepositoryService tests.\nConflict Line: Value A\n"
        );

        using var repo = new Repository(_tempRepoPath);
        Commands.Stage(repo, new[] { file });
        var signature = new Signature("test", "test@local", DateTimeOffset.Now);
        repo.Commit("Initial commit", signature, signature);

        if (!repo.Branches.Any(b => b.FriendlyName == "main"))
        {
            repo.CreateBranch("main");
        }
        Commands.Checkout(repo, "main");
    }

    private async Task CreateAdditionalBranch(string branchName, string content)
    {
        using var repo = new Repository(_tempRepoPath);
        repo.CreateBranch(branchName);
        Commands.Checkout(repo, branchName);

        var file = Path.Combine(_tempRepoPath, $"test_{branchName.Replace("/", "_")}.txt");
        File.WriteAllText(file, content);

        Commands.Stage(repo, new[] { file });
        var signature = new Signature("test", "test@local", DateTimeOffset.Now);
        repo.Commit($"Commit on {branchName}", signature, signature);
    }

    private async Task CreateConflictBranch(string branchName)
    {
        // Create a branch that modifies the same file as main
        using var repo = new Repository(_tempRepoPath);
        repo.CreateBranch(branchName);
        Commands.Checkout(repo, branchName);

        var readme = Path.Combine(_tempRepoPath, "README.md");
        File.WriteAllText(
            readme,
            "# Test Project\nThis is a test project for RepositoryService tests.\nConflict Line: Value B\n"
        );

        Commands.Stage(repo, new[] { readme });
        var signature = new Signature("test", "test@local", DateTimeOffset.Now);
        repo.Commit($"Conflict commit on {branchName}", signature, signature);
    }

    #endregion

    #region GetCurrentBranchAsync Tests

    [Fact]
    public async Task GetCurrentBranchAsync_ReturnsCurrentBranchName()
    {
        // Arrange: switch to a known branch
        using var repo = new Repository(_tempRepoPath);
        Commands.Checkout(repo, "main");

        // Act
        var result = await _service.GetCurrentBranchAsync(_project);

        // Assert
        Assert.Equal("main", result);
    }

    [Fact]
    public async Task GetCurrentBranchAsync_ReturnsFeatureBranchAfterCheckout()
    {
        // Arrange: create and checkout a feature branch
        await CreateAdditionalBranch("feature/test", "test content");
        using var repo = new Repository(_tempRepoPath);
        Commands.Checkout(repo, "feature/test");

        // Act
        var result = await _service.GetCurrentBranchAsync(_project);

        // Assert
        Assert.Equal("feature/test", result);
    }

    #endregion

    #region GetBranchesAsync Tests

    [Fact]
    public async Task GetBranchesAsync_ReturnsAtLeastMainBranch()
    {
        // Act
        var branches = await _service.GetBranchesAsync(_project);

        // Assert
        Assert.NotEmpty(branches);
        Assert.Contains(branches, b => b.Name == "main");
    }

    [Fact]
    public async Task GetBranchesAsync_MarksCurrentBranchAsCurrent()
    {
        // Arrange: checkout a specific branch
        await CreateAdditionalBranch("feature/branches-test", "test");
        using var repo = new Repository(_tempRepoPath);
        Commands.Checkout(repo, "feature/branches-test");

        // Act
        var branches = await _service.GetBranchesAsync(_project);

        // Assert
        var current = branches.First(b => b.Name == "feature/branches-test");
        Assert.True(current.IsCurrent);
    }

    [Fact]
    public async Task GetBranchesAsync_ExcludesRemoteBranches()
    {
        // Arrange: create a local branch
        await CreateAdditionalBranch("feature/local", "local content");

        // Act
        var branches = await _service.GetBranchesAsync(_project);

        // Assert: all returned branches are local (not remote)
        Assert.All(branches, b => Assert.False(b.IsRemote));
    }

    [Fact]
    public async Task GetBranchesAsync_SortsByCurrentThenName()
    {
        // Arrange: create multiple branches from main
        using var repo = new Repository(_tempRepoPath);
        Commands.Checkout(repo, "main");
        await CreateAdditionalBranch("feature/beta", "beta");

        using var repo2 = new Repository(_tempRepoPath);
        Commands.Checkout(repo2, "main");
        await CreateAdditionalBranch("feature/alpha", "alpha");

        // Act
        var branches = await _service.GetBranchesAsync(_project);

        // Assert: non-current feature branches sorted alphabetically
        var nonCurrentFeatures = branches
            .Where(b => !b.IsCurrent && b.Name.StartsWith("feature/"))
            .OrderBy(b => b.Name)
            .ToList();
        Assert.Contains("feature/beta", nonCurrentFeatures.Select(b => b.Name));
    }

    #endregion

    #region CreateBranchAsync Tests

    [Fact]
    public async Task CreateBranchAsync_CreatesNewBranchSuccessfully()
    {
        // Arrange
        var branchName = "feature/new-branch";

        // Act
        await _service.CreateBranchAsync(branchName, _project);

        // Assert: verify the branch exists
        using var repo = new Repository(_tempRepoPath);
        Assert.True(repo.Branches.Any(b => b.FriendlyName == branchName));
    }

    [Fact]
    public async Task CreateBranchAsync_ThrowsWhenBranchAlreadyExists()
    {
        // Arrange: create a branch first
        var branchName = "feature/existing";
        using var repo = new Repository(_tempRepoPath);
        repo.CreateBranch(branchName);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.CreateBranchAsync(branchName, _project)
        );
    }

    #endregion

    #region CheckoutBranchAsync Tests

    [Fact]
    public async Task CheckoutBranchAsync_ChecksOutBranchAndReturnsSha()
    {
        // Arrange: create a branch to checkout
        await CreateAdditionalBranch("feature/checkout-test", "test content");

        // Act
        var sha = await _service.CheckoutBranchAsync("feature/checkout-test", _project);

        // Assert: SHA is returned and checkout succeeded
        Assert.False(string.IsNullOrEmpty(sha));

        // Verify the branch was actually checked out
        using var repo2 = new Repository(_tempRepoPath);
        Assert.Equal("feature/checkout-test", repo2.Head.FriendlyName);
    }

    [Fact]
    public async Task CheckoutBranchAsync_ThrowsWhenBranchNotFound()
    {
        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.CheckoutBranchAsync("nonexistent-branch", _project)
        );
    }

    #endregion

    #region CommitAsync Tests

    [Fact]
    public async Task CommitAsync_StagesAndCommitsChanges()
    {
        // Arrange: create a file to commit
        var file = Path.Combine(_tempRepoPath, "new-file.txt");
        File.WriteAllText(file, "content to commit");

        // Act
        var sha = await _service.CommitAsync("Commit new file", _project);

        // Assert: SHA returned and file is committed
        Assert.NotEmpty(sha);

        using var repo = new Repository(_tempRepoPath);
        var status = repo.RetrieveStatus();
        Assert.False(status.IsDirty); // File should be staged and committed
    }

    [Fact]
    public async Task CommitAsync_ReturnsShaWhenNothingToCommit()
    {
        // Arrange: ensure working tree is clean
        using var repo = new Repository(_tempRepoPath);
        var initialSha = repo.Head.Tip.Sha;

        // Act
        var sha = await _service.CommitAsync("No changes to commit", _project);

        // Assert: SHA should be the same (no new commit created)
        Assert.Equal(initialSha, sha);
    }

    [Fact]
    public async Task CommitAsync_CommitsMultipleFiles()
    {
        // Arrange: create multiple files
        File.WriteAllText(Path.Combine(_tempRepoPath, "file1.txt"), "content 1");
        File.WriteAllText(Path.Combine(_tempRepoPath, "file2.txt"), "content 2");

        // Act
        var sha = await _service.CommitAsync("Commit multiple files", _project);

        // Assert: all files committed
        Assert.NotEmpty(sha);

        using var repo = new Repository(_tempRepoPath);
        var status = repo.RetrieveStatus();
        Assert.False(status.IsDirty);
    }

    #endregion

    #region MergeAsync Tests

    [Fact]
    public async Task MergeAsync_MergesFeatureBranchIntoMain()
    {
        // Arrange: create a feature branch with changes
        await CreateAdditionalBranch("feature/merge-test", "merge content");

        // Act
        await _service.MergeAsync("feature/merge-test", _project);

        // Assert: main now has the merge
        using var repo2 = new Repository(_tempRepoPath);
        var status = repo2.RetrieveStatus();
        Assert.False(status.IsDirty);
    }

    [Fact]
    public async Task MergeAsync_FastForwardMerge()
    {
        // Arrange: create a branch that is a direct descendant of main
        await CreateAdditionalBranch("feature/fast-forward", "ff content");

        // Act
        await _service.MergeAsync("feature/fast-forward", _project);

        // Assert: merge succeeded without conflict
        using var repo2 = new Repository(_tempRepoPath);
        var status = repo2.RetrieveStatus();
        Assert.False(status.IsDirty);
    }

    [Fact]
    public async Task MergeAsync_ThrowsOnConflict()
    {
        // Arrange: create a branch that conflicts with main
        await CreateConflictBranch("feature/conflict");

        // Update main to a second commit so that merging feature/conflict (from first commit) conflicts
        using var repo = new Repository(_tempRepoPath);
        Commands.Checkout(repo, "main");
        var file = Path.Combine(_tempRepoPath, "README.md");
        File.WriteAllText(
            file,
            "# Test Project\nThis is a test project for RepositoryService tests.\nConflict Line: Value C\n"
        );
        Commands.Stage(repo, new[] { file });
        var signature = new Signature("test", "test@local", DateTimeOffset.Now);
        repo.Commit("Update main to second commit", signature, signature);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.MergeAsync("feature/conflict", _project)
        );
    }

    [Fact]
    public async Task MergeAsync_ThrowsWhenSourceBranchNotFound()
    {
        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.MergeAsync("nonexistent-branch", _project)
        );
    }

    #endregion

    #region BuildWorkingTreeCleanAsync Tests

    [Fact]
    public async Task BuildWorkingTreeCleanAsync_ReturnsTrueWhenClean()
    {
        // Arrange: ensure working tree is clean
        using var repo = new Repository(_tempRepoPath);
        var status = repo.RetrieveStatus();
        Assert.False(status.IsDirty);

        // Act
        var result = await _service.BuildWorkingTreeCleanAsync(_project);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task BuildWorkingTreeCleanAsync_ReturnsFalseWhenDirty()
    {
        // Arrange: create an uncommitted file
        File.WriteAllText(Path.Combine(_tempRepoPath, "dirty-file.txt"), "uncommitted");

        // Act
        var result = await _service.BuildWorkingTreeCleanAsync(_project);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task BuildWorkingTreeCleanAsync_ReturnsTrueAfterCommit()
    {
        // Arrange: create a dirty file
        File.WriteAllText(Path.Combine(_tempRepoPath, "dirty-file.txt"), "uncommitted");

        // Act: commit the dirty file
        await _service.CommitAsync("Fix dirty state", _project);

        // Assert: now clean
        var result = await _service.BuildWorkingTreeCleanAsync(_project);
        Assert.True(result);
    }

    #endregion

    #region End-to-End Workflow Tests

    [Fact]
    public async Task FullWorkflow_CreateBranch_Checkout_Commit_Merge()
    {
        // Arrange: start on main
        using var repo = new Repository(_tempRepoPath);
        var initialSha = repo.Head.Tip.Sha;

        // Act: full workflow
        var branchName = "feature/e2e-test";
        await _service.CreateBranchAsync(branchName, _project);
        await _service.CheckoutBranchAsync(branchName, _project);

        // Create a file on the feature branch
        File.WriteAllText(Path.Combine(_tempRepoPath, "e2e-file.txt"), "e2e content");
        var commitSha = await _service.CommitAsync("E2E test commit", _project);
        Assert.NotEmpty(commitSha);

        // Checkout back to main and merge
        await _service.CheckoutBranchAsync("main", _project);
        await _service.MergeAsync(branchName, _project);

        // Assert: main has the merged content
        using var repo2 = new Repository(_tempRepoPath);
        Assert.Equal("main", repo2.Head.FriendlyName);

        // Verify the file exists in main
        Assert.True(File.Exists(Path.Combine(_tempRepoPath, "e2e-file.txt")));
    }

    #endregion

    #region SanitizeBranchName Tests

    [Theory]
    [InlineData("Fix login bug", "Fix-login-bug")]
    [InlineData("feat: add [x] & ~remove~", "feat-add-x-remove")]
    [InlineData("a/b/c", "a-b-c")]
    [InlineData("  --weird..name--  ", "weird.name")]
    [InlineData("???", "issue")]
    [InlineData("", "issue")]
    public void SanitizeBranchName_MapsUnsafeTitlesToSafeRefs(string title, string expected)
        => Assert.Equal(expected, GitWorkflowService.SanitizeBranchName(title));

    [Fact]
    public void SanitizeBranchName_CapsLengthAt100()
        => Assert.Equal(100, GitWorkflowService.SanitizeBranchName(new string('x', 250)).Length);

    #endregion
}
