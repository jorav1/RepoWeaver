---
type: architecture
status: current
tags: [architecture]
aliases: []
---

# Workflow Session

## Purpose

A workflow run used to be a bag of state scattered across `IssuesViewModel` fields, view-model subscriptions, and global service events. The refactor converged all of that into one object per open execution window: the **session** (`WorkflowSession`). It owns what makes *this* run distinct — which project snapshot, which issues (captured at spawn), which workflow name, the live state, and the cancellation token handed to the executor. One class now answers "what is this run doing" that used to be answered by three components agreeing not to disagree with each other.

A paired singleton **tracker** (`WorkflowSessionTracker`) keeps the list of *live* sessions so anything needing a cross-project view (the main window's status bar, and the same-repo guard below) can ask it instead of reaching into global state.

## Responsibilities

The session is the single owner of:

* **State machine.** Reuses the existing `WorkflowStatus` enum plus one extra terminal-ish distinction the UI needs before a first run (Pending/Idle → Running → Completed / Failed / Cancelled). Transitions happen in exactly three places: Start, failure/cancel mapping during execution, and Retry.
* **Ordering invariant.** Issues execute strictly sequentially — one at a time per repository, in user-defined order. That is the preserved behavior this refactor was not allowed to touch; everything else around it moved freely.
* **Cancellation cooperation.** A fresh token is minted for every attempt (Start *and* each Retry), and that exact token goes into `IWorkflowService.ExecuteAsync`. Cancel requests cancellation of the live token, which the executor observes at its next checkpoint — no hard kill mid-step.
* **Retry semantics.** Completed issues are never reprocessed; retry resumes from the first non-completed issue onward (mid-step resume was explicitly rejected in design: prompts and agent state make it unsafe). Prompts are snapshotted per attempt so a run can't see prompt edits made while running.
* **The same-repo guard.** At most one *running* session per project — two concurrent runs on the same repository collide inside git (branch/commit/merge contention). A second Start finds an already-running session for the same `Project.Id`, refuses with a log line, and leaves its window in Idle.

## Registration & Lifecycle

Sessions self-register: construction registers into the tracker; disposal unregisters it (plus cancels any live token). Disposal is driven by one terminal event — closing the [[Components/Workflow Execution UI|execution window]]. The view model disposes the session on close, so "close" *is* cancellation and cleanup in a single action.

## Dependencies

* Consumes `IProjectSessionService` (prompt snapshot + current project), `IIssueService` (status re-read for Retry — note its list API returns all project issues regardless of filter arguments, which is why the session joins client-side by issue id).
* Reports progress through a per-session reporter (`Progress<AgentProgressEventModel>` parameter on `IWorkflowService.ExecuteAsync`) delivered back to itself and bound directly by [[Components/Workflow Execution UI]] — see also [[Services/Workflow Progress Service]].

## Limitations

* No mid-step resume, no detach/reopen: close is terminal.
* The window's data (project snapshot, issue set) is read-only after spawn; a changed set requires closing and reopening.
* Tracker `Changed` fires outside its lock on every register/unregister **and** state transition — consumers must marshal to the UI thread themselves (the status bar does).

## Related

* [[Components/Workflow Execution UI]] — binds one session per window; Start/Cancel/Retry are actions, not data.
* [[Architecture/ProjectSessionService]] — project-context provider the session asks for prompts from.
* `specs/REFACTOR_LATEST.md` in source — the decision record (design choices above were ratified there).
