---
type: component
status: current
tags:
  - component
  - service
aliases: []
---
# Prompt Service

The `PromptService` is central to RepoWeaver's ability to control AI agents. It manages the prompt templates and workflow definitions that guide agents through different stages of the software development lifecycle.

## Responsibilities

- **Prompt Template Management**: Manages a library of prompt templates, allowing users to define and update the instructions used by different AI agent roles.
- **Workflow Orchestration Support**: Provides the structure for defining complex multi-agent workflows, including the sequence of steps and the roles involved.
- **Workflow Configuration**: Handles the retrieval and persistence of workflow definitions and individual workflow steps.
- **Dynamic Prompt Loading**: Works with the `ProjectSessionService` to load the correct prompts for the currently active project.

## Key Methods

- `GetPromptsAsync()`: Retrieves the currently loaded prompts for the active session.
- `UpdateTemplateAsync(...)`: Updates the content of a specific prompt template.
- `GetWorkflowsAsync(Guid projectId)`: Returns the active workflows defined for a project.
- `GetStepsForWorkflowAsync(Guid workflowId)`: Retrieves the sequence of steps within a specific workflow.
- `GetPromptTemplatesAsync(Guid projectId)`: Retrieves all available prompt templates for a project.
- `SaveWorkflowAsync(...)`: Persists changes to a workflow definition.
- `SaveStepAsync(...)`: Saves the configuration for an individual workflow step.

## Dependencies

- `IDbContextFactory<RepoWeaverDbContext>`: For template and workflow persistence.
- `IProjectSessionService`: To access session-specific context and prompts.
- `IPromptParserService`: For parsing prompt content.


## Related

- [[Services/Workflow Service]]
- [[Services/Project Service]]
