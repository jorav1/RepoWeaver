---
name: repoweaver-workflow-architect
description: Enforces the architectural patterns of the RepoWeaver workflow engine (Artifact-driven, Process Isolation, Contextual State). Use this when adding new steps, modifying existing ones, or designing new workflows to ensure consistency with the core refactor.
location: .pi/skills/RepoWeaver-Workflow-Architect/SKILL.md
---

# RepoWeaver Workflow Architecture Guidelines

This skill encapsulates the architectural decisions made during the major refactoring of the `WorkflowService`. Use these rules to ensure that any new features, steps, or modifications maintain the integrity and scalability of the orchestration engine.

## 1. Core Philosophy: Artifact-Driven Isolation

The primary goal is to prevent "context rot" and state leakage between agent stages.

* **No Shared History**: Agents must NOT share a persistent conversation history across different workflow stages. Each stage starts with a fresh AI session.
* **Explicit Inputs (Artifacts)**: Every agent call must receive only the specific data it needs to perform its task, extracted from the `WorkflowContext`.
* **Structured Outputs**: Agents must return structured JSON results that are deserialized into typed models (e.g., `PlannerResultModel`, `CodingResultModel`). Never rely on raw string parsing for logic-critical fields (like "IsApproved").

## 2. Architectural Pillars

### A. Process Isolation (`PiProcessService`)

* Every agent call must be executed as an independent OS process via the Pi CLI.
* **Why**: This ensures that environment variables, terminal state, and memory are completely isolated between steps. It also provides real-time visibility for users.

### B. Single Source of Truth (`WorkflowContext`)

* The `WorkflowContext` is the only shared mutable state in a workflow run.
* Steps must read from the context and write their results back to it.
* **No Direct Communication**: Steps should never call each other directly; they communicate exclusively through the shared context.

### C. Event-Driven Progress Streaming

* Use `EmitProgress` for all UI updates.
* Do not block the main execution thread while waiting for an agent to finish.
* Every progress event should include a `WorkflowEventType` to allow the UI to distinguish between "Planning", "Coding", etc.

## 3. Implementation Guidelines (The Rules of Engagement)

### Adding a New Workflow Step

1. **Define the Model**: Create a result model (e.g., `NewStepResultModel`) if the step produces unique structured data.
2. **Update Context**: Add the new result field to `WorkflowContext`.
3. **Implement IWorkflowStep**:
    * Emit a `Started` event.
    * Construct an `AgentExecutionRequestModel` using only necessary artifacts from the context.
    * Execute via `context.AgentRuntime.ExecuteAsync`.
    * Handle retries (standard is one retry on failure).
    * Deserialize the result and save it to the context.
    * Emit a `Finished` event with the success status and relevant payload.

### Modifying an Existing Step

1. **Verify Artifact Chain**: Ensure that if you add a dependency on another step's output, that output is correctly populated in the `WorkflowContext`.
2. **Maintain Signature**: Do not change the `ExecuteAsync` signature; always use the provided `WorkflowContext`.

## 4. Architectural Checklist (Pre-Commit)
* [ ] Does this step rely on a conversation history from a previous stage? (If yes, refactor to use artifacts).
* [ ] Is it using `PiProcessService` for execution?
* [ ] Are all results being saved into the `WorkflowContext` as typed models?
* [ ] Does every start/finish action trigger an `EmitProgress` call with a unique `WorkflowEventType`?
* [ ] Is there any logic that parses raw strings to determine success/failure? (If yes, move to structured JSON).

## 5. Examples of Good vs. Bad Patterns

**❌ BAD: Shared History / Raw Parsing**

```csharp
// Don't do this! It relies on the agent "remembering" what happened in Planning.
var request = new AgentExecutionRequestModel {
    UserPrompt = $"Based on our previous conversation, implement the plan..." 
};

// Don't do this! Parsing raw text is brittle.
if (result.RawOutput.Contains("I think it's good")) context.IsApproved = true;
```

**✅ GOOD: Artifact-Driven / Structured Results**

```csharp
// Do this! Provide only the specific artifacts needed.
var request = new AgentExecutionRequestModel {
    UserPrompt = $"Implement this plan: {context.Plan}" 
};

// Do this! Use typed models for logic.
var result = JsonSerializer.Deserialize<ReviewerResultModel>(result.StructuredOutput);
context.IsApproved = result.IsApproved;
```

**✅ GOOD: Contextual Awareness (Check before Act)**

```csharp
public async Task ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
{
    // Check if branch already exists in context or via GitService before creating
    if (!context.Branch.Contains("feature/")) { /* ... */ }
}
```
