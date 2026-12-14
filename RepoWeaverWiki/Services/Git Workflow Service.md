---
type: component
status: current
tags:
  - component
  - service
aliases: []
---
# Git Workflow Service

The `GitWorkflowService` automates standard Git operations as part of an agent's workflow. It ensures that changes are made on dedicated branches and that merges are performed only when appropriate.

## Responsibilities

- **Branch Management**: Automatically creates feature branches for issues named `{BranchPrefix}/{sanitized issue title}` (prefix from `RepositorySettings.BranchPrefix`, default `ai/`; empty prefix falls back to legacy `feature/`). In pull-request mode the whole session instead shares one batch branch (`{prefix}/batch-{timestamp}`) and the local merge is skipped.
- **Commit Management**: Performs commits to the current branch to persist changes made by agents.
- **Merge Management**: Merges feature branches back into the configured default branch (`RepositorySettings.DefaultBranch`, fallback `main`) when the workflow requires it — skipped in pull-request mode, where delivery happens via the batch-branch PR.
- **Git State Management**: Updates the `WorkflowContext` with information about the current branch and original SHA to ensure traceability.

## Key Methods

All three are no-ops unless `Project.EnableGit` is on:

- `CreateFeatureBranchAsync(WorkflowContext, CancellationToken)`: with *Auto-fetch* on, first ensures an `origin` remote and reconciles the local default branch (fast-forward when behind, fail the run when diverged); then checks out or creates `{BranchPrefix}/{SanitizeBranchName(issue title)}` — or the session's `BatchBranch` in pull-request mode. `SanitizeBranchName` maps the title onto a safe git ref segment: only `[A-Za-z0-9._-]` survive (everything else becomes `-`), runs collapse, leading/trailing separators are trimmed, and length is capped at 100 (empty result → `issue`). An existing branch from a prior failed/cancelled run is reused via `CheckoutOrCreateBranchAsync` rather than duplicated. Records the pre-change SHA as `OriginalSha`.
- `CommitChangesAsync(WorkflowContext, string message, CancellationToken)`: commits current worktree state; stores returned SHA in `context.CommitSha`.
- `MergeToMainAsync(WorkflowContext, CancellationToken)`: checks out the configured default branch (`RepositorySettings.DefaultBranch`, fallback `main`), merges the feature branch into it, and — with *Auto-push* on — pushes the merged branch to origin (a rejected push fails the run). Skipped in pull-request mode.

## Dependencies

- `IRepositoryService`: Provides the underlying Git operations (create branch, checkout, commit, merge).

## Related

- [[Services/Workflow Service]]
- [[Services/Project Service]]
