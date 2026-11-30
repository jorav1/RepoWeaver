---
type: component
status: current
tags: [architecture]
aliases: []
---

# Issue Service

## Purpose

The `IssueService` is responsible for bridging RepoWeaver with external issue tracking systems — Gitea today, other providers stubbed. It abstracts the complexity of multi-source fetching and filtering into a unified internal model (`IssueModel`), allowing the rest of the application to interact with "issues" without worrying about which specific provider they originated from.

## Responsibilities

* **Stateless Multi-Source Fetching**: Aggregates issues from all enabled sources configured for a project (GitHub, Gitea, Jira, Azure DevOps, GitLab). It does not store state; it receives the `projectId` as an argument for every operation.
* **Filtering**: Applies user-defined filters (key=value expressions) from per-source filter entities when building Gitea query parameters.
* **External Interaction**: `AddCommentAsync` writes comments back to the source system — dispatched per provider, only Gitea is implemented.* **Model Mapping**: Converts provider-specific API responses into a standardized internal representation used across the UI and workflow engine.

## Dependencies

* [[Database/DbContext]] — Used to retrieve `IssueSourceEntity`, filter entities and project/repository settings.
* External APIs via various providers (GitHub, Gitea, Jira, Azure DevOps, GitLab).

## Current Implementation Status

The core orchestration logic for fetching, filtering, and mapping issues is implemented. However:

* **Provider Placeholders**: Most specific provider implementations (`FetchGitHubIssuesAsync`, etc.) are currently placeholders with TODOs.
* **Documentation Enrichment**: If `EnableDocumentation` is enabled for a project, the service automatically downloads attachments from issues and comments, creating local file references in the issue's context to make them accessible to AI agents.

## Limitations

* Incomplete Provider Support: Most production providers are not yet fully implemented in the service layer.
* Simple Filtering: The current filter engine does not support complex logic like OR, NOT, or regex; it is restricted to simple equality checks on specific keys.
* Sequential Fetching: Issues from multiple sources are fetched sequentially rather than in parallel.

## Related

* [[Services/Workflow Service]] — Runs issues through the agent loop after fetching; `ProcessLocalContextAsync` feeds its attachments into step prompts.
* `IssueModel` / `IIssueService` in source (no dedicated wiki page)
