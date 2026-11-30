---
type: component
status: current
tags: [history, database]
aliases: []
---

# History Service

## Purpose

Enables the retrieval and inspection of historical workflow executions, allowing users to audit past agent activities and outcomes.

## Responsibilities

- Query the `RepoWeaverDbContext` to fetch a list of all completed or in-progress workflow runs for a specific project.
- Retrieve detailed execution data for individual workflow runs, including their associated progress events.
- Map database entities (e.g., `WorkflowRunEntity`) into domain models (`WorkflowRunModel`) suitable for UI presentation and logic processing.

## Dependencies

- `IDbContextFactory<RepoWeaverDbContext>`: For thread-safe creation of database contexts during asynchronous operations.
- `Microsoft.EntityFrameworkCore`: Used for querying the SQLite/local database storage.

## Public Interfaces

### IHistoryService

Provides access to historical data regarding workflow execution runs.

- **GetRunsAsync(Guid projectId)**: Asynchronously retrieves all recorded workflow runs associated with a specific project ID, including their full history of events.
- **GetRunAsync(Guid id)**: Fetches the detailed information for a single workflow run by its unique identifier.

## Related

[[Services/Workflow Service]] — Defines how workflows are executed and monitored.
[[Domain/EntitiesAndModels#Workflow & State]] — Details on `WorkflowRunModel` and related entities.
[[UI/Architecture]] — How the history view presents these runs (run index, summary card, expandable step timeline).
