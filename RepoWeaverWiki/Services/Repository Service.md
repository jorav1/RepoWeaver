---
type: component
status: current
tags:
  - component
  - service
aliases: []
---
# Repository Service

The `RepositoryService` provides a high-level abstraction for interacting with Git repositories. It uses `LibGit2Sharp` to perform essential repository operations such as managing branches, committing changes, and merging branches.

## Responsibilities

- **Branch Management**: Creates new branches, retrieves current branch names, and lists available branches.
- **Repository Inspection**: Checks the status of the working tree (e.g., if it is "dirty").
- **Git Operations**: Handles branching, checking out branches, committing staged changes, and performing merges.
- **Signature Management**: Provides default commit signatures if none are configured in the repository.

## Key Methods

- `GetBranchesAsync(ProjectModel project)`: Retrieves a list of all branches in the project's repository.
- `GetCurrentBranchAsync(ProjectModel project)`: Gets the name of the current active branch.
- `CreateBranchAsync(string branchName, ProjectModel project)`: Creates a new branch.
- `CheckoutBranchAsync(string branchName, ProjectModel project)`: Switches to the specified branch and returns the current tip SHA.
- `CheckoutOrCreateBranchAsync(string branchName, ProjectModel project)`: Switches to the branch, creating it from the current HEAD when absent — the path [[Services/Git Workflow Service]] uses for feature branches so a re-run after a failed/cancelled attempt reuses the existing branch instead of creating a second.
- `CommitAsync(string message, ProjectModel project)`: Stages all changes (`Commands.Stage(repo, "*")`) and commits; a no-op when the tree is clean — always returns the tip SHA.
- `GetCurrentShaAsync(ProjectModel project)` / `BuildWorkingTreeCleanAsync(ProjectModel project)`: HEAD tip lookup + working-tree cleanliness check.
- `CleanWorkingTreeAsync(ProjectModel project)`: Discards uncommitted local changes (hard reset + removal of untracked files) so a crashed or interrupted run cannot wedge the next one.
- `MergeAsync(string sourceBranch, ProjectModel project)`: Merges the specified branch into the current branch.
- `EnsureRemoteAsync(ProjectModel project)`: Makes sure an `origin` remote points at the configured repository URL — created when missing, re-pointed (remove + add, since LibGit2Sharp remotes are read-only) when the URL changed.
- `SyncDefaultBranchAsync(ProjectModel project)`: Fetches origin and reconciles the local default branch — checks it out first so a fast-forward can never land on a feature branch, fast-forwards when strictly behind, and reports `Diverged` instead of merging histories together. Returns a `RemoteSyncOutcome`; the workflow layer turns divergence into a failed run.
- `PushAsync(string branchName, ProjectModel project)`: Pushes a branch to origin under the same name; a rejected non-fast-forward push throws — RepoWeaver never force-pushes.
- `BuildCredentialsProvider(RepositorySettingsModel?)` (static): Pure credential factory — access token wins over password, SSH falls back to the machine's default ssh keys/agent (this LibGit2Sharp build has no per-operation key API), anonymous when neither is set.
- Commit identity: uses repo-configured signature, falling back to "RepoWeaver <repoweaver@local>".

## Dependencies

- `LibGit2Sharp`: The underlying Git implementation library.

## Related

- [[Services/Git Workflow Service]]
- [[Services/Project Service]]
