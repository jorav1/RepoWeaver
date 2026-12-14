---
type: component
status: current
tags:
  - component
  - service
aliases: []
---
# Issue Service

The `IssueService` is responsible for aggregating, fetching, and managing software issues from multiple external sources. It ensures that issues and their associated context (like comments and attachments) are synchronized with the local project database and the knowledge base.

## Responsibilities

- **Issue Aggregation**: Pulls issues from a configured source — Gitea is fully implemented (REST API over `HttpClient`); GitHub/GitLab/Jira/Azure DevOps are placeholder stubs that return empty lists and report an error.
- **Context Synchronization**: Fetches and stores issue comments and attachments, making them available for the AI agents as project context.
- **Source Dispatch**: Operations like `PostCommentToRepoAfterCommitAsync` switch on the source's provider — Gitea is implemented, other cases report errors.
- **Data Persistence**: Synchronizes retrieved issues and their conversation history with the local database.
- **File Management**: Downloads and organizes issue attachments into the local documentation structure.

## Key Methods

- `GetIssuesAsync(Guid projectId)`: Returns all issues associated with a specific project.
- `ProcessLocalContextAsync(Guid issueId, ProjectModel project)`: Re-describes stored image contexts into sibling `.md` caption files via the OpenAI-compatible vision service (`IOpenAiVisionService`).
- `PostCommentToRepoAfterCommitAsync(string issueId, string comment, Guid projectId)`: Posts a comment to the issue on the external source after the run's commit. Requires at least one enabled issue source and enabled repository settings — otherwise it reports the error and returns without posting.
- `SaveIssueAsync(IssueModel issue)`: Persists an issue model and its context to the local database.
- `GetIssuesAsync(IEnumerable<Guid> sourceIds, Guid projectId)`: Returns issues filtered to the given source ids.
- `UpdateIssueStatusAsync(Guid projectId, string remoteIssueId, WorkflowStatus status)`: Updates only the workflow status of an existing issue — no other fields touched.
- `GetIssueConfigurationAsync(Guid projectId)`: Loads the project's issue configuration with its sources and filters.
- `FetchFromSourceAsync(IssueSourceEntity source, IssueConfigurationEntity config)`: Fetches issues from one source; Gitea results are saved to the local DB.

## Key Features

- **Multi-Source Support**: Source configuration allows several providers per project; only Gitea fetch actually executes today (the rest are stubs).
- **Context Enrichment**: Automatically processes and downloads issue attachments, providing the AI agents with rich, local context.

## Dependencies

- `IDbContextFactory<RepoWeaverDbContext>`: For database operations.
- `IHttpClientFactory`: For making external API calls.

## Limitations

- **Incomplete provider support**: only the Gitea fetch executes; the other providers are stubs that return empty lists and report an error.
- **Simple filtering**: the filter engine is restricted to simple equality checks on specific keys (`key=value`) — no OR, NOT, or regex.
- **Sequential fetching**: issues from multiple sources are fetched one at a time rather than in parallel.

## Related

- [[Services/Project Service]]
- [[Services/Workflow Service]]
