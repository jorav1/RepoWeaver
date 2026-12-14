---
type: component
status: current
tags:
  - component
  - service
aliases: []
---
# Workflow Service

The `WorkflowService` is the primary orchestrator in RepoWeaver. It runs per-project workflows (step definitions persisted in EF Core) over a list of issues and drives them through a git lifecycle — feature branch (or a shared batch branch in pull-request mode), worker/reviewer loop with commits between attempts, optional documentation pass, merge back to the configured default branch.

## Responsibilities

- **Workflow Orchestration**: Loads the active workflow definition for a project (`ExecuteAsync`) and walks its enabled steps by `Order`. An enabled Worker anchors a mandatory Planner plus an owned Reviewer (first enabled reviewer) as one fatal composite; with no worker every enabled step runs one-shot — plan/research-only pipelines are legal. Disabled steps never run.
- **Step Execution**: Any enabled role — built-in or custom — gets its prompt from `PromptTemplate` content with run variables resolved, and (outside the composite) runs one-shot in the ordered walk. A step's `Condition` gates on one upstream output variable by bare name (e.g. `ArchitectOutput`; legacy `{Name}` stripped, anything else logs and runs ungated) — skip-with-log when that value is still empty at the step's position in the walk; an optional per-step `RequiredString` additionally requires a case-sensitive substring of that same raw response to pass — how branches fork on one upstream output (B/C each match their own marker); `ContinueOnFailure` swallows non-cancellation failures for that one-shot step only — the walk continues, cancellation still stops. Each step's plain-text output lands in history plus an optional context variable (`OutputVariable`) so later steps read earlier results via substitution.
- **Agent Interaction**: Dispatches one-shot stages to the agent runtime and bridges runtime progress events into `IWorkflowProgressService`.
- **Worker/Reviewer Loop**: Commits worker changes after every attempt, runs a fresh reviewer pass, and feeds a "REJECTED" verdict back (persistent session or re-spawn per attempt) until approved or the step's retry cap is hit. Cap exhausted → issue fails instead of merging. Every worker turn is fed to a per-step doom-loop detector on the same progress pipeline: on Critical the in-flight turn is aborted and a recovery prompt is sent in the same session, up to the project's intervention budget — exhaustion fails the attempt with stop reason `doom-loop-exhausted` (see [[Features/Doom Loop Protection]]). One-shot steps are report-only.
- **Documentation Gate**: Documenter only runs when `ProjectModel.EnableDocumentation` and an enabled Documenter step exists; its doc commit lands before merge so main receives docs too.
- **State & Context Management**: Maintains one `WorkflowContext` per issue (project, issue, branch/commit shas, history) through the whole run.
- **Observability**: Persists the `WorkflowRunEntity` plus its workflow-level history events (`WorkflowEventModel`) to SQLite — session RPC frames are kept out on purpose, so Logs-section display and persisted rows stay in parity (full streams get their own tables per [[Database/Agent Stream Storage]]). Failures rethrow so tests and UI can see them instead of silent no-ops.

## Key Methods

- `ExecuteAsync(...)`: The main entry point for running workflows against one or more issues (optionally selecting a named workflow).
- `InitializeDefaultWorkflowAsync(Guid projectId)`: Creates the default Planner → Worker → Reviewer → Documentation step set and registers each step's output variable on new projects.
- `GetAvailableWorkflowsAsync(Guid projectId)`: Returns names of active workflows for a project.

## Workflow Concepts

- **Workflow Definition**: A template stored in EF Core that defines an ordered sequence of agent steps (model, role, retry count, enabled flag per project).
- **Workflow Run**: One execution instance per issue; status (Running/Completed/Failed) and summary are persisted at the end.
- **Step Output Variables**: Plain-text outputs written back into context (`PlannerOutput`, `WorkerOutput`, …) so later steps can read earlier results without shared conversation state.

## Progress Reporting & Limitations

- Two-layer visibility: high-level stage events flow through `ProjectSessionService`/progress service to the main UI; a dedicated `WorkflowExecutionWindow` shows raw streaming output per run.
- Sequential issue processing only — one ticket at a time, no parallel runs on the same repo (by design so agent edits never conflict).

## Dependencies

- `IGitWorkflowService`: branch creation, commits and merge around the agent loop.
- `IWorkflowLogger` / `IWorkflowProgressService`: event logging and live progress reporting.
- `IIssueService`: attachment/context processing before steps start (best-effort; a bad attachment must not sink the issue).
- `IAgentRuntime` (`IPersistentAgentRuntime` for session-based worker loops): see [[Architecture/Pi Integration]].

## Related

- [[Services/Workflow Logger]]
- [[Services/Git Workflow Service]]
- [[Architecture/Overview]] — why orchestration is split from execution.
- [[Database/Agent Stream Storage]] — the header + frame rows this service persists best-effort after each prompt send returns; both capture windows (one-shot step execution, persistent worker turns) live in this page's scope.
