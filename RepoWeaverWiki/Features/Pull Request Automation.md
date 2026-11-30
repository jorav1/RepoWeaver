---
type: feature
status: current
tags:
  - feature
  - git
aliases: []
---

# Pull Request Automation

**Status:** Implemented (Gitea + GitHub; GitLab/Bitbucket/Azure DevOps are extension points).

When a project's repository settings have **Auto Pull Request** enabled, a workflow run delivers its work as a pull request instead of merging locally.

## Why one batch branch per session

The legacy flow cuts a `feature/{issue title}` branch per issue and merges each into the local default branch. That shape breaks for pull requests: N issues would produce N PRs from the same base, and consecutive merges into the same local branch make later PRs conflict with earlier ones. So in pull-request mode the whole session commits onto **one shared branch** (`{prefix}/batch-{timestamp}`, prefix from the project's branch setting) and the local merge step is skipped — the PR is the delivery gate.

## Why partial pull requests

A failed or cancelled issue must not block delivery of the work that did complete. At session end the run re-reads persisted issue statuses and opens a PR carrying only the `Completed` issues. If nothing completed, no PR is created and the work stays on the local batch branch. A later retry that finishes the remaining issues refreshes the same PR instead of opening a second one.

## Why the update-instead-of-create check

The completion path re-runs on every retry, so creating unconditionally would pile up duplicate PRs. The service first queries open PRs for the head branch; if one exists it updates its title and body (the issue list) rather than creating.

## Issue traceability

Every PR body lists each carried issue with a `Closes #N` line (remote issue id when known). Gitea and GitHub auto-close those issues when the PR merges — traceability from ticket to merged code with no extra machinery.

## Behavior boundaries

- **Cancelled runs** never open a PR: an explicit stop keeps its work local on the batch branch.
- **Finalization is best-effort**: a push or API failure reports loudly in the run's progress log but never rewrites issue outcomes — the session's contract is the issue statuses, not the PR.
- **Authentication** follows the same precedence as git operations: access token (Bearer), then username/password (Basic), then anonymous.
- The Gitea API base is derived from the repository's clone URL; instances serving their API on a different host need an explicit base-URL setting (marked shortcut in `PullRequestService`).

## Extending to other providers

`PullRequestService.FinalizeBatchAsync` switches on the repository provider. Gitea and GitHub share one REST dialect (`POST /repos/{owner}/{repo}/pulls` with `{base, head, title, body}`); GitLab, Bitbucket and Azure DevOps each need their own case — different endpoint shapes and auth headers, but the same push-branch-first, check-existing-PR, list-issues contract.

## Related

* [[Architecture/Workflow Session]] — where the batch branch is decided and finalization is triggered
* [[Services/Git Workflow Service]] — branch creation and the skipped local merge in PR mode
* [[Integrations/Gitea Integration]] — issue fetching plus pull-request creation
