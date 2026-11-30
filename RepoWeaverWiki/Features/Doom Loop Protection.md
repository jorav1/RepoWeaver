---
type: feature
status: current
tags:
  - feature
  - ai-readiness
aliases: []
---

# Doom-Loop Protection

**Status:** Implemented (detector, same-session recovery, exhaustion failure path, per-project settings + UI, tests).

## Overview

A Pi agent can get trapped in a repetitive behavior pattern — the same tool call over and over, the same build error, the same reasoning with no progress. Doom-loop protection watches the live event stream of every Pi-backed step, scores the repetition, and — on the persistent worker path — aborts the stuck turn **in the same Pi session** and sends a recovery prompt, without killing the process or losing the conversation context.

The core invariant it protects:

```text
LIVE EXECUTION STREAM != PERSISTED STEP OUTPUT
```

Streamed frames (thinking deltas, tool events, response lines) feed UI, logs and the detector — they never become the authoritative step output. Only a successfully completed turn's final assistant response does. An aborted turn returns `Success = false`, so its partial text can never be recorded as a successful result.

## Detection

`DoomLoopDetector` (`src/Services/DoomLoop/`) folds normalized progress events into five bounded per-signal readings. State is const-capped everywhere — a long-running session never accumulates the transcript.

| Signal | Evidence | Default threshold |
| --- | --- | --- |
| Repeated tool invocation | Consecutive streak of the same tool name + canonically-normalized args (key-sorted JSON, so formatting/key-order differences don't break the match). Only start frames count. | 4 identical calls |
| Repeated tool cycle | Best repeated period (≤ `CycleWindow` = 8 names) in a bounded 64-name history; consecutive full repetitions ending at the tail. | 3 full repeats |
| Repeated error | Failed tool results fingerprinted: lowercased, noise stripped (timestamps/dates, hex pointers, long digit runs), whitespace-collapsed, SHA-256 prefix. Consecutive same-fingerprint streak. | 3 identical failures |
| Similar reasoning | Streaming text/thinking deltas accumulate into an open block (prefix-truncated at 4096 chars); on close it is compared against up to 16 earlier blocks with word-bigram Dice similarity. Crossing the threshold counts one repeated block; a quiet close resets the counter. | Dice ≥ 0.8 |
| No meaningful progress | Tool-start timestamps pruned to a 90-second window; the in-window count is the reading. | 12 starts in window |

### Scoring — per-occurrence, no multi-signal gate

Each occurrence past a signal's firing point adds its penalty to the combined score: tool repeat +30, cycle +20, error +15, similarity +15, no-progress +15 (all configurable). The score is clamped at **95**. Bands: `<40` Normal, `40–69` Suspicious, `≥70` Critical (threshold configurable).

Two deliberate deviations from the original plan, both made during implementation:

* **No two-signal gate.** A single stuck signal can reach Critical on its own — a worker hammering one failing build, or a generation loop emitting one identical output, trips the loop without needing a second signal to co-fire. The per-occurrence accumulation *is* the conservatism: the first few repeats score nothing, and each extra repeat adds weight.
* **Five-minute decay.** If the raw score stops growing for five quiet minutes it decays to zero. A steady or shrinking score is not a loop; only sustained growth is. Growth restarts the clock.

Setting a penalty to zero silences that signal entirely (score, why-report and recovery evidence). Compaction (`compaction_start`) drops only the text-comparison state — old reasoning comparisons would be misleading after pi folds its context — while every other diagnostic survives untouched.

`DoomLoopAnalysis` carries the band plus the raw readings and a `SignalSummary` why-report (`Score: N` line, then one `- name` line per fired signal) used verbatim as recovery evidence and failure diagnostics.

## Where detection runs

One detector instance per step execution, fed on the **existing** progress pipeline — no second stdout reader.

* **One-shot steps** (planner, reviewer, documenter, custom): report-only. A one-shot process closes after its run and can't be aborted in-place, so tripping Critical logs one error line ("Report-only: one-shot steps cannot abort in-place") and the step completes or fails normally.
* **Persistent worker cycle**: full protection. The watchdog races each turn against the detector; on Critical it calls `AbortAsync` (pi's `{"type":"abort"}` — the ack guarantees pi is idle before the next prompt), then sends the recovery prompt through the same guarded path in the **same session**. Only milestone events reach the UI (detection, "Attempting automatic recovery (n/m)", "Recovery successful", exhaustion) — per-score updates stay out of the log stream.

## Recovery & exhaustion

* First intervention uses the gentle redirect (`GetDoomLoopRecoveryPrompt`); the second and any later one escalate to the stronger prompt (`GetDoomLoopRecoveryPromptStrong`) that names the repeat and demands a fundamentally different strategy. Both embed the detector's own fired-signal bullets as evidence, so the prompt always matches what actually tripped the loop.
* The budget is `MaximumAutomaticInterventions` (default 2; 0 = detect-and-report only). After each intervention the detector resets — the aborted loop's evidence is stale, a *new* loop must re-trip from zero.
* Budget exhausted → `DoomLoopExhaustedException` with stop reason **`doom-loop-exhausted`** and the final reading attached. It routes through the existing workflow failure path: the run is marked Failed with the why-report as its summary, no partial output is persisted as success, and a normal retry of the issue opens a **fresh** Pi session — never the exhausted one.

Recovery and workflow retry stay separate mechanisms: recovery reuses the session and context; retry discards both.

## Configuration

Per-project row `DoomLoopSettingsEntity` (unique index on `ProjectId`, cascade with the project) exposed in project settings under [[UI/Architecture|Settings]] via `DoomLoopDetectorSettingsView`: master switch (`Enabled`), intervention budget, critical threshold, and the five per-signal penalties. Defaults mirror the detector's built-in behavior, so a fresh project behaves identically until the user changes something. Legacy projects without a saved row fall back to enabled + defaults. Persisted through [[Services/Settings Service]] (`GetDoomLoopSettingsAsync` / `UpdateDoomLoopSettingsAsync`); created automatically on new projects by [[Services/Project Service]].

## Testing

`RepoWeaver.Tests/DoomLoopDetectorTests.cs` (23 tests) covers each signal, scoring bands, decay, reset and bounded state with an injectable clock; `DoomLoopRecoveryPromptBuilderTests.cs` covers gentle-vs-strong selection and evidence extraction.

## Related

* [[Architecture/Pi Integration]] — the RPC session whose abort command makes same-session recovery possible.
* [[Services/Workflow Service]] — hosts both integration points (one-shot report-only, persistent worker watchdog).
* [[Database/DbContext]] — the `DoomLoopSettings` table configuration.
* [[Domain/EntitiesAndModels]] — `DoomLoopSettingsEntity` / `DoomLoopSettingsModel`.
* [[Features/Issue Context Enrichment]] — another execution-safety feature on the same issue pipeline.
