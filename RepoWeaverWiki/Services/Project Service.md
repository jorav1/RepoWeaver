---
type: component
status: current
tags:
  - component
  - service
aliases: []
---
# Project Service

The `ProjectService` is responsible for managing the lifecycle and configuration of a project within RepoWeaver. It acts as a high-level orchestrator for project-related operations, ensuring that when a project is created or updated, all necessary sub-systems (like workflows and variables) are correctly initialized.

## Responsibilities

- **Project Lifecycle Management**: Handles creation, retrieval, updates, and deletion of projects.
- **Configuration Management**: Manages project-specific settings, such as `RepositorySettings` and `IssueConfiguration`.
- **Workflow Initialization**: Automatically initializes default workflows for a new project.
- **Variable Initialization**: Sets up default prompt variables (e.g., `IssueTitle`, `IssueBody`, `ProjectName`) when a project is created.
- **Knowledge Base Management**: Triggers the creation of a dedicated knowledge base if requested during project setup.
- **Default Variable Seeding**: On create, seeds per-project variables — `IssueTitle`, `IssueBody` (type `Issue`), `ProjectName` & the wiki path variable (`{ProjectFolder}/{DocumentationFolder}`) and base/commit SHA placeholders. The constructor's optional `IPromptService?` is injected but not yet used.

## Key Methods

- `GetProjectsAsync()`: Retrieves a list of all projects with their associated settings.
- `CreateProjectAsync(ProjectModel model)`: Creates a new project, initializes workflows, sets up default variables and links a fresh `DoomLoopSettings` row (defaults from the entity's initializers — see [[Features/Doom Loop Protection]]).
- `UpdateProjectAsync(ProjectModel model)`: Updates an existing project's configuration.
- `DeleteProjectAsync(Guid projectId)`: Removes a project and its associated configuration.
- `SetCurrentProjectAsync(Guid projectId)`: Sets the currently active project in the system.

## Dependencies

- `IDbContextFactory<RepoWeaverDbContext>`: For data persistence.
- `IKnowledgeBaseService`: To initialize/create knowledge bases.
- `IWorkflowService`: To initialize default workflows.
- `IPromptService`: Injected (optional, nullable) — currently unused in this service; variable seeding goes through EF Core directly.

## Related

- [[Services/Workflow Service]]
- [[Services/Knowledge Base Service]]
- [[Services/Prompt Service]]
