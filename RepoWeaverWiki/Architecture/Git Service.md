---
type: component
status: current
tags: [architecture]
aliases: []
---

# Git Service

## Purpose

Provides a clean abstraction over LibGit2Sharp for all repository operations — branch management, checkout, commit creation, merging into the project's default branch after an issue is completed, and remote operations (ensure/re-point `origin`, fetch + fast-forward sync, push). The rest of the system never touches git directly; `GitWorkflowService` sits on top and adds per-project gating (`EnableGit`) plus workflow context bookkeeping (branch name + base/commit SHAs).

## Responsibilities

* Create new feature/issue branch from current HEAD
* Checkout target branch for agent operations
* Create feature branches named `{BranchPrefix}/{sanitized issue title}` (prefix from `RepositorySettings.BranchPrefix`, default `ai/`; title sanitized to `[A-Za-z0-9._-]`, collapsed, trimmed, capped at 100 chars) and record their base SHA on the workflow context
* Commit work-in-progress with caller-supplied issue-scoped messages (`Implementation of issue ...`, `Documentation updates for issue ...`)
* Merge the completed ticket back into the configured default branch (`RepositorySettings.DefaultBranch`, falling back to `main`); all operations are no-ops when project Git is disabled
* Track repository state through `RepositorySettings` carried on `ProjectModel` (path, remote URL, default branch, branch prefix) — the service itself is stateless

## Dependencies

* `ProjectModel.RepositorySettings` — repository path, remote URL, default branch and branch prefix are read per call; the service holds no state and opens the repository fresh for each operation
* LibGit2Sharp — native git bindings shipped with the package

## Important Classes / Interfaces

* `IRepositoryService` — the public contract (`CreateBranchAsync`, `CheckoutOrCreateBranchAsync`, `CheckoutBranchAsync`, `CommitAsync`, `MergeAsync`, `EnsureRemoteAsync`, `SyncDefaultBranchAsync`, `PushAsync`, `CleanWorkingTreeAsync`, …) consumed by views and workflow services
* `RemoteSyncOutcome` — result of `SyncDefaultBranchAsync`: up-to-date, fast-forwarded, local-ahead, or diverged (diverged fails the run rather than merging histories)
* `GitBranchModel` / `WorkflowContext.CommitSha` — per-run branch state recorded after checkout/commit

## Limitations

* No rebase; remote support is limited to ensure/sync/push of the default branch — RepoWeaver never force-pushes and a rejected (non-fast-forward) push throws
* Assumes one repo per project path; a corrupted/locked tree has no fallback (LibGit2Sharp ships its native binding with the package)

## Related

* [[Services/Git Workflow Service]] — thin wrapper that gates these ops per project and records SHAs on `WorkflowContext`.
* [[Services/Repository Service]]
