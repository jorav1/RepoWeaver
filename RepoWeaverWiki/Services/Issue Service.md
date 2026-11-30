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
- **Source Dispatch**: Operations like `AddCommentAsync` switch on the source's provider — Gitea is implemented, other cases report errors.
- **Data Persistence**: Synchronizes retrieved issues and their conversation history with the local database.
- **File Management**: Downloads and organizes issue attachments into the local documentation structure.

## Key Methods

- `GetIssuesAsync(Guid projectId)`: Returns all issues associated with a specific project.
- `ProcessLocalContextAsync(Guid issueId, ProjectModel project)`: Re-describes stored image contexts into sibling `.md` caption files via the LM Studio vision service.
- `AddCommentAsync(...)`: Adds a comment to an issue on the external source.
- `SaveIssueAsync(IssueModel issue)`: Persists an issue model and its context to the local database.

## Key Features

- **Multi-Source Support**: Source configuration allows several providers per project; only Gitea fetch actually executes today (the rest are stubs).
- **Context Enrichment**: Automatically processes and downloads issue attachments, providing the AI agents with rich, local context.

## Dependencies

- `IDbContextFactory<RepoWeaverDbContext>`: For database operations.
- `IHttpClientFactory`: For making external API calls.

## Related

- [[Services/Project Service]]
- [[Services/Workflow Service]]
