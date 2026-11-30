---
type: architecture
status: current
tags: [architecture]
aliases: []
---

# Project Session Service

## Purpose

The `ProjectSessionService` is the central state container for RepoWeaver. It maintains the context of the "active" project, providing a single source of truth for the current project's identity and lifecycle events.

ViewModels use this service to retrieve the active `ProjectModel` (or its ID), which they then pass to specialized domain services (Issue, Prompt, Workflow, etc.) to perform operations. This keeps those domain services stateless and decoupled from session management.

It is *not* an execution coordinator: per-run ownership moved into [[Architecture/Workflow Session]] when the global progress channel was deleted (that service no longer re-broadcasts agent output).

## Responsibilities

* **Context Management**: Tracks which project is currently loaded (`HasProject`, `CurrentProject`) and raises `CurrentProjectChanged` when it changes — including via `LoadProjectAsync(id)` / `SetCurrentProjectAsync(project)` / `ClearProject()`.
* **Residual session-prompt API**: `LoadPromptsAsync` / `ReloadPromptsAsync` / `SwitchPromptPackAsync` remain (the [[Architecture/Workflow Session|session]] snapshots prompts from here at Start and each Retry) — runtime prompt truth lives in EF Core's `PromptTemplates`, and agent text arrives via [[Services/Workflow Service]] substitution.
* **UI Event Hub**: Re-raises events consumed by view models — `IssuesUpdated` and `RepositoryChanged`. These are C# events raised directly from inside the service, not re-broadcasts of anything external.

## Dependencies

* Loads projects through `IProjectService.GetProjectByIdAsync` ([[Services/Project Service]]) — no direct DbContext access here.
* No message bus: agent progress travels exclusively via per-session reporters (see [[Architecture/Workflow Session|session]] and [[Services/Workflow Progress Service]]). This service is not involved in that path anymore.

## Limitations

* **Event Propagation**: Because it is a passive container, every consumer must subscribe to its events itself — forgetting one breaks UI consistency (no push from domain services directly).
* A singleton instance: exactly one active project per app run; no multi-project sessions here. Concurrent *runs*, however, live across projects in [[Architecture/Workflow Session|sessions]] tracked by the session tracker.

## Related

* [[Architecture/Workflow Session]] — owns execution state this service used to co-broadcast.
* `ProjectModel` in source (no dedicated wiki page).
* [[Patterns/MVVM in Avalonia UI]] — This is one of the state providers that ViewModels bind to under MVVM.
