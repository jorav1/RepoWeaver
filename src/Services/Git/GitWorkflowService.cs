using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LibGit2Sharp;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;

namespace RepoWeaver.Services;

public class GitWorkflowService : IGitWorkflowService
{
    private readonly IRepositoryService _gitService;

    public GitWorkflowService(IRepositoryService gitService)
    {
        _gitService = gitService ?? throw new ArgumentNullException(nameof(gitService));
    }

    public async Task CreateFeatureBranchAsync(WorkflowContext context, CancellationToken ct)
    {
        if (!context.Project.EnableGit) return;
        var settings = context.Project.RepositorySettings;
        if (settings is { Enabled: true, AutoFetch: true } && !string.IsNullOrWhiteSpace(settings.RepositoryUrl))
        {
            RemoteSyncOutcome outcome;
            try
            {
                await _gitService.EnsureRemoteAsync(context.Project);
                outcome = await _gitService.SyncDefaultBranchAsync(context.Project);
            }
            catch (Exception ex)
            {
                ErrorService.Instance.ReportError($"Remote sync failed for '{settings.RepositoryUrl}'", ex);
                throw new InvalidOperationException($"Remote sync failed: {ex.Message}", ex);
            }
            if (outcome == RemoteSyncOutcome.Diverged)
                throw new InvalidOperationException($"Local '{settings.DefaultBranch}' has diverged from origin/{settings.DefaultBranch} — resolve manually, then re-run.");
            context.EmitProgress(WorkflowStage.CreatingBranch, outcome switch
            {
                RemoteSyncOutcome.FastForwarded => $"Fetched origin — local {settings.DefaultBranch} fast-forwarded to the remote tip.",
                RemoteSyncOutcome.LocalAhead => $"Fetched origin — local {settings.DefaultBranch} is ahead; it will be pushed after the merge.",
                _ => "Fetched origin — local branch already up to date.",
            });
        }


        // Pull-request mode: the whole session shares one batch branch — every issue commits onto it, the PR opens when the session ends.
        var branchName = context.BatchBranch;
        if (branchName is null)
        {
            var prefix = context.Project.RepositorySettings?.BranchPrefix;   // empty → legacy "feature" naming
            prefix = string.IsNullOrWhiteSpace(prefix) ? "feature" : prefix.TrimEnd('/');
            branchName = $"{prefix}/{SanitizeBranchName(context.Issue.Title)}";
        }

        // Reuse the existing feature branch if a prior (failed/cancelled) run already created it — switch to it, don't create a second.
        context.OriginalSha = await _gitService.CheckoutOrCreateBranchAsync(branchName, context.Project);

        context.Branch = branchName;
    }

    /// <summary>
    /// Maps an issue title onto a safe git ref segment: only [A-Za-z0-9._-] survive (everything else becomes '-'),
    /// runs collapse, leading/trailing separators are trimmed, length is capped at 100. Raw titles with ':', '?', '[',
    /// '~' or '/' would otherwise produce invalid or nested refs.
    /// </summary>
    public static string SanitizeBranchName(string title)
    {
        var cleaned = new string(title.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '-').ToArray());
        while (cleaned.Contains("--") || cleaned.Contains("..")) cleaned = cleaned.Replace("--", "-").Replace("..", ".");
        cleaned = cleaned.Trim('-', '.', '_');
        if (cleaned.Length > 100) cleaned = cleaned[..100].TrimEnd('-', '.', '_');
        return cleaned.Length == 0 ? "issue" : cleaned;
    }

    public async Task CommitChangesAsync(WorkflowContext context, string message, CancellationToken ct)
    {
        if (!context.Project.EnableGit || string.IsNullOrEmpty(context.Branch)) return;
        var sha = await _gitService.CommitAsync(message, context.Project);
        context.CommitSha = sha;
    }

    public async Task MergeToMainAsync(WorkflowContext context, CancellationToken ct)
    {
        if (!context.Project.EnableGit || string.IsNullOrEmpty(context.Branch)) return;
        if (context.BatchBranch != null)   // pull-request mode: no local merge — the PR is the delivery gate, opened when the session completes
        {
            context.EmitProgress(WorkflowStage.Merging, $"Pull-request mode — skipping local merge; the pull request opens when the session completes.");
            return;
        }

        var repoPath = context.Project.ProjectFolder;
        // We need to checkout main before merging feature into it
        var mainBranch = context.Project.RepositorySettings?.DefaultBranch;   // empty → legacy "main" merge target
        await _gitService.CheckoutBranchAsync(string.IsNullOrWhiteSpace(mainBranch) ? "main" : mainBranch, context.Project);

        // Merge the feature branch into main
        await _gitService.MergeAsync(context.Branch, context.Project);
        var settings = context.Project.RepositorySettings;
        if (settings is { Enabled: true, AutoPush: true } && !string.IsNullOrWhiteSpace(settings.RepositoryUrl))
        {
            try
            {
                await _gitService.PushAsync(string.IsNullOrWhiteSpace(mainBranch) ? "main" : mainBranch, context.Project);
                context.EmitProgress(WorkflowStage.Merging, $"Pushed {mainBranch} to origin.");
            }
            catch (Exception ex)
            {
                ErrorService.Instance.ReportError($"Push of '{mainBranch}' failed", ex);
                throw new InvalidOperationException($"Merge succeeded but push failed: {ex.Message}", ex);
            }
        }
    }
}