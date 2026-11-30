---
type: component
status: current
tags:
  - component
  - service
aliases: []
---
# Workflow Logger

The `WorkflowLogger` provides structured logging specifically for workflow execution history. It records events that occur during the lifecycle of a workflow run, ensuring a full audit trail is available for review.

## Responsibilities

- **Event Logging**: Captures significant events during workflow steps (e.g., variable updates, agent outputs, errors).
- **Execution Traceability**: Ensures that every action taken during a workflow is recorded in the `WorkflowEvent` history for later analysis and debugging.

## Key Methods

- `IWorkflowLogger.Log(context, stage, title, type, success = true, message?, payload?)`: single audit entry point — delegates to `context.RecordHistory(...)` where events land on the run history.

## Related

- [[Services/Workflow Service]]
- [[Services/Workflow Progress Service]]
