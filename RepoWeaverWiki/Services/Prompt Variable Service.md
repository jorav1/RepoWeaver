---
type: component
status: current
tags: [prompts, domain]
aliases: []
---

# Prompt Variable Service

## Purpose

Manages the lifecycle of prompt variables (e.g., dynamic placeholders in templates) within a project context, allowing users to customize agent prompts with specific runtime data.

## Responsibilities

- CRUD operations for `PromptVariableDefinitionModel` objects associated with an active project.
- Ensure that variable management is scoped strictly to the currently loaded/active project via the `IProjectSessionService`.
- Provide asynchronous access to define, update, and delete variables used in prompt templates.

## Dependencies

- `IDbContextFactory<RepoWeaverDbContext>`: For persistent storage of variable definitions.
- `IProjectSessionService`: To ensure operations are contextually bound to the active project's ID.
- `Microsoft.EntityFrameworkCore`: Used for database interactions and querying variables.

## Public Interfaces

**`IPromptVariableService`** — the four methods below; implemented by `PromptVariableService` and DI-registered as a singleton (`AddSingleton<IPromptVariableService, PromptVariableService>`).

- **GetVariablesAsync()**: Returns a collection of all defined prompt variables available in the current session/project.
- **AddVariableAsync(PromptVariableDefinitionModel variable)**: Creates a new variable definition within the project context.
- **UpdateVariableAsync(PromptVariableDefinitionModel variable)**: Modifies an existing variable's properties (e.g., name, default value).
- **DeleteVariableAsync(Guid variableId)**: Removes a specific variable from the current project.

## Related

[[Services/Workflow Service]] — Workflows use these variables to inject context into agent prompts.
[[Domain/EntitiesAndModels#AI & Prompts]] — Details on how prompt variables are structured in the domain model.
