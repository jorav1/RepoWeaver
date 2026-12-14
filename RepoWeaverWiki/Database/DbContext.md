---
type: database
status: current
tags: [database, infrastructure]
aliases: []
---

# RepoWeaverDbContext

`RepoWeaverDbContext` is the single EF Core context for the application — SQLite-backed (via `IDbContextFactory`) and defining schema, relationships, constraints and indexes for every entity. There are 18 in total — including the agent-stream header and its frame child tables, and the per-project `DoomLoopSettings` row (unique index on `ProjectId`, cascade with the project).

## Key Entities & Relationships

### Project Context

- **Projects** (`ProjectEntity`): root of most data. Stores repo path (`ProjectFolder`), the active/created timestamps, workflow retry budget and the per-project feature flags: `EnableDocumentation` (+ `DocumentationFolder` path for the wiki vault), `EnableImageContext`, `EnableGit`, `EnableRemoteIssues`.
  LLM configuration is inline on this entity — `LlmEndpoint`, `LlmAuthToken`, `DefaultModelName`, `VisionModelName` (there is no separate AI-connections table).
- **RepositorySettings**: one-to-one with `Project` (unique index on `ProjectId`). Local path/remote/default branch metadata.

### Issue Management

- **IssueConfigurations** (`IssueConfigurationEntity`): one-to-one per project, defines how issues are fetched; unique index on `ProjectId`.
- **IssueSources**: many-to-one with the configuration — multiple providers possible (only Gitea is implemented at runtime).
- **IssueFilters**: many-to-one with the configuration — key=value filter expressions.
- **Issues** / **IssueContexts**: locally-tracked issue rows (+ hash for change detection) and their attached file/context references, both cascade-deleted with the project/issue.

### AI & Prompts

The prompt system is DB-backed (no filesystem packs):

- **PromptTemplates** (`PromptTemplateEntity`): prompt bodies linked to workflow steps. The FK is owned from the step side — `WorkflowStepDefinitionEntity.PromptTemplateId` (delete behaviour SetNull); the template's own `WorkflowStepId` column is unmapped and stays NULL. There is no unique index on `Role` (the unique-index line on `Name` is commented out).
- **PromptVariableDefinitions**: catalog of `{...}` variables; unique index is the composite `(ProjectId, Name)` — names are unique per project, not globally.
- **PromptVariableValues**: *per-project* values for definitions (cascade delete, composite unique index `ProjectId` + `VariableDefinitionId`).
- **PromptTemplateVariables**: join table binding templates to the variables they consume (composite unique index).

### Workflow Definitions & Execution History

- **WorkflowDefinitions** / **WorkflowStepDefinitions**: per-project named pipelines; steps are ordered (`Order`), each may reference a `PromptTemplate`; cascade with parent definition.
- **WorkflowRuns** (`WorkflowRunEntity`): one row per executed issue lifecycle — remote issue id, title snapshot, branch name and final commit SHA stored for later lookup (one-to-many from project).
- **WorkflowEvents**: many-to-one to `WorkflowRun`, append-only log rows (title/message + optional JSON payload), cascade-deleted with the run.

## Database Constraints & Indexing

Verified in `OnModelCreating`:

- Project names unique; `RepositorySettings` and `IssueConfigurations` strictly 1:1 via composite/unique indexes on their project FKs.
- Deletes are cascading for owned children (repository settings, issue configuration + sources/filters/issues/context, per-project variable values & template bindings) — deleting a project removes its metadata tree; workflow step → prompt-template is deliberately `SetNull`.
- Indexes back the hot paths: a (non-unique) `(WorkflowDefinitionId, Order)` index for ordered steps, run lookups by status and started-at (plus composite `ProjectId` + `StartedAt`, `ProjectId` + `RemoteIssueId`) and event listing under a run.

## Data Mapping Strategy

Explicit mapping between **Entities** (`src/Data/Entities`) and **Models** — one static mapper class per domain in `src/Mappings/` (no AutoMapper). The context only ever touches entities; UI/orchestration code works with models, so schema changes surface as compile errors at the mapping layer. The six secret columns additionally pass through an encryption value converter configured here — see [[Features/Secret Protection]].

## Related Pages

- [[Domain/EntitiesAndModels]] — Detailed view of the models used across the application.
- [[Architecture/Overview]] — How these entities fit into the high-level architecture.
- [[Database/Agent Stream Storage]] — `AgentStreams` / `AgentStreamFrames`: one row set per prompt send; both configured in `OnModelCreating` like every other entity.
- [[Features/Secret Protection]] — the value converter that encrypts the six secret columns before they reach SQLite.
