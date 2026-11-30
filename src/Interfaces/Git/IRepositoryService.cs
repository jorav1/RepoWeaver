using System.Collections.Generic;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IRepositoryService
{
    Task<string> GetCurrentBranchAsync(ProjectModel project);

    Task<List<GitBranchModel>> GetBranchesAsync(ProjectModel project);

    Task CreateBranchAsync(string branchName, ProjectModel project);

    /// <summary>
    /// Checks out the branch if it already exists (e.g. a retried failed/cancelled issue),
    /// otherwise creates it first. Returns the head commit sha.
    /// </summary>
    Task<string> CheckoutOrCreateBranchAsync(string branchName, ProjectModel project);

    Task<string> CheckoutBranchAsync(string branchName, ProjectModel project);

    Task<string> CommitAsync(string message, ProjectModel project);

    Task MergeAsync(string sourceBranch, ProjectModel project);

    /// <summary>
    /// Ensures an "origin" remote exists pointing at the configured RepositoryUrl
    /// (created when missing, re-pointed when the URL changed).
    /// </summary>
    Task EnsureRemoteAsync(ProjectModel project);

    /// <summary>
    /// Fetches origin and reconciles the local default branch: checks it out, fast-forwards it
    /// when strictly behind, and reports divergence instead of merging histories together.
    /// </summary>
    Task<RemoteSyncOutcome> SyncDefaultBranchAsync(ProjectModel project);

    /// <summary>
    /// Pushes the given local branch to origin under the same name. A rejected
    /// (non-fast-forward) push throws — RepoWeaver never force-pushes.
    /// </summary>
    Task PushAsync(string branchName, ProjectModel project);

    Task<string> GetCurrentShaAsync(ProjectModel project);

    Task<bool> BuildWorkingTreeCleanAsync(ProjectModel project);

    /// <summary>
    /// Discards uncommitted local changes (hard reset + removal of untracked files) so a crashed or interrupted run cannot wedge the next one.
    /// </summary>
    Task CleanWorkingTreeAsync(ProjectModel project);
}
