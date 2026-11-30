---
type: component
status: current
tags: [settings, configuration]
aliases: []
---

# Settings Service

## Purpose

Handles the persistence and retrieval of project-specific configurations, including repository connection settings and issue management filters.

## Responsibilities

- Manage `RepositorySettings` (e.g., local paths and git credentials) for a given project.
- Manage `IssueConfiguration`, specifically handling the mapping of multiple external sources (like GitHub or Gitea) into RepoWeaver's internal tracking system.
- Synchronize complex configuration models between the UI/Orchestrator and the persistent database, including sub-entities like issue sources and filters.

## Dependencies

- `IDbContextFactory<RepoWeaverDbContext>`: For managing settings data in a thread-safe way via EF Core.
- `ErrorService` (static singleton via `Instance.ReportError(...)`, not a DI dependency): reports failures during configuration updates.
- `Microsoft.EntityFrameworkCore`: Used for complex relational mapping and synchronization of collections (Sources, Filters).

## Public Interfaces

### ISettingsService

Provides methods to configure how RepoWeaver interacts with repositories and issue trackers.

- **GetRepositorySettingsAsync(Guid projectId)**: Retrieves the repository/source control settings for a specific project.
- **GetIssueConfigurationAsync(Guid projectId)**: Fetches configured issue sources (e.g., GitHub) and their associated filters for a project.
- **UpdateRepositorySettingsAsync(RepositorySettingsModel model, Guid projectId)**: Persists updated repository metadata to the database.
- **UpdateIssueConfigurationAsync(IssueConfigurationModel model, Guid projectId)**: Synchronizes complex issue source/filter collections with the current state in the database.
- **GetDoomLoopSettingsAsync(Guid projectId)**: Retrieves the project's doom-loop protection settings (master switch, intervention budget, critical threshold, per-signal penalties); null for legacy projects without a saved row.
- **UpdateDoomLoopSettingsAsync(DoomLoopSettingsModel model, Guid projectId)**: Persists doom-loop protection settings, creating the row on first save.

## Related

[[Domain/EntitiesAndModels#Data Mapping Rules]] — Details on how settings are mapped from Entities to Models.
[[Architecture/Overview]] — General system structure and service usage.
