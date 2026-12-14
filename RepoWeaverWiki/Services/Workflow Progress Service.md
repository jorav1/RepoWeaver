---
type: component
status: current
tags:
  - component
  - service
aliases: []
---
# Workflow Progress Service

The `WorkflowProgressService` is responsible for reporting the real-time execution status of running workflows to the UI and other observers.

## Responsibilities

- **Progress Reporting**: Provides a mechanism to broadcast progress updates (e.g., "Starting step X", "Task completed") during workflow execution.
- **Real-time Updates**: Facilitates the live monitoring of complex, multi-step asynchronous workflows.

## Key Methods

- `IWorkflowProgressService.Report(context, message, stage, eventType)`: builds an `AgentProgressEventModel` (including current branch) and raises it to observers.
- `IWorkflowProgressService.Report(context, AgentProgressEventModel)`: the lower-level overload — delivers a pre-built event through the session's own reporter (`context.Reporter`), the sole progress path.

## Related

- [[Services/Workflow Service]]
- [[Services/Workflow Logger]]
