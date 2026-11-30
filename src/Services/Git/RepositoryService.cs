using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LibGit2Sharp;
using LibGit2Sharp.Handlers;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

public sealed class RepositoryService : IRepositoryService
{
    public Task<bool> BuildWorkingTreeCleanAsync(ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);

        var status = repo.RetrieveStatus();

        return Task.FromResult(!status.IsDirty);
    }
    public Task CleanWorkingTreeAsync(ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);
        // Hard reset drops staged/unstaged edits; the clean pass removes untracked files a crashed run left behind. Ignored files are kept.
        repo.Reset(ResetMode.Hard);
        foreach (var entry in repo.RetrieveStatus().Untracked)
        {
            var path = Path.Combine(repo.Info.WorkingDirectory, entry.FilePath);
            if (File.Exists(path)) File.Delete(path);
            else if (Directory.Exists(path)) Directory.Delete(path, true);
        }
        return Task.CompletedTask;
    }


    public Task<List<GitBranchModel>> GetBranchesAsync(ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);

        var branches = repo
            .Branches.Select(x => new GitBranchModel
            {
                Name = x.FriendlyName,
                IsCurrent = x.IsCurrentRepositoryHead,
                IsRemote = x.IsRemote,
                // IsTracking = x.IsTracking
            })
            .OrderByDescending(x => x.IsCurrent)
            .ThenBy(x => x.Name)
            .ToList();

        return Task.FromResult(branches);
    }

    public Task<string> GetCurrentBranchAsync(ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);

        return Task.FromResult(repo.Head.FriendlyName);
    }

    public Task CreateBranchAsync(string branchName, ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);

        if (repo.Branches.Any(x => x.FriendlyName == branchName))
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError($"Branch '{branchName}' already exists.");
            throw new InvalidOperationException($"Branch '{branchName}' already exists.");
        }

         repo.CreateBranch(branchName);
        
        return Task.CompletedTask;
    }

    public Task<string> CheckoutOrCreateBranchAsync(string branchName, ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);

        // Reuse an existing branch (e.g. a retried failed/cancelled issue) instead of creating a second one.
        if (!repo.Branches.Any(x => x.FriendlyName == branchName))
            repo.CreateBranch(branchName);

        Commands.Checkout(repo, repo.Branches[branchName]);

        return Task.FromResult(repo.Head.Tip.Sha);
    }

    public Task<string> CheckoutBranchAsync(string branchName, ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);

        var branch = repo.Branches[branchName];

        if (branch == null)
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError($"Branch '{branchName}' not found.");
            throw new InvalidOperationException($"Branch '{branchName}' not found.");
        }

        Commands.Checkout(repo, branch);

        return Task.FromResult(repo.Head.Tip.Sha);
    }

    public async Task<string> CommitAsync(string message, ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);

        Commands.Stage(repo, "*");

        var status = repo.RetrieveStatus();

        if (!status.IsDirty)
            return await Task.FromResult(repo.Head.Tip.Sha);

        var signature = GetSignature(repo);

        repo.Commit(message, signature, signature);

        return await Task.FromResult(repo.Head.Tip.Sha);
    }

    public Task<string> GetCurrentShaAsync(ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);

        return Task.FromResult(repo.Head!.Tip.Sha);
    }

    public Task MergeAsync(string sourceBranch, ProjectModel project)
    {
        using var repo = OpenRepository(project.ProjectFolder);

        var branch = repo.Branches[sourceBranch];

        if (branch == null)
            throw new InvalidOperationException($"Branch '{sourceBranch}' not found.");

        var signature = GetSignature(repo);

        var result = repo.Merge(branch, signature);

        switch (result.Status)
        {
            case MergeStatus.UpToDate:
            case MergeStatus.FastForward:
            case MergeStatus.NonFastForward:
                return Task.CompletedTask;

            case MergeStatus.Conflicts:
                RepoWeaver.Services.ErrorService.Instance.ReportError("Merge conflicts detected.");
                throw new InvalidOperationException("Merge conflicts detected.");

            default:
                RepoWeaver.Services.ErrorService.Instance.ReportError($"Unexpected merge status: {result.Status}");
                throw new InvalidOperationException($"Unexpected merge status: {result.Status}");
        }
    }

    public async Task EnsureRemoteAsync(ProjectModel project)
    {
        var settings = project.RepositorySettings;
        if (settings is null || string.IsNullOrWhiteSpace(settings.RepositoryUrl))
            throw new InvalidOperationException("No repository URL configured for remote sync.");

        await Task.Run(() =>
        {
            using var repo = OpenRepository(project.ProjectFolder);
            EnsureRemote(repo, settings.RepositoryUrl.Trim());
        });
    }

    public async Task<RemoteSyncOutcome> SyncDefaultBranchAsync(ProjectModel project)
    {
        var settings = project.RepositorySettings;
        if (settings is null || string.IsNullOrWhiteSpace(settings.RepositoryUrl))
            throw new InvalidOperationException("No repository URL configured for remote sync.");
        var defaultBranch = string.IsNullOrWhiteSpace(settings.DefaultBranch) ? "main" : settings.DefaultBranch.Trim();

        return await Task.Run(() =>
        {
            using var repo = OpenRepository(project.ProjectFolder);
            EnsureRemote(repo, settings.RepositoryUrl.Trim());
            repo.Network.Fetch("origin", new[] { "+refs/heads/*:refs/remotes/origin/*" },
                new FetchOptions { CredentialsProvider = BuildCredentialsProvider(settings) });

            if (!repo.Branches.Any(b => b.FriendlyName == defaultBranch))
                throw new InvalidOperationException($"Local branch '{defaultBranch}' not found — cannot sync.");
            var remoteRef = repo.Branches.FirstOrDefault(b => b.FriendlyName == "origin/" + defaultBranch);
            if (remoteRef is null)
                throw new InvalidOperationException($"Remote 'origin' has no '{defaultBranch}' branch.");

            // Reconcile from the default branch itself so a fast-forward can never land on a feature branch.
            if (repo.Head.FriendlyName != defaultBranch)
            {
                try
                {
                    Commands.Checkout(repo, defaultBranch);
                }
                catch (LibGit2Sharp.CheckoutConflictException) when (!BuildWorkingTreeCleanAsync(project).Result)
                {
                    // A crashed run left uncommitted edits that block the checkout — recovery path: discard them and retry once.
                    CleanWorkingTreeAsync(project).GetAwaiter().GetResult();
                    Commands.Checkout(repo, defaultBranch);
                }
            }

            var divergence = repo.ObjectDatabase.CalculateHistoryDivergence(
                repo.Branches[defaultBranch].Tip, remoteRef.Tip);

            if (divergence.BehindBy > 0 && divergence.AheadBy == 0)
            {
                var result = repo.Merge(remoteRef, new Signature("RepoWeaver", "repoweaver@local", DateTimeOffset.Now));
                return result.Status == MergeStatus.FastForward ? RemoteSyncOutcome.FastForwarded : RemoteSyncOutcome.UpToDate;
            }
            if (divergence.AheadBy > 0 && divergence.BehindBy == 0) return RemoteSyncOutcome.LocalAhead;
            if (divergence.AheadBy == 0 && divergence.BehindBy == 0) return RemoteSyncOutcome.UpToDate;
            return RemoteSyncOutcome.Diverged;
        });
    }

    public async Task PushAsync(string branchName, ProjectModel project)
    {
        var settings = project.RepositorySettings;
        if (settings is null || string.IsNullOrWhiteSpace(settings.RepositoryUrl))
            throw new InvalidOperationException("No repository URL configured for push.");

        await Task.Run(() =>
        {
            using var repo = OpenRepository(project.ProjectFolder);
            EnsureRemote(repo, settings.RepositoryUrl.Trim());
            try
            {
                repo.Network.Push(repo.Network.Remotes["origin"],
                    $"refs/heads/{branchName}:refs/heads/{branchName}",
                    new PushOptions { CredentialsProvider = BuildCredentialsProvider(settings) });
            }
            catch (NonFastForwardException ex)
            {
                ErrorService.Instance.ReportError("Push rejected — the remote branch contains commits that are not present locally. Fetch and merge them, then re-run.", ex);
                throw new InvalidOperationException($"Push of '{branchName}' rejected: the remote contains commits not present locally.", ex);
            }
        });
    }

    private Repository OpenRepository(string path)
    {
        return new Repository(path);
    }

    private static Signature GetSignature(Repository repo)
    {
        if (repo.Config.BuildSignature(DateTimeOffset.Now) is Signature signature)
            return signature;

        return new Signature("RepoWeaver", "repoweaver@local", DateTimeOffset.UtcNow); // Using UtcNow for consistency if needed, but let's stick to the existing one in code: DateTimeOffset.Now
    }
    /// <summary>
    /// Builds the credential handler for a fetch/push from stored repository settings.
    /// Returns null when no explicit credentials apply (anonymous https or system ssh).
    /// </summary>
    public static CredentialsHandler? BuildCredentialsProvider(RepositorySettingsModel? settings)
    {
        if (settings is null) return null;
        if (settings.UseSsh)
            // shortcut: this LibGit2Sharp build has no per-operation ssh key API — the machine's
            // default ssh keys/agent are used and SshKeyPath is not honored. Upgrade if a
            // key-path transport surfaces in LibGit2Sharp.
            return null;
        var secret = !string.IsNullOrWhiteSpace(settings.AccessToken) ? settings.AccessToken : settings.Password;
        if (string.IsNullOrWhiteSpace(secret)) return null;
        return (_, _, _) => new UsernamePasswordCredentials { Username = settings.Username ?? "", Password = secret };
    }

    private static void EnsureRemote(Repository repo, string url)
    {
        const string name = "origin";
        if (repo.Network.Remotes.Any(r => r.Name == name))
        {
            if (repo.Network.Remotes[name].Url != url)
            {
                repo.Network.Remotes.Remove(name);
                repo.Network.Remotes.Add(name, url);
            }
        }
        else
        {
            repo.Network.Remotes.Add(name, url);
        }
    }
}
