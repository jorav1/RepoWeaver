using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IIssueService
{
    Task<List<IssueModel>> GetIssuesAsync(Guid projectId);

    Task<List<IssueModel>> GetIssuesAsync(IEnumerable<Guid> sourceIds, Guid projectId);

    Task PostCommentToRepoAfterCommitAsync(string issueId, string comment, Guid projectId);

    Task SaveIssueAsync(IssueModel issue);

    /// <summary>
    /// Updates only the workflow status of an existing issue (no other fields touched).
    /// </summary>
    Task UpdateIssueStatusAsync(Guid projectId, string remoteIssueId, WorkflowStatus status);

    /// <summary>
    /// Deletes a locally tracked issue (and its context rows) from the database.
    /// </summary>
    Task DeleteIssueAsync(Guid projectId, string remoteIssueId);

    /// <summary>
    /// Loads the issue configuration for a project with its sources and filters.
    /// </summary>
    Task<IssueConfigurationEntity?> GetIssueConfigurationAsync(Guid projectId);

    /// <summary>Fetches issues from one source (Gitea results are saved to local DB).</summary>
    Task<List<IssueModel>> FetchFromSourceAsync(IssueSourceEntity source, IssueConfigurationEntity config);

    Task ProcessLocalContextAsync(Guid issueId, ProjectModel project);
}