---
type: component
status: current
tags: [architecture]
aliases: []
---

# Git Service

## Purpose

Provides a clean abstraction over LibGit2Sharp for all repository operations — branch management, checkout, commit creation, and merging into main after an issue is completed. The rest of the system never touches git directly; `GitWorkflowService` sits on top and adds per-project gating (`EnableGit`) plus workflow context bookkeeping (branch name + base/commit SHAs).

## Responsibilities

* Create new feature/issue branch from current HEAD
* Checkout target branch for agent operations
* Create feature branches named `feature/{issue-title}` and record their base SHA on the workflow context
* Commit work-in-progress with caller-supplied issue-scoped messages (`Implementation of issue ...`, `Documentation updates for issue ...`)
* Merge the completed ticket back into hard-coded `main`; all operations are no-ops when project Git is disabled
* Track repository state through RepositorySettingsEntity (path, remote URL, default branch)

## Dependencies

* [[Database/DbContext]] — loads and updates repository settings (path, remote URL, default branch) from SQLite via `RepositorySettingsEntity`
* A local working tree only: no remotes, no push/pull/fetch

## Important Classes / Interfaces

* `IRepositoryService` — the public contract (`CreateBranchAsync`, `CheckoutBranchAsync`, `CommitAsync`, `MergeAsync`, …) consumed by views and workflow services
* `GitBranchModel` / `WorkflowContext.CommitSha` — per-run branch state recorded after checkout/commit

## Limitations

* No rebase or remote management — only local working-tree operations, and merge always targets `main`
* Assumes one repo per project path; a corrupted/locked tree has no fallback (LibGit2Sharp ships its native binding with the package)

## Related

* [[Services/Git Workflow Service]] — thin wrapper that gates these ops per project and records SHAs on `WorkflowContext`.
* [[Services/Repository Service]]
