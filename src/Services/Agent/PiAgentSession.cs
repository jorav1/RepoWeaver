using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

/// <summary>
/// One open pi process speaking the JSONL RPC protocol (<c>--mode rpc</c>). Each SendPromptAsync call is one
/// agent turn inside the SAME session: prior prompts stay in context, so a rework turn only needs to carry the
/// reviewer's report instead of repeating the whole original prompt. The process stays open after each turn;
/// dispose closes it.
/// </summary>
public sealed class PiAgentSession : IAgentSession
{
    private readonly Process _process;
    private readonly Task _pumpTask;
    private readonly Action<AgentProgressEventModel> _reportProgress;
    // Raw-frame capture for stream persistence — one JSONL line + short label per wire position. Null = off.
    private readonly Action<string, string>? _onRawFrame;
    private readonly string _model;
    private readonly AgentType _agentType;

    // Semaphore for the shared stdin writer; a lock can't span awaits, so this one is async-aware. Stderr log uses its own plain gate below.
    private readonly System.Threading.SemaphoreSlim _stdinLock = new(1);
    private readonly object _stderrGate = new();

    // Current turn's completion plumbing, set before the prompt is written so a fast reply can never race it. Single-flight by design: one turn at a time.
    private volatile TurnState? _turn;
    // Last assistant text seen on this process — only read after that same turn has settled (agent_end precedes agent_settled in the stream).
    private volatile string? _lastAssistantText;

    // pi's own rejection reason from the response frame (error property) — surfaced by SessionFailed so a live failure is diagnosable.
    private volatile string _lastResponseError = "";

    // Abort ack for the in-flight AbortAsync call — set before the abort line is written so a fast ack can't race it. pi only emits this once the session is idle again.
    private volatile TaskCompletionSource<bool>? _abortAck;

    private int _requestCounter = 0;   // single writer, no Interlocked needed.
    private bool _disposed;
    private int _exitCode = -1;        // diagnostic only: set at process death, read for result text.
    private readonly StringBuilder _stderrLog = new();
    private const int MaxStderrChars = 64 * 1024;

    public PiAgentSession(Process process, Action<AgentProgressEventModel> reportProgress, string model, AgentType agentType, Action<string, string>? onRawFrame = null)
    {
        _process = process;
        _onRawFrame = onRawFrame;
        _reportProgress = reportProgress;
        _model = model;
        _agentType = agentType;
        _process.ErrorDataReceived += (_, e) => AppendStderr(e.Data);
        _process.BeginErrorReadLine();

        // Reader pump owns the stdout lifetime; EOF/error ends it and finalizes any in-flight turn.
        _pumpTask = Task.Run(PumpAsync);
    }

    public async Task<AgentExecutionResultModel> SendPrompt(string message, CancellationToken cancellationToken)
    {
        if (_disposed || _process.HasExited)
            return SessionFailed("already disposed/exited");

        var turn = new TurnState();
        _lastResponseError = "";   // single-flight: never surface a prior turn's rejection on this one.
        turn.SawUsage = false;     // usage rides with the frames of THIS send only (the agent_end below fills it in).
        // Must be visible BEFORE the prompt line is written so a fast response can't race it.
        _turn = turn;

        string line = JsonSerializer.Serialize(new
        {
            type = "prompt",
            id = $"req-{++_requestCounter}",
            message,
        });
        if (!await WriteLineAsync(line))
            return SessionFailed("stdin write failed (pipe closed)");

        // The prompt is live now — surface it in the stream at its moment, same gate as steering delivery.
        _reportProgress(new AgentProgressEventModel { Message = message, Stage = WorkflowStage.None, EventType = WorkflowEventType.Log, AgentType = _agentType, Activity = AgentActivity.PromptSent, Success = true });

        bool accepted = await WaitOrThrowIfCancelled(turn.Accepted.Task, cancellationToken);
        if (!accepted)
            return SessionFailed("pi rejected the prompt or exited before acknowledging");

        bool settledOk = await WaitOrThrowIfCancelled(turn.Settled.Task, cancellationToken);
        if (turn.Aborted)
            return SessionAborted();   // aborted in-place — partial text/tool output is live-stream only and must not become step output, even if pi still emitted agent_end with it.
        if (!settledOk || !turn.SawAgentEnd)
            return SessionFailed("run ended without agent_end / process gone mid-run");

        // Nullable by design: a completed run whose provider reported no usage (or none we could parse) surfaces null rather than a false zero.
        var sawUsage = turn.SawUsage;
        return new AgentExecutionResultModel
        {
            Success = true,
            RawOutput = _lastAssistantText ?? "",
            Model = _model,
            InputTokens = sawUsage ? turn.InputTokens : null,
            OutputTokens = sawUsage ? turn.OutputTokens : null,
        };
    }

    /// <summary>Queues a steering message for the live turn (delivered after its current tool calls, before the next LLM call). True iff it reached stdin.</summary>
    public async Task<bool> SteerAsync(string message)
    {
        if (_disposed || _process.HasExited)
            return false;   // no live process to steer.

        string line = JsonSerializer.Serialize(new { type = "steer", message });
        bool delivered = await WriteLineAsync(line);

        // Surface the steering text in the live stream at the moment it actually reaches pi's stdin (delivered after the turn's current tool calls).
        if (delivered)
            _reportProgress(new AgentProgressEventModel { Message = message, Stage = WorkflowStage.None, EventType = WorkflowEventType.Log, AgentType = _agentType, Activity = AgentActivity.Steer, Success = true });

        return delivered;
    }

    /// <summary>Aborts the current pi operation in-place: sends {"type":"abort"} and waits for pi's ack, which only arrives once the session is idle again. The process and session stay alive for a follow-up prompt — nothing is killed or re-created. True iff the abort was delivered and acknowledged.</summary>
    /// <remarks>Doom-loop recovery (ticket #14) builds on this: detect (IDoomLoopDetector) → AbortAsync (this) → wait-for-idle (the ack already guarantees it) → send the IDoomLoopRecoveryPromptBuilder prompt via SendPrompt, all in this same session. That orchestration is intentionally NOT wired here yet.</remarks>
    public async Task<bool> AbortAsync(CancellationToken cancellationToken)
    {
        if (_disposed || _process.HasExited)
            return false;   // no live process to abort.

        var ack = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _abortAck = ack;   // visible BEFORE the write so a fast ack can't race it.
        // Mark the in-flight turn so its SendPrompt returns an aborted result — its partial text/tool output must not become step output even if pi still emits agent_end with it. A turn that already settled keeps its valid result.
        var inFlightTurn = _turn;
        if (inFlightTurn != null && !inFlightTurn.Settled.Task.IsCompleted)
            inFlightTurn.Aborted = true;

        string line = JsonSerializer.Serialize(new { type = "abort" });
        bool delivered = await WriteLineAsync(line);
        if (!delivered)
        {
            _abortAck = null;
            return false;   // stdin closed — nothing was sent.
        }

        // Surface the abort in the live stream at its moment, same gate as steering/prompt delivery.
        _reportProgress(new AgentProgressEventModel { Message = "Aborted current operation.", Stage = WorkflowStage.None, EventType = WorkflowEventType.Log, AgentType = _agentType, Activity = AgentActivity.Abort, Success = true });

        try
        {
            // pi's abort handler waits for the session to become idle before emitting the ack, so this is the "ready for the next prompt" signal.
            return await WaitOrThrowIfCancelled(ack.Task, cancellationToken);
        }
        finally
        {
            _abortAck = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;

        // Closing stdin sends EOF — the RPC REPL ends on closed input. Bounded wait, then hard-kill as backstop.
        try
        {
            await _stdinLock.WaitAsync();
            _process.StandardInput.Close();
        }
        catch (Exception) { /* already gone */ }
        finally
        {
            if (_stdinLock.CurrentCount == 0)
                _stdinLock.Release();
        }

        await Task.WhenAny(_pumpTask, Task.Delay(5000));   // ponytail: 5s is generous for a clean EOF exit; the RPC spec has no shutdown command.
        if (!_process.HasExited)
        {
            try { _process.Kill(true); } catch (Exception) { /* already gone */ }
        }
    }

    /// <summary>Writes one LF-terminated JSON line to stdin.</summary>
    private async Task<bool> WriteLineAsync(string jsonLine)
    {
        bool acquired;
        try
        {
            acquired = await _stdinLock.WaitAsync(Timeout.Infinite);
        }
        catch (Exception)
        {
            return false;
        }

        if (!acquired)   // never expected: no other holder besides a race on dispose.
            return false;

        try
        {
            // Raw bytes: StreamWriter would emit an encoding preamble (UTF-8 BOM) that pi's JSONL parser rejects as "Unexpected token '﻿'".
            byte[] bytes = Encoding.UTF8.GetBytes(jsonLine + "\n");
            await _process.StandardInput.BaseStream.WriteAsync(bytes, CancellationToken.None);
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            _stdinLock.Release();
        }

        return true;
    }

    private async Task PumpAsync()
    {
        try
        {
            string? line;
            while ((line = await _process.StandardOutput.ReadLineAsync()) != null)
                HandleLine(line.Trim());
        }
        catch (IOException)   // process gone / stream error — normal at exit.
        {
        }
        finally
        {
            ProcessGone();
        }
    }

    private void HandleLine(string line)
    {
        if (line.Length == 0)
            return;

        System.Text.Json.JsonElement root;
        try { using var doc = JsonDocument.Parse(line); root = doc.RootElement.Clone(); }   // Clone: the element must outlive the pooled document, which dies at end-of-try.
        catch (JsonException)   // not a protocol frame — surface it as one log line and move on.
        {
            _onRawFrame?.Invoke("raw", line);
            _reportProgress(new AgentProgressEventModel { Message = line, Stage = WorkflowStage.None, EventType = WorkflowEventType.Log, AgentType = _agentType, Success = true });
            return;
        }

        {
            var typeProp = root.GetProperty("type");
            string? type = typeProp.GetString();
            // Stream capture — tagged at the same wire position as the parse above (raw frame + label).
            _onRawFrame?.Invoke(FrameLabel(type, root), line);
            switch (type)
            {
                case "response":   // prompt accepted/rejected for the in-flight turn, OR the ack of an in-flight abort.
                    bool success = root.TryGetProperty("success", out var sProp) && sProp.GetBoolean();
                    string? command = root.TryGetProperty("command", out var cmdProp) ? cmdProp.GetString() : null;
                    if (command == "abort")
                    {
                        _abortAck?.TrySetResult(success);   // pi's abort handler waits for idle before responding — this ack means the session is ready again.
                        break;
                    }
                    if (!success && root.TryGetProperty("error", out var errProp))
                        _lastResponseError = errProp.GetString() ?? "";   // pi's own rejection reason — SessionFailed surfaces it.
                    _turn?.Accepted.TrySetResult(success);
                    break;

                case "agent_end":   // carries every message generated by this run — last assistant text is the round's answer (authoritative per protocol).
                    if (!root.TryGetProperty("messages", out var agentEndMessages)) break;   // Drift in frame shape — without SawAgentEnd, SendPrompt fails rather than returning prior-round text as this round's answer.
                    _lastAssistantText = ExtractLastAssistantText(agentEndMessages);
                    (long inputTokens, long outputTokens) = SumUsage(agentEndMessages);   // every assistant message carries its own provider usage; the send total is their sum.
                    if (_turn != null)
                    {
                        _turn.SawAgentEnd = true;
                        _turn.InputTokens = inputTokens;
                        _turn.OutputTokens = outputTokens;
                        _turn.SawUsage = inputTokens > 0 || outputTokens > 0;
                    }
                    break;

                case "message_end":   // one per completed assistant message — report its usage now so the UI counts grow every turn, not just at send end.
                    if (root.TryGetProperty("message", out var meMsg) &&
                        meMsg.TryGetProperty("role", out var meRole) && meRole.GetString() == "assistant" &&
                        meMsg.TryGetProperty("usage", out var meUsage))
                    {
                        long inTok = meUsage.TryGetProperty("input", out var mi) ? mi.GetInt64() : 0;
                        long outTok = meUsage.TryGetProperty("output", out var mo) ? mo.GetInt64() : 0;
                        ReportUsage(inTok, outTok);
                    }
                    break;

                case "agent_settled":   // full run over: no retry/compaction/follow-up will continue on its own — unblock the caller (tokens already reported per message_end).
                    _turn?.Settled.TrySetResult(true);
                    break;

                case "message_update":   // streaming deltas only — the final text comes from agent_end, not reassembled here.
                    if (root.TryGetProperty("assistantMessageEvent", out var evt) && evt.TryGetProperty("type", out var evType))
                    {
                        switch (evType.GetString())
                        {
                            case "text_delta":   // streamed assistant text as it arrives.
                                ReportDelta(AgentActivity.Text, evt);
                                break;

                            case "thinking_delta":   // reasoning content — straight to the C# side so a run is watchable live.
                                ReportDelta(AgentActivity.Thinking, evt);
                                break;
                        }
                    }

                    break;

                case "extension_ui_request":   // headless sessions can't answer select/confirm/input dialogs — dismissing keeps a chatty extension from stalling the agent (it receives undefined/false). Fire-and-forget variants ignore our reply harmlessly.
                    if (root.TryGetProperty("id", out var reqIdProp))
                        _ = WriteLineAsync(JsonSerializer.Serialize(new { type = "extension_ui_response", id = reqIdProp.GetString(), cancelled = true }));
                    break;

                case "tool_execution_start" or "tool_execution_update" or "tool_execution_end":   // tools begin / stream accumulated output / complete — typed for the C# side.
                    ReportTool(root, type == "tool_execution_start" ? AgentActivity.ToolStarted : (type == "tool_execution_update" ? AgentActivity.ToolUpdate : AgentActivity.ToolCompleted));
                    break;

                case "compaction_start" or "compaction_end":   // pi folding session context — surface start/end so the live stream shows when history was compacted.
                    ReportCompaction(type == "compaction_start" ? AgentActivity.CompactionStarted : AgentActivity.CompactionEnded, root);
                    break;

                default:   // turn_start, auto_retry_* etc. — no UI or state need for these in this flow.
                    break;
            }
        }
    }

    /// <summary>Labels one parsed pi frame for stream capture — mirrors the switch above's sub-type / tool-name reads.</summary>
    private static string FrameLabel(string? topType, JsonElement root)
    {
        if (topType == null || topType.Length == 0)
            return "unknown";

        if (topType == "message_update" && root.TryGetProperty("assistantMessageEvent", out var ame) && ame.TryGetProperty("type", out var evSub))
        {
            string? sub = evSub.GetString();
            return string.IsNullOrEmpty(sub) ? topType : $"{topType}.{sub}";
        }

        if (topType.StartsWith("tool_execution") && root.TryGetProperty("toolName", out var toolProp) && toolProp.GetString() is { Length: > 0 } name)
            return name;   // the frame's own tool identity — start/update/end of one tool share it.

        return topType;
    }

    /// <summary>Reports one streamed delta chunk (assistant text or thinking) as a typed progress event.</summary>
    private void ReportDelta(AgentActivity activity, JsonElement assistantMessageEvent)
    {
        string? delta = assistantMessageEvent.TryGetProperty("delta", out var dProp) ? dProp.GetString() : null;
        if (!string.IsNullOrEmpty(delta))
            _reportProgress(new AgentProgressEventModel { Message = delta, Stage = WorkflowStage.None, EventType = WorkflowEventType.Log, AgentType = _agentType, Activity = activity, ProgressType = AgentProgressType.Streaming, Success = true });
    }

    /// <summary>Rides one assistant message's token counts on a UsageReported progress event — counters only, no content delta. Called per completed message (message_end).</summary>
    private void ReportUsage(long inputTokens, long outputTokens)
    {
        _reportProgress(new AgentProgressEventModel
        {
            Activity = AgentActivity.UsageReported,
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            Stage = WorkflowStage.None,
            EventType = WorkflowEventType.Log,
            Success = true,
        });
    }

    /// <summary>Sum provider usage across every assistant message in an agent_end payload (one LLM response per tool-loop round; the send total is their sum). Messages without a usage block contribute nothing.</summary>
    private static (long Input, long Output) SumUsage(JsonElement messagesArray)
    {
        long input = 0;
        long output = 0;

        foreach (JsonElement m in messagesArray.EnumerateArray())
        {
            string? role = m.TryGetProperty("role", out var rProp) ? rProp.GetString() : null;
            if (role != "assistant" || !m.TryGetProperty("usage", out var usage))
                continue;   // user/toolResult rows carry no provider usage for this send.

            if (usage.TryGetProperty("input", out var inProp))
                input += inProp.GetInt64();
            if (usage.TryGetProperty("output", out var outProp))
                output += outProp.GetInt64();
        }

        return (input, output);
    }

    /// <summary>Surfaces one compaction_* frame as a typed progress event — the live stream shows when pi folded session context.</summary>
    private void ReportCompaction(AgentActivity activity, JsonElement root)
    {
        string message;

        if (activity == AgentActivity.CompactionStarted)
        {
            string reason = root.TryGetProperty("reason", out var rProp) ? rProp.GetString() ?? "" : "";
            message = reason.Length > 0 ? $"Compaction started ({reason})." : "Compaction started.";
        }
        else if (root.TryGetProperty("errorMessage", out var errProp))
            message = $"Compaction failed: {errProp.GetString()}";
        else if (root.TryGetProperty("aborted", out var abProp) && abProp.GetBoolean())
            message = "Compaction aborted.";
        else
        {
            string tokens = "";
            if (root.TryGetProperty("result", out var res) && res.ValueKind == JsonValueKind.Object)
            {
                long before = res.TryGetProperty("tokensBefore", out var tb) ? tb.GetInt64() : 0;
                long after = res.TryGetProperty("estimatedTokensAfter", out var ta) ? ta.GetInt64() : 0;
                if (before > 0 || after > 0)
                    tokens = $" ({before} → ~{after} tokens)";
            }

            bool willRetry = root.TryGetProperty("willRetry", out var wrProp) && wrProp.GetBoolean();
            message = "Compaction finished" + tokens + (willRetry ? "; retrying prompt." : ".");
        }

        _reportProgress(new AgentProgressEventModel { Message = message, Stage = WorkflowStage.None, EventType = WorkflowEventType.Log, AgentType = _agentType, Activity = activity, Success = true });
    }

    /// <summary>Reports one tool_execution_* frame as a typed progress event (tool name + streamed text when the frame carries it).</summary>
    private void ReportTool(JsonElement root, AgentActivity activity)
    {
        string? toolName = root.TryGetProperty("toolName", out var tProp) ? tProp.GetString() : null;

        // Tool input rides on the frames pi send it with (start/update per docs/rpc.md); serialized here so protocol JSON never crosses out of this layer.
        string? argsJson = root.TryGetProperty("args", out var aProp) ? JsonSerializer.Serialize(aProp) : null;

        // start has no output yet; update streams partialResult.content, end the final result.content.
        string contentText = "";
        bool isError = false;
        if (activity == AgentActivity.ToolUpdate && root.TryGetProperty("partialResult", out var pr) && pr.TryGetProperty("content", out var pc))
            contentText = JoinContentBlocks(pc);
        else if (activity == AgentActivity.ToolCompleted)
        {
            isError = root.TryGetProperty("isError", out var errProp) && errProp.GetBoolean();
            if (root.TryGetProperty("result", out var res) && res.TryGetProperty("content", out var rc))
                contentText = JoinContentBlocks(rc);
        }

        _reportProgress(new AgentProgressEventModel { Message = contentText, Stage = WorkflowStage.None, EventType = isError ? WorkflowEventType.Error : WorkflowEventType.Log, AgentType = _agentType, Activity = activity, ToolName = toolName, ToolArgsJson = argsJson, Success = !isError });
    }

    /// <summary>Joins the text blocks of a pi content array (assistant messages and tool results share this shape).</summary>
    private static string JoinContentBlocks(JsonElement contentArray)
    {
        var sb = new StringBuilder();
        foreach (JsonElement block in contentArray.EnumerateArray())   // contents are arrays of typed blocks; keep text items only.
        {
            string? bType = block.TryGetProperty("type", out var tProp) ? tProp.GetString() : null;
            if (bType != "text" || !block.TryGetProperty("text", out var textProp))
                continue;

            string blockText = textProp.GetString() ?? "";
            if (!string.IsNullOrEmpty(blockText))
            {
                if (sb.Length > 0)
                    sb.Append('\n');
                sb.Append(blockText);
            }
        }

        return sb.ToString();
    }

    /// <summary>Joins the text blocks of the LAST assistant message among an agent_end payload (authoritative answer for that run).</summary>
    private static string? ExtractLastAssistantText(JsonElement messagesArray)
    {
        JsonElement last = default;
        bool found = false;
        foreach (JsonElement m in messagesArray.EnumerateArray())   // agent_end carries the run's full message array; keep only the final assistant text.
        {
            if (!m.TryGetProperty("role", out var rProp))
                continue;

            string role = rProp.GetString() ?? "";
            if (role == "assistant")
            {
                last = m;
                found = true;
            }
        }

        if (!found)
            return null;

        // Shape drift guard: some runs may not carry blocks we can use.
        if (!last.TryGetProperty("content", out var contentArray))
            return "";

        return JoinContentBlocks(contentArray);
    }

    private AgentExecutionResultModel SessionFailed(string reason)
    {
        string exitNote;
        if (_exitCode >= 0)
            exitNote = $" with code {_exitCode}";
        else
            exitNote = "";
        var stderrTail = StderrTail();
        string responseError = _lastResponseError;
        string rawOutput = $"{reason};{(responseError.Length > 0 ? $" pi said: {responseError}. " : "")}worker session process exited{exitNote} before this turn completed.";

        // Surface the failure in the live RPC stream at its moment, not just on the result object — every failed send routes through here.
        _reportProgress(new AgentProgressEventModel { Message = string.IsNullOrEmpty(stderrTail) ? rawOutput : $"{rawOutput}\n{stderrTail}", Stage = WorkflowStage.None, EventType = WorkflowEventType.Error, AgentType = _agentType, Activity = AgentActivity.Error, Success = false });

        return new AgentExecutionResultModel
        {
            Success = false,
            RawOutput = rawOutput,
            Model = _model,
            Warnings = string.IsNullOrEmpty(stderrTail) ? [] : [stderrTail],
        };
        
    }

    /// <summary>Result for a turn aborted in-place (doom-loop recovery). The session is still alive — no exit code or stderr to report. The partial assistant text and tool output that streamed during this turn are live-stream only; RawOutput carries just this note, never the partial text, so it can't be persisted as the step's authoritative output.</summary>
    private AgentExecutionResultModel SessionAborted()
    {
        string rawOutput = "Turn aborted in-place; partial output discarded (live stream only).";
        return new AgentExecutionResultModel
        {
            Success = false,
            Aborted = true,
            RawOutput = rawOutput,
            Model = _model,
        };
    }

    private string StderrTail()
    {
        lock (_stderrGate)
            return _stderrLog.Length == 0 ? "" : _stderrLog.ToString();
    }

    private void AppendStderr(string? data)
    {
        if (data is null or "")
            return;

        lock (_stderrGate)
        {
            // keep only the tail so a chatty process can't grow memory without bound.
            _stderrLog.AppendLine(data);
            if (_stderrLog.Length > MaxStderrChars)
                _stderrLog.Remove(0, _stderrLog.Length - MaxStderrChars);
        }
    }

    private void ProcessGone()
    {
        if (_process.HasExited)
            try { _exitCode = _process.ExitCode; } catch (InvalidOperationException) { /* diagnostic only */ }
        var turn = _turn;   // in-flight turn, if any: fail it so the caller gets a result instead of hanging.
        _turn = null;
        _abortAck?.TrySetResult(false);   // abort ack never coming — the process is gone, so an in-flight AbortAsync must not hang.
        if (turn != null)
        {
            turn.Accepted.TrySetResult(false);
            turn.Settled.TrySetResult(false);
        }
    }

    /// <summary>Completes the given task normally, or throws OperationCanceledException when ct fires first.</summary>
    private static async Task<T> WaitOrThrowIfCancelled<T>(Task<T> task, CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled)
            return await task;

        var winner = await Task.WhenAny(task, Task.Delay(Timeout.Infinite, cancellationToken));
        await winner;   // re-throws OperationCanceledException when the cancel side won.
        return (T)await task;
    }

    private sealed class TurnState
    {
        public volatile bool SawAgentEnd;
        // Set by AbortAsync when this in-flight turn is aborted in-place. SendPrompt must then return an aborted result so the turn's partial text/tool output never becomes step output — even if pi still emits agent_end carrying that partial text.
        public volatile bool Aborted;
        // One send's summed provider usage (filled at agent_end, read after settle); SawUsage gates reporting — a run the provider never counted reports none.
        public long InputTokens;   // pump-task writes, single reader-after-settle: same ordering guarantee as RawOutput above.
        public long OutputTokens;
        public bool SawUsage;
        public readonly TaskCompletionSource<bool> Accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource<bool> Settled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
