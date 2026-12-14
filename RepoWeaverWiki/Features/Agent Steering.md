---
type: feature
status: current
tags:
  - feature
  - ai
aliases: []
---

# Agent Steering

Mid-run message injection into the live worker turn: a human can redirect an agent *while it is working*, without cancelling and retrying.

## How it works

Steering rides the persistent pi session's RPC channel. `IAgentSession.SteerAsync(message)` queues the message for the live turn — pi delivers it after the turn's current tool calls complete and before the next LLM call. It returns true iff the message reached stdin.

## Routing: AgentControlService

`IAgentControlService` (`src/Services/Agent/AgentControlService.cs`) is the per-project router that makes steering safe with multiple execution windows open:

* **Producer side** — [[Services/Workflow Service]] calls `SetActiveSession(projectId, session)` immediately before each worker `SendPrompt` and `ClearActiveSession(projectId)` in a `finally` block after it returns. The registry therefore only ever holds a session while a turn is actually streaming.
* **Consumer side** — `SteerAsync(projectId, message)` looks up the project's live session and forwards the message. Returns false when no turn is streaming for that project.

Keying by project means parallel multi-project runs can't cross-wire: each execution window steers only its own project's turn.

## UI

The [[Components/Workflow Execution UI|execution window]] has a steering text box and **Steer** button, enabled while the run is Running (`CanSteer`, parity with Cancel). On successful delivery the box clears so the user sees the message was accepted; when there is no live turn the window logs `[STEER] No active agent turn to steer right now.` and keeps the typed text instead of silently eating it. Delivered steering text also appears in the log stream (`AgentActivity.Steer`).

`IssuesViewModel` passes its injected `IAgentControlService` (optional, nullable for tests) into each spawned `WorkflowExecutionViewModel`; when null, Steer is a no-op.

## Limits

* Only the persistent **worker** session can be steered — one-shot steps (Planner, Reviewer, Documenter, custom steps) close after their single turn and have no injection point.
* Steering is additive guidance, not a control signal: it cannot abort or re-prompt. For a stuck turn, [[Features/Doom Loop Protection]] handles recovery in-session.

## Related

* [[Architecture/Pi Integration]] — the RPC session that carries the steering message.
* [[Components/Workflow Execution UI]] — the steering box and button.
* [[Architecture/Workflow Session]] — the window/session model steering is routed through.