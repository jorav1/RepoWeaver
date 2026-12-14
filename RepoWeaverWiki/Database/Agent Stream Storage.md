---
type: database
status: current
tags: [database, architecture]
aliases: []
---

# Agent Stream Storage
**Status:** Implemented — capture (`AgentStreamCapture`), both `WorkflowService` call sites (one-shot step + persistent worker turn), best-effort persistence (`SaveAgentStreamBestEffortAsync`) and the `RepoWeaverDbContext` configuration are in place, covered by tests in `RepoWeaver.Tests/Ai/` (`AgentStreamCaptureTests`, `AgentStreamPersistenceTests`). Storage-only still holds: no UI surface or query API.

Persistence that stores the complete raw JSONL of each pi prompt send in two dedicated tables (`AgentStreams` header + `AgentStreamFrames`). Storage-only scope: no UI surface or query API with this change. Rationale first: streamed frames — thinking deltas, tool start/update/complete, response lines — were deliberately kept out of Logs and history so that what shows in the execution window's Logs section is exactly what lands as `WorkflowEventEntity` rows (workflow-level audit trail). That exclusion meant that, before this storage existed, a stream lived only in memory during its run: the live-stream tab consumes it once and nothing remains when the process exits. Crashes are where this hurts most — a dead pi's partial conversation, which is precisely the highest-value replay artifact for debugging, vanishes along with `Warnings` text that currently dies un-persisted inside exception messages.

## Granularity: what one "stream" row is

**One stream = one prompt send into pi.** Concretely: each one-shot agent step execution (reviewer runs, planner/documentation steps, worker retries in the fallback cycle) yields one row per attempt; on the persistent-session path, every rework round's `SendPrompt` turn yields its own row. This boundary coincides exactly with how frame routing is already windowed — progress handlers are attached/detached around each send — so capture windows and storage boundaries line up by construction. Rework rounds do not restate their context: a later attempt's stream carries only that turn's message, and the full conversation for one step is reconstructed by replaying its attempts in order (`AttemptNumber`) plus the frame tables themselves.

## Schema (two new tables — no existing table extended)

### AgentStreams — header row per prompt send

| Column | Shape | Why |
| --- | --- | --- |
| `Id` | Guid PK, generated default | codebase convention |
| `ProjectId` | Guid FK → Project entity | requested relation; cascade with children per existing conventions |
| `WorkflowRunId` | Guid FK + navigation → WorkflowRun entity | streams belong to a run and must be reachable from it |
| `StepDefinitionId` | **nullable** Guid, SetNull on delete, → WorkflowStepDefinitionEntity | step definitions are user-editable: renaming/deleting a definition row must not destroy audit history (veto point 1) |
| `PromptText` | max-length string, NOT NULL | the full prompt exactly as sent to pi — verbatim from a parameter already in scope at each call site. This is "the prompt used to start this stream" per send; rework rows carry their turn text honestly (see above) |
| `ModelName` | string | which model actually ran (`request.Model`), since step-definition defaults can drift — header row self-describes without a join |
| `AttemptNumber` | int, 0-based | orders rework rounds within one step; replay order key |
| `Success` | bool | outcome of the send; failed/cancelled sends **are** stored with whatever frames arrived before death |
| `StdErrTail` | max-length string, NULL-able | process stderr tail on failure — un-persisted today (veto point 2) |

Lookup indexes: `(ProjectId)`, `(WorkflowRunId)`; no uniqueness constraint is possible by design — multiple streams per step across attempts.

### AgentStreamFrames — one row per raw JSONL line

| Column | Shape | Why |
| --- | --- | --- |
| `Id` | Guid PK | convention |
| `AgentStreamId` | FK → header, cascade delete with parent | deleting a stream atomically deletes its frames; no orphans possible |
| `SequenceNo` | int, dense from 0 per stream | wire order = capture order (single reader task per session ⇒ inherently ordered); composite unique `(AgentStreamId, SequenceNo)` doubles as the replay-order index |
| `FrameType` | short string: `text_delta`, `thinking_delta`, tool events, response/agent-end family, fallback `raw` | tagged at the existing branch points in the session's line handler — zero new parsing logic downstream |
| `Payload` | max-length JSON text | **the verbatim line**, exactly what pi wrote to stdout; single source of truth — consumers re-parse from it and no derived duplicates are stored anywhere else |

Deliberate omissions: per-frame capture timestamps (wire order is authoritative — veto point 3), prompt digests, pre-parsed tool-argument extraction tables. `thinking_delta` runs thousands of rows for one chatty turn; that is the correct shape of full-stream storage and relational + sequence index handles it without compression.

## Capture path

Raw JSONL lines exist only inside the pi session's read loop — today the line reaches its handler, gets parsed into typed progress models, and the raw payload is dropped at the parse boundary (see [[Architecture/Pi Integration]]). The implementation taps that single point: each line is tagged with its `FrameType` at the branch it already hits in the session handler, then forwarded via a new optional per-session callback. Because one-shot sessions are created internally by the runtime service and never exposed to callers, every session opened by that service re-broadcasts frames onto a second class-level event — exact mirror of how "session pump events ride the same class-level Progress event" already works for typed frames. Callers subscribe/unsubscribe around each send at exactly two sites: the one-shot step execution (where progress handlers are added/removed today) and the persistent worker turn window (`+=` / `-=` around `SendPrompt`). A fresh per-send collector holds buffer + sequence counter; bounded memory by construction, since the buffer dies with its own send. Honest caveat carried over unchanged from the existing pattern: a shared service instance multiplexes broadcasts to whichever handler is attached — same pre-existing exposure as today's typed-Progress event for concurrent runs; this design makes it no worse and fixing it properly (per-run pump) stays out of scope by choice.

## Persistence timing

Each stream persists **immediately after its send returns**, on a short database-factory context, header + frames in one save — not batched at run end through the existing events-save block. Rationale: memory stays bounded per turn; a crash mid-workflow leaves every completed stream queryable; and failed sends (`Success = false`, partial frames) are stored too, which is exactly when this data matters most for post-mortem replay. The save itself runs best-effort inside its own guard — a storage failure must not mask the real outcome of the run (same discipline as issue-status updates that already swallow their exceptions by design).

## Provisioning & migration strategy

The application still creates schema with `EnsureCreated()` at startup (`Program.cs`), but an EF Migrations folder now exists (`src/Data/Migrations/` — `InitialCreate` plus the model snapshot). Consequence: fresh databases gain both tables automatically; existing dev/production databases do **not** grow them on upgrade, because `EnsureCreated()` is a no-op against an existing database and `Migrate()` is never called at runtime. Bridging an existing database is therefore still a manual step — either apply the migration out-of-band or recreate the database.

## Consequences & open sign-offs
## Consequences & resolved sign-offs

- **Storage-only scope.** No UI surface and no API query methods; consumers (replay views, debugging panes) follow as their own notes.
- **Veto point 1 — resolved as designed:** `StepDefinitionId` is nullable with SetNull delete behaviour (verified in `OnModelCreating`), so audit history survives user edits to step definitions.
- **Veto point 2 — resolved:** `StdErrTail` is kept on the header row; stderr from dead pi processes is persisted for crash post-mortems instead of dying in exception messages.
- **Veto point 3 — resolved:** no per-frame capture timestamps; wire order is authoritative for replay. Add only if latency analysis ever enters scope.

## Related Pages

[[Architecture/Pi Integration]] — where frames originate and how raw lines were previously dropped at the parse boundary.
[[Services/Workflow Service]] — hosts both call sites (one-shot execution, persistent worker turns) plus the immediate-persistence hook (`SaveAgentStreamBestEffortAsync`).
[[Database/DbContext]] — schema ownership: both table configurations live in `OnModelCreating` with every other one (eighteen entities in total).
[[Domain/EntitiesAndModels]] — carries the `AgentStreamEntity` / `AgentStreamFrameEntity` catalog entries; no paired model classes (storage-only, built directly at capture sites).
