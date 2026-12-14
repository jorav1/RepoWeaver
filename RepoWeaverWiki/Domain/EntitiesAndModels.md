---
type: domain
status: current
tags: [domain, models]
aliases: []
---

# Domain Models & Entities

This page documents the core data structures and entities used across RepoWeaver to represent the state of projects, issues, prompts, and repository configurations.

RepoWeaver follows a strict separation between **Entities** (database-mapped objects in `src/Data/Entities`) and **Models** (`src/Models`). We use explicit mapping logic (`ToModel` / `ToEntity` static methods) rather than automated tools like AutoMapper to ensure clarity in data transformation.

## Project Context

### `ProjectModel` / `ProjectEntity`

The primary unit of work in RepoWeaver.

- **Purpose**: Represents a unique software project being managed by the orchestrator.
- **Key Attributes**: Repository folder (`ProjectFolder`), inline LLM configuration (endpoint, auth token, default/vision model names, plus a separate issue-enhancement endpoint/model/token triple that falls back to the vision connection — no temperature knob), feature flags (`EnableDocumentation`, `EnableImageContext`, `EnableGit`, `EnableRemoteIssues`) and a workflow retry budget (`RetryCount`).
- **Relationships**: One-to-one with an `IssueConfiguration` object, a `RepositorySettings` and a `DoomLoopSettings` row; owns multiple `WorkflowDefinition`s (user-defined pipelines) plus executed `WorkflowRun`s.

### `RepositorySettingsModel` / `RepositorySettingsEntity`

Stores the technical metadata for a project's source control provider account.

- **Purpose**: Configures how RepoWeaver talks to its remote Git host (Gitea is the implemented one; GitHub/GitLab/Jira/Azure DevOps are stubs).
- **Key Attributes**: Provider type, repository URL/owner/name, username/password or access token, optional SSH key path and enabled flag.

### `DoomLoopSettingsModel` / `DoomLoopSettingsEntity`

Per-project doom-loop protection configuration — one row per project (unique index on `ProjectId`, cascade delete).

- **Purpose**: Master switch plus tuning knobs for [[Features/Doom Loop Protection]] — how aggressively the detector scores repetition and how many automatic abort-and-recover cycles a stuck worker turn may get.
- **Key Attributes**: `Enabled` (master switch — false bypasses detection entirely), `MaximumAutomaticInterventions` (abort/recovery budget, default 2; 0 = detect-and-report only), `MaximumThreshold` (critical score band, default 70) and the five per-signal penalties (tool repeat 30, cycle 20, error 15, similarity 15, no-progress 15). Defaults mirror the detector's built-in behavior so a fresh project is unchanged until edited.
- **Relationships**: One-to-one with `ProjectEntity`; surfaced in project settings via `DoomLoopDetectorSettingsView`, persisted through [[Services/Settings Service]].
## Issue Management

### `IssueModel`

The representation of a ticket or task fetched from an external source (Gitea today; other providers unimplemented).

- **Purpose**: Provides the content for AI agents to process during a workflow run.
- **Key Attributes**: External ID, Title, State (e.g., "open"/"closed"), Author/Assignee, Body/Description and Labels. Locally tracked rows carry a change-detection `Hash`.

### `IssueConfigurationModel` / `IssueSourceEntity`, `IssueFilterEntity`

Defines how issues are discovered and filtered for a project.

- **Purpose**: Maps multiple external sources into the unified RepoWeaver issue feed (Gitea over HTTP; other providers stubbed).
- **Key Attributes**: Base URL, Owner/Organization details, key=value filter expressions (`state=open`, `label=bug`) and per-source enabled state.

## AI & Prompts

### `PromptTemplateModel` / `PromptTemplateEntity`

The instructions provided to the LLM for one agent role.

- **Purpose**: Holds a single prompt body plus content hash/updated timestamp. The link to a workflow step is owned from the step side (`WorkflowStepDefinitionEntity.PromptTemplateId`, SetNull on template delete); there is no unique index on `Role`.
- **Roles** (`PromptRole`): every role is executable — custom steps run one-shot in the ordered walk exactly like built-ins, and a worker step's presence anchors Planner + first enabled Reviewer as its retry composite. Legacy vestige: a `PromptPackId` property remains but is unused (prompt packs were removed).

### `PromptVariableDefinition*` / `PromptVariableValueModel`

- **Purpose**: Catalog of `{{...}}` variables with type categories, plus *per-project* values so each project can supply its own names/paths.
- **Key Attributes**: Name (+unique index), variable type (user-editable vs runtime/system-generated…), and the per-project value rows keyed by `(ProjectId, VariableDefinitionId)`.

### Legacy: `PromptPackMetadata` & `PromptFileModel`

Both are **orphaned** (no runtime references): a dead-code pair left over when prompt packs/files were replaced by the DB-backed templates. `Models/PromptPackMetadata.cs` is an unused POCO; [[Domain/PromptFileModel]] documents its shape — at *runtime* prompts come from the DB-backed templates above, not from files.

## Workflow & State

### `WorkflowRunModel` / `WorkflowRunEntity`

Tracks one execution of an issue lifecycle.

- **Purpose**: History rows (status via `WorkflowStatus`: Running/Completed/Failed, started-at time) plus remote-issue id, branch name and final commit SHA for lookup after the run.
- Ordered append-only log: each run owns a list of `WorkflowEvent`s.
- **Display properties** (history view): both models carry UI-facing derived members — status color hex strings that mirror [[UI/Themes]] (`#4CAF50` / `#D32F2F` / `#FFB300`), formatted local times, duration spans and `WorkflowEvent.PayloadText`, which unwraps JSON-quoted string payloads to raw text. Shared formatting lives in the internal `HistoryDisplay` helper (UTC→local conversion plus a magnitude-based span format: `45s` / `1m 30s` / `2h 05m`); relative step offsets are annotated by `HistoryViewModel` at load time, not stored.

### `WorkflowDefinitionModel` / `WorkflowStepDefinitionEntity`

Defines the structure and sequence of an issue pipeline (per project).

- **Purpose**: Per-project named pipeline. Steps are ordered by `Order`; each step has an `Enabled` toggle (e.g., Documenter only runs when its step is enabled *and* project documentation is on). At runtime, one-shot steps gate on `Condition` (upstream variable name in bare form or legacy `{Name}`; skip-with-log while that output is still empty) plus an optional case-sensitive `RequiredString` substring check of that same raw response for branching — and honor `ContinueOnFailure` (swallow non-cancellation failures); the worker composite ignores both condition fields, staying fatal by design.
- A definition contains multiple `WorkflowStepDefinition`s, each pointing at a `PromptTemplate`.

## Data Mapping Rules

To maintain a clean architecture:

1. **Entities** are owned by the `RepoWeaver.Data` namespace and represent the database schema.
2. **Models** are owned by the `RepoWeaver.Models` namespace and contain logic-friendly data for UI/Orchestration (several derive from CommunityToolkit's `ObservableObject`).
3. Mapping is performed via static methods in `src/Mappings/` (e.g., `ProjectMappings.ToModel(entity)`) so schema changes surface as compile errors at the mapping layer instead of silent breakage higher up.

### `AgentStreamEntity` + `AgentStreamFrameEntity`

Storage-only pair with **no paired model classes** — built directly at capture sites in the workflow service, not through mappers. The header carries one row per pi prompt send: verbatim `PromptText`, resolved `ModelName`, 0-based `AttemptNumber`, outcome `Success` and a NULL-able stderr tail for dead sends; FKs to Project / WorkflowRun cascade, while its step-definition link is deliberately nullable + SetNull so audit history survives user edits. The child frame rows hold every raw JSONL line byte-identical in wire order with dense `SequenceNo` from 0 (composite unique index doubles as the replay-order key). See [[Database/Agent Stream Storage]].

## Related Pages

- [[Architecture/Overview]] — High level structure of these models within the system.
- [[Database/DbContext]] — Relationships, delete behavior and indexes as configured in `OnModelCreating`.
- `IssueModel` / `IIssueService`: see [[Services/Issue Service]].
- [[Database/Agent Stream Storage]] — full per-send storage design behind the `AgentStreamEntity` / `AgentStreamFrameEntity` entries above.
