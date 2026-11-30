using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IPullRequestService
{
    /// <summary>
    /// Pushes the batch branch and opens the pull request that lists the completed issues.
    /// When an open PR already carries the branch (a prior partial run) its issue list is refreshed instead of opening a duplicate.
    /// A no-op outcome when nothing completed — no push, no HTTP.
    /// </summary>
    Task<PullRequestOutcome> FinalizeBatchAsync(ProjectModel project, string batchBranch, IReadOnlyList<IssueModel> completedIssues, CancellationToken ct);
}
