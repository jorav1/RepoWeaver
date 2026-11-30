---
type: architecture
status: current
tags: [architecture]
aliases: []
---

# Pi Integration

RepoWeaver utilizes a process-based execution model for its AI agent interactions, primarily through the **Pi CLI**. This approach ensures high isolation and prevents state leakage between most stages of a workflow — with one deliberate exception: the Worker's retry loop, which runs inside one live session (see Persistent Session Mode).

## Process Runner Model

There is no resident in-process or socket-based AI host — and no legacy print/piped launch path left either: **every** spawn is `pi --model {Model} --mode rpc --no-session`. One-shot stages get a dedicated short-lived RPC session that closes after their single turn; only the Worker's retry loop keeps its process open across turns (see Persistent Session Mode). Every prompt crosses stdin as JSONL — one send per step, or another rework round for an already-open conversation.

### Key Benefits

* **Isolation**: Each agent starts with a fresh environment, ensuring that context from one stage (e.g., Planning) does not bleed into another (e.g., Coding).
* **Statelessness**: The orchestrator treats each agent execution as an independent task. It provides the necessary artifacts via `WorkflowContext` and receives a structured result back.
* **Visibility**: stdout/stderr are read line-by-line as progress events (`Progress`), which feed both the high-level UI panels and the per-run workflow execution window.

## Execution Flow

1. The **Orchestrator** prepares an `AgentExecutionRequestModel`.
2. `PiProcessService` spawns a new OS process for the Pi CLI — always with ``--mode rpc --no-session`` (pi writes no session files to disk; in-step continuity lives only in-process).
3. Every prompt goes over stdin as JSONL: one-shot steps send their full text and close, worker retries append turns into an open conversation.
4. Each step's final assistant text is saved back into the `WorkflowContext` artifact bag.

## Persistent Session Mode (Worker retries)

Why: when a Reviewer REJECTS an implementation, re-sending the *whole* original prompt plus appended reports to a brand-new process wastes context and drifts. The Worker therefore keeps its Pi CLI process open across all attempts of one issue (`--mode rpc`, JSONL over stdin/stdout): every retry is just another **prompt turn** into the still-live conversation, so plan text, earlier work, and prior reviewer reports stay in session history for free.

Lifecycle (one live worker per issue cycle):

* Session opens before attempt 1 via `IPersistentAgentRuntime.OpenSession` — no prompt sent yet; first round carries the original worker prompt as turn one.
* A REJECTED verdict does **not** close the Worker: only that pass's Reviewer process closes, and its report is fed back *as a turn into the open session*.
* The session is closed exactly once at cycle end — approval, retry-cap exhaustion (`finally`), or any failure — so no process outlives its issue.

Capability detection: `WorkflowService` dispatches by interface cast — runtimes implementing `IPersistentAgentRuntime` take this path; everything else falls back to the legacy loop with **identical** cap and reporting semantics (re-spawn per attempt, original prompt + prior verdicts appended). The distinction is about *who may keep a process open across turns*, not protocol: internally every send rides JSONL over `--mode rpc`.

## Related Pages

* [[Architecture/Overview]] — General architectural philosophy.
* [[Services/Workflow Service]] — Orchestrates the pipeline of agent calls (one-shot steps + worker session cycle).
* [[Database/Agent Stream Storage]] — stores the complete raw JSONL of each prompt send: one header row plus child frames, saved best-effort immediately after every send returns.
