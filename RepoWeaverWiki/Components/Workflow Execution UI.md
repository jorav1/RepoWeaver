---
type: component
status: current
tags:
  - ui
  - workflow
aliases: []
---

# Workflow Execution UI

## Overview

The execution window is the **hub** of a single workflow run. The issues view only opens it — never starts work. Each open window owns exactly one [[Architecture/Workflow Session]] (a project snapshot, an issue set captured at spawn, and a workflow name). "Process All" on the Issues page opens the hub in Idle state; nothing runs until the user presses **Start** inside the window.

## Controls

A button row sits between header and status area:

* **Start** — enabled only while the session is Pending (Idle). Runs every issue sequentially, one at a time per repository, in captured order. A second Start on an already-running project is refused by the [[Architecture/Workflow Session|session guard]]; the window stays Idle with an explanatory log line.
* **Cancel** — enabled while Running. Requests cooperative cancellation of the token actually handed to the executor; the run stops at the next checkpoint and lands in Cancelled.
* **Steer** — enabled while Running (parity with Cancel). Sends the text from the steering box into this window's live worker turn via `IAgentControlService`; delivered after the turn's current tool calls, before the next LLM call. The box clears on successful delivery; when no turn is streaming the window logs `[STEER] No active agent turn to steer right now.` and keeps the user's text. See [[Features/Agent Steering]].
* **Retry** — enabled only from Cancelled or Failed. Re-reads persisted issue statuses, skips completed issues (never reprocessed), and resumes at the first non-completed one — which is exactly the one that was in flight when cancelled — from its first step onward.

## Status Panel & Logs

The window shows a live status readout plus an elapsed-time timer while running. The log list renders every progress event with prefix formatting (no timestamps): `[INPUT]` for prompts sent to the agent, `[OUTPUT]` for raw responses, `[STEER]` for steering delivery outcomes, and all other events prefixed by success/failure markers — including stage/history title where present. Raw `pi` stdout/stderr surfaces here as ordinary progress lines.

## Lifecycle & Disposal

* **Window data is read-only.** The window holds exactly what it was spawned with; changing the issue set means closing and reopening.
* **Close is terminal.** Closing cancels a running session (if one runs) and disposes the view model, which unregisters from its tracker and frees the token — there is no detach/reopen path.

## Status Bar on the Main Window

A singleton [[Architecture/Workflow Session|session tracker]] registers live sessions at construction and unregisters them on dispose. The main window's bottom bar subscribes to it (marshalled onto the UI thread) and lists **running** sessions only — one entry per active run, formatted as `Project: A - WorkflowName` joined by ` | `, empty when nothing runs. This is how concurrent multi-project runs are visible at a glance; each project stays sequential within itself.

## Related

* [[Architecture/Workflow Session]] — the state owner this window binds to (state machine, guard, terminal states).
* [[Services/Workflow Service]] — executes per-issue work and reports progress through the session's reporter.
* [[Patterns/MVVM in Avalonia UI]]
