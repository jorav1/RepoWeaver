using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Services;
using RepoWeaver.Models;
using Xunit;
using RepoWeaver.ViewModels;

namespace RepoWeaver.Tests;

// Drives a real PiAgentSession pump over scripted pi RPC frames (shapes per docs/rpc.md) — no model, no network. POSIX shell only: the stand-in process is `cat` of a temp file.
public class PiRpcStreamingTests
{
    // One full run: text/thinking deltas, an ok tool with streamed output + one failing tool end, then agent_end carrying ONLY the final assistant text (a thinking block must NOT leak into it).
    private static readonly string[] Frames =
    [
        """{"type":"response","success":true}""",

        """{"type":"message_update","assistantMessageEvent":{"type":"text_delta","delta":"Hello"}}""",
        """{"type":"message_update","assistantMessageEvent":{"type":"thinking_delta","delta":"I should inspect first."}}""",

        """{"type":"tool_execution_start","toolCallId":"c-read","toolName":"read","args":{"path":"f.txt"}}""",
        """{"type":"tool_execution_update","toolCallId":"c-read","toolName":"read","partialResult":{"content":[{"type":"text","text":"file body so far"}]}}""",
        """{"type":"tool_execution_end","toolCallId":"c-read","toolName":"read","result":{"content":[{"type":"thinking"},{"type":"text","text":"full file text"}]},"isError":false}""",

        """{"type":"tool_execution_start","toolCallId":"c-bash","toolName":"bash"}""",
        """{"type":"tool_execution_end","toolCallId":"c-bash","toolName":"bash","isError":true,"result":{"content":[{"type":"text","text":""}]}}""",

        """{"type":"agent_end","willRetry":false,"messages":[{"role":"user"},{"role":"assistant","content":[{"type":"thinking","text":"hidden reasoning"},{ "type":"text","text":"FINAL ANSWER"}]}]}""",
        """{"type":"agent_settled"}"""   // settles the turn — SendPrompt returns here.
    ];

    [Fact]
    public async Task Pump_TranslatesStreamFrames_AndReturnsOnlyFinalAssistantText()
    {
        string framesPath = Path.Combine(Path.GetTempPath(), $"pw-pump-{Guid.NewGuid():N}.jsonl");
        File.WriteAllLines(framesPath, Frames);   // file order == pump processing order: deterministic.

        // All three streams redirected — the session pump reads stdout AND subscribes to stderr, exactly like a real pi launch.
        // Stand-in protocol: accept one prompt line from stdin (like pi's response ack), then stream the scripted frames and exit.
        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = $"-c \"read -r _; cat '{framesPath}'\"", RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the scripted stand-in pi process.");

        var events = new List<AgentProgressEventModel>();   // single pump thread appends in frame order — no lock needed.
        var session = new PiAgentSession(process, ev => events.Add(ev), "test-model", AgentType.Planner);

        try
        {
            // Act: one turn through the real pump — response#1 is accepted, agent_settled settles; RawOutput must be last-assistant-text only.
            // Concrete SendPrompt has no default token (defaults live on the interface) — pass it explicitly.
            var result = await session.SendPrompt("scripted turn", System.Threading.CancellationToken.None);
            Assert.True(result.Success);
            Assert.Equal("FINAL ANSWER", result.RawOutput);   // §5/§6: thinking + tool output never become the step's saved text.

            var seen = events.Select(e => (e.Activity, e.Message, e.ToolName)).ToArray();
            Assert.Equal(
                [
                    // A prompt actually written to stdin rides the first event — before any frame can arrive.
                    (AgentActivity.PromptSent, "scripted turn", null),

                    (AgentActivity.Text, "Hello", null),
                    (AgentActivity.Thinking, "I should inspect first.", null),
                    (AgentActivity.ToolStarted, "", "read"),
                    (AgentActivity.ToolUpdate, "file body so far", "read"),   // accumulated partial output.
                    (AgentActivity.ToolCompleted, "full file text", "read"),  // thinking block inside result skipped by JoinContentBlocks.
                    (AgentActivity.ToolStarted, "", "bash"),
                    (AgentActivity.ToolCompleted, "", "bash"),               // isError:true — empty content joined to "".
                ],
                seen);

            var failingEnd = events.Single(e => e.Activity == AgentActivity.ToolCompleted && e.Success == false);
            Assert.Equal(WorkflowEventType.Error, failingEnd.EventType);   // failed tool rides as an Error event with Success=false.

            var okDelta = events.First();
            Assert.True(okDelta.Success);                                 // plain streaming chunks stay positive Log lines.

            // Tool input rides byte-identical where the frame carried it and stays null on frames that didn't.
            Assert.Equal("{\"path\":\"f.txt\"}", events.Single(e => e.Activity == AgentActivity.ToolStarted && e.ToolName == "read").ToolArgsJson);
            Assert.Null(events.Single(e => e.Activity == AgentActivity.ToolStarted && e.ToolName == "bash").ToolArgsJson);   // that frame carries no args — null, not a throw.
        }

 
 
 
 
 
 finally
        {
            await session.DisposeAsync();
            File.Delete(framesPath);
        }
    }

    // Per-turn token reporting: one UsageReported per completed assistant message (message_end), NOT one at settle.
    [Fact]
    public async Task Pump_ReportsUsagePerCompletedMessage_NotAtSettle()
    {
        string[] frames =
        [
            """{"type":"response","success":true}""",

            """{"type":"message_end","message":{"role":"assistant","usage":{"input":100,"output":20}}}""",
            """{"type":"message_end","message":{"role":"assistant","usage":{"input":300,"output":40}}}""",

            """{"type":"agent_end","messages":[{"role":"assistant","content":[{"type":"text","text":"one"}],"usage":{"input":100,"output":20}},{"role":"assistant","content":[{"type":"text","text":"two"}],"usage":{"input":300,"output":40}}]}""",
            """{"type":"agent_settled"}"""
        ];

        string framesPath = Path.Combine(Path.GetTempPath(), $"pw-usage-{Guid.NewGuid():N}.jsonl");
        File.WriteAllLines(framesPath, frames);

        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = $"-c \"read -r _; cat '{framesPath}'\"", RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the scripted stand-in pi process.");

        var events = new List<AgentProgressEventModel>();
        var session = new PiAgentSession(process, ev => events.Add(ev), "test-model", AgentType.Planner);

        try
        {
            var result = await session.SendPrompt("usage turn", System.Threading.CancellationToken.None);
            Assert.True(result.Success);

            // One UsageReported per completed assistant message — two turns here, so exactly two events (not one at settle).
            var usageEvents = events.Where(e => e.Activity == AgentActivity.UsageReported).ToArray();
            Assert.Equal(2, usageEvents.Length);
            Assert.Equal((100L, 20L), (usageEvents[0].InputTokens ?? -1, usageEvents[0].OutputTokens ?? -1));
            Assert.Equal((300L, 40L), (usageEvents[1].InputTokens ?? -1, usageEvents[1].OutputTokens ?? -1));

            // The per-turn events sum to the send total the result model reports (SumUsage over agent_end).
            Assert.Equal(400L, result.InputTokens);
            Assert.Equal(60L, result.OutputTokens);
        }
        finally
        {
            await session.DisposeAsync();
            File.Delete(framesPath);
        }
    }

    [Fact]
    public void AgentStreamFeed_MergesDeltas_AndSegmentsBlocksByKind()
    {
        var feed = new AgentStreamFeed();   // the Activity-tab merge logic, driven directly — no session needed.
        feed.Thinking("I'll inspect");
        feed.Thinking(" the existing code first.");   // consecutive deltas append into ONE block.

        feed.ToolStart("read");                 // closes thinking; tool block with its own header.
        feed.ToolText("read", "partial output so far");
        feed.ToolText("read", "full file text");  // accumulated content replaces the display, per protocol.

        feed.Thinking("now I can edit.");       // fresh segment — a NEW thinking block, not the first one.
        feed.Text("Implemented step handling.");
        feed.Text(" Done.");                   // headerless answer block, deltas append.

        Assert.Equal(4, feed.Entries.Count);
        Assert.Equal("\U0001F9E0 Thinking", feed.Entries[0].Header);
        Assert.Equal("I'll inspect the existing code first.", feed.Entries[0].Body);
        Assert.Equal("\U0001F527 read", feed.Entries[1].Header);
        Assert.Equal("full file text", feed.Entries[1].Body);   // replaced, not appended.
        Assert.Equal("\U0001F9E0 Thinking", feed.Entries[2].Header);
        Assert.Equal("now I can edit.", feed.Entries[2].Body);
        Assert.Equal("", feed.Entries[3].Header);               // answer block is headerless.
        Assert.Equal("Implemented step handling. Done.", feed.Entries[3].Body);

        // Display is what XAML binds — label line + wrapped body; headerless blocks just show the body.
        Assert.Equal("\U0001F9E0 Thinking\nI'll inspect the existing code first.", feed.Entries[0].Display);
        Assert.Equal("Implemented step handling. Done.", feed.Entries[3].Display);   // empty header → Display == Body.
    }

    // Compaction start/end frames surface as typed progress events — the RPC stream shows when pi folded session context (per docs/rpc.md result shape).
    [Fact]
    public async Task Pump_ReportsCompactionStartAndEnd()
    {
        string[] frames =
        [
            """{"type":"response","success":true}""",

            """{"type":"compaction_start","reason":"threshold"}""",
            """{"type":"compaction_end","reason":"threshold","result":{"tokensBefore":12000,"estimatedTokensAfter":3000},"aborted":false,"willRetry":true}""",

            """{"type":"agent_end","messages":[{"role":"assistant","content":[{"type":"text","text":"done"}]}]}""",
            """{"type":"agent_settled"}"""
        ];

        string framesPath = Path.Combine(Path.GetTempPath(), $"pw-compact-{Guid.NewGuid():N}.jsonl");
        File.WriteAllLines(framesPath, frames);

        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = $"-c \"read -r _; cat '{framesPath}'\"", RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the scripted stand-in pi process.");

        var events = new List<AgentProgressEventModel>();
        var session = new PiAgentSession(process, ev => events.Add(ev), "test-model", AgentType.Planner);

        try
        {
            var result = await session.SendPrompt("compact turn", System.Threading.CancellationToken.None);
            Assert.True(result.Success);

            // One typed event per compaction frame, in order — both feed only the live stream (IsSessionFrame by Activity != Text).
            var compaction = events.Where(e => e.Activity is AgentActivity.CompactionStarted or AgentActivity.CompactionEnded).ToArray();
            Assert.Equal(2, compaction.Length);
            Assert.Equal((AgentActivity.CompactionStarted, "Compaction started (threshold)."), (compaction[0].Activity, compaction[0].Message));
            Assert.Equal("Compaction finished (12000 → ~3000 tokens); retrying prompt.", compaction[1].Message);
        }
        finally
        {
            await session.DisposeAsync();
            File.Delete(framesPath);
        }
    }

    // A steering message that actually reaches pi's stdin rides a Steer progress event with its text — what the RPC stream renders.
    [Fact]
    public async Task Steer_EmitsSteeredProgressEvent_OnDelivery()
    {
        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = "-c \"sleep 5\"", RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the stand-in pi process.");

        var events = new List<AgentProgressEventModel>();
        var session = new PiAgentSession(process, ev => events.Add(ev), "test-model", AgentType.Planner);

        try
        {
            // No turn needed: SteerAsync only needs a live process. The event is reported synchronously after the stdin write succeeds.
            bool delivered = await session.SteerAsync("focus on the failing test first");
            Assert.True(delivered);

            var steer = events.Single(e => e.Activity == AgentActivity.Steer);
            Assert.Equal("focus on the failing test first", steer.Message);
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

    // A prompt actually written to pi's stdin rides a PromptSent progress event with its text — what the RPC stream renders.
    [Fact]
    public async Task SendPrompt_EmitsPromptSentProgressEvent_OnWrite()
    {
        string[] frames =
        [
            """{"type":"response","success":true}""",

            """{"type":"agent_end","messages":[{"role":"assistant","content":[{"type":"text","text":"done"}]}]}""",
            """{"type":"agent_settled"}"""
        ];

        string framesPath = Path.Combine(Path.GetTempPath(), $"pw-prompt-{Guid.NewGuid():N}.jsonl");
        File.WriteAllLines(framesPath, frames);

        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = $"-c \"read -r _; cat '{framesPath}'\"", RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the scripted stand-in pi process.");

        var events = new List<AgentProgressEventModel>();
        var session = new PiAgentSession(process, ev => events.Add(ev), "test-model", AgentType.Planner);

        try
        {
            var result = await session.SendPrompt("write the failing test first", System.Threading.CancellationToken.None);
            Assert.True(result.Success);

            var promptSent = events.Single(e => e.Activity == AgentActivity.PromptSent);
            Assert.True(promptSent.Success);
            Assert.Equal("write the failing test first", promptSent.Message);
        }
        finally
        {
            await session.DisposeAsync();
            File.Delete(framesPath);
        }
    }

    // A rejected prompt ends in one Error progress event carrying pi's own reason — what the RPC stream renders.
    [Fact]
    public async Task RejectedPrompt_EmitsErrorProgressEvent()
    {
        string[] frames =
        [
            """{"type":"response","success":false,"error":"model unavailable"}"""];

        string framesPath = Path.Combine(Path.GetTempPath(), $"pw-reject-{Guid.NewGuid():N}.jsonl");
        File.WriteAllLines(framesPath, frames);

        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = $"-c \"read -r _; cat '{framesPath}'\"", RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the scripted stand-in pi process.");

        var events = new List<AgentProgressEventModel>();
        var session = new PiAgentSession(process, ev => events.Add(ev), "test-model", AgentType.Planner);

        try
        {
            var result = await session.SendPrompt("turn that will be rejected", System.Threading.CancellationToken.None);
            Assert.False(result.Success);

            // One failure event per failed send — every SessionFailed route funnels through the same point.
            var errorEvents = events.Where(e => e.Activity == AgentActivity.Error).ToArray();
            Assert.Single(errorEvents);
            Assert.True(!errorEvents[0].Success);
            Assert.True(errorEvents[0].Message.Contains("pi said: model unavailable"));
        }
        finally
        {
            await session.DisposeAsync();
            File.Delete(framesPath);
        }
    }

    [Fact]
    public void AgentStreamFeed_PromptAndErrorBlocks()
    {
        var feed = new AgentStreamFeed();

        feed.Thinking("warm-up delta.");                      // open a thinking segment first.
        feed.Prompted("write the failing test first");   // closes it; carries the text as written to stdin.
        feed.Errored("pi rejected: model unavailable.");  // its own error block — answer resumes below fresh.

        Assert.Equal(3, feed.Entries.Count);
        Assert.Equal("\U0001F4E4 Prompt", feed.Entries[1].Header);   // 📤
        Assert.Equal("write the failing test first", feed.Entries[1].Body);
        Assert.Equal("\u26D4 Error", feed.Entries[2].Header);       // ⛔
    }

    // Steering + compaction markers each become their own stream block, closing whatever segment was open.
    [Fact]
    public void AgentStreamFeed_SteeringAndCompactionBlocks()
    {
        var feed = new AgentStreamFeed();
        feed.Text("working on it");   // open answer block — steering must close it before its own block starts.
        feed.Steered("focus on the failing test first");
        feed.Compaction("Compaction started (threshold).");
        feed.Thinking("after compaction");   // a later segment still opens fine after markers.

        Assert.Equal(4, feed.Entries.Count);
        Assert.Equal("working on it", feed.Entries[0].Body);
        Assert.Equal("\U0001F3AF Steering", feed.Entries[1].Header);   // 🎯
        Assert.Equal("focus on the failing test first", feed.Entries[1].Body);
        Assert.StartsWith("\U0001F5DC ", feed.Entries[2].Header);      // 🗜 compaction marker — header-only block.
        Assert.Equal("after compaction", feed.Entries[3].Body);
    }
    // Aborting sends pi's exact abort command to stdin and waits for the idle ack — the RPC stream shows the abort landed.
    [Fact]
    public async Task Abort_SendsAbortCommand_AndWaitsForIdleAck()
    {
        string capturedPath = Path.Combine(Path.GetTempPath(), $"pw-abort-cmd-{Guid.NewGuid():N}.txt");
        string scriptPath = Path.Combine(Path.GetTempPath(), $"pw-abort-{Guid.NewGuid():N}.sh");
        File.WriteAllLines(scriptPath, new[]
        {
            "#!/bin/sh",
            "read -r cmd",
            $"printf '%s' \"$cmd\" > '{capturedPath}'",
            "printf '{\"type\":\"response\",\"command\":\"abort\",\"success\":true}\\n'",
        });

        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = scriptPath, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the scripted stand-in pi process.");

        var events = new List<AgentProgressEventModel>();
        var session = new PiAgentSession(process, ev => events.Add(ev), "test-model", AgentType.Planner);

        try
        {
            bool ok = await session.AbortAsync(System.Threading.CancellationToken.None);
            Assert.True(ok);   // delivered AND acknowledged — the session is idle again.

            // The exact RPC command that reached pi's stdin — no process kill, no new session.
            Assert.Equal("""{"type":"abort"}""", File.ReadAllText(capturedPath));

            // The abort rides a typed progress event in the live stream, same gate as steering/prompt delivery.
            var abortEvent = events.Single(e => e.Activity == AgentActivity.Abort);
            Assert.True(abortEvent.Success);
        }
        finally
        {
            await session.DisposeAsync();
            File.Delete(scriptPath);
            if (File.Exists(capturedPath)) File.Delete(capturedPath);
        }
    }

    // Aborting an IN-FLIGHT turn settles it and returns the SAME session to ready — a follow-up prompt completes in the same process (no new session).
    [Fact]
    public async Task Abort_ResolvesInFlightTurn_AndSessionStaysUsable()
    {
        string capturedPath = Path.Combine(Path.GetTempPath(), $"pw-abort-cmd2-{Guid.NewGuid():N}.txt");
        string scriptPath = Path.Combine(Path.GetTempPath(), $"pw-abort2-{Guid.NewGuid():N}.sh");
        File.WriteAllLines(scriptPath, new[]
        {
            "#!/bin/sh",
            "read -r p1",
            "printf '{\"type\":\"response\",\"success\":true}\\n'",   // turn 1 accepted but NOT settled — the run stays in flight (looping).
            "read -r ab",
            $"printf '%s' \"$ab\" > '{capturedPath}'",
            "printf '{\"type\":\"agent_settled\"}\\n{\"type\":\"response\",\"command\":\"abort\",\"success\":true}\\n'",   // abort settles the run + acks.
            "read -r p2",
            "printf '{\"type\":\"response\",\"success\":true}\\n{\"type\":\"agent_end\",\"messages\":[{\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\"recovered\"}]}]}\\n{\"type\":\"agent_settled\"}\\n'",   // recovery turn completes normally.
        });

        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = scriptPath, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the scripted stand-in pi process.");

        var session = new PiAgentSession(process, _ => { }, "test-model", AgentType.Planner);

        try
        {
            var inFlight = session.SendPrompt("looping turn", System.Threading.CancellationToken.None);   // starts; stays in flight (no agent_settled yet).
            bool aborted = await session.AbortAsync(System.Threading.CancellationToken.None);             // aborts the in-flight run.
            Assert.True(aborted);

            var abortedResult = await inFlight;   // must resolve — no hang once pi settles the aborted run.
            Assert.False(abortedResult.Success);  // an aborted run is not a success (it never reached agent_end).

            // The SAME session (same process, no new session) takes a recovery prompt and completes it.
            var recovery = await session.SendPrompt("recovery prompt", System.Threading.CancellationToken.None);
            Assert.True(recovery.Success);
            Assert.Equal("recovered", recovery.RawOutput);

            Assert.Equal("""{"type":"abort"}""", File.ReadAllText(capturedPath));
        }
        finally
        {
            await session.DisposeAsync();
            File.Delete(scriptPath);
            if (File.Exists(capturedPath)) File.Delete(capturedPath);
        }
    }

    // Ticket #11 — worst case: pi emits agent_end carrying the aborted turn's PARTIAL text (so SawAgentEnd would be true and _lastAssistantText would hold it). The abort flag must still keep that partial text out of RawOutput, so it can't become the step's authoritative output.
    [Fact]
    public async Task AbortedTurn_PartialTextFromAgentEnd_DoesNotBecomeRawOutput()
    {
        string scriptPath = Path.Combine(Path.GetTempPath(), $"pw-abort3-{Guid.NewGuid():N}.sh");
        File.WriteAllLines(scriptPath, new[]
        {
            "#!/bin/sh",
            "read -r p1",
            // turn 1 accepted; a partial text delta streams (live only), then — on abort — pi emits agent_end WITH that partial text + settles + acks.
            "printf '{\"type\":\"response\",\"success\":true}\\n{\"type\":\"message_update\",\"assistantMessageEvent\":{\"type\":\"text_delta\",\"delta\":\"PARTIAL LOOPING TEXT\"}}\\n'",
            "read -r ab",
            "printf '{\"type\":\"agent_end\",\"messages\":[{\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":\"PARTIAL LOOPING TEXT\"}]}]}\\n{\"type\":\"agent_settled\"}\\n{\"type\":\"response\",\"command\":\"abort\",\"success\":true}\\n'",
        });

        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = scriptPath, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the scripted stand-in pi process.");

        var session = new PiAgentSession(process, _ => { }, "test-model", AgentType.Planner);
        try
        {
            var inFlight = session.SendPrompt("looping turn", System.Threading.CancellationToken.None);   // stays in flight after the partial delta.
            bool aborted = await session.AbortAsync(System.Threading.CancellationToken.None);             // aborts the in-flight run.
            Assert.True(aborted);

            var abortedResult = await inFlight;
            Assert.False(abortedResult.Success);
            Assert.True(abortedResult.Aborted);                                        // explicitly flagged as an aborted turn.
            Assert.DoesNotContain("PARTIAL LOOPING TEXT", abortedResult.RawOutput);     // the invariant: live-stream partial text never becomes step output.
        }
        finally
        {
            await session.DisposeAsync();
            File.Delete(scriptPath);
        }
    }

    // Aborting with no live process is a clean no-op — false, no hang, nothing to kill.
    [Fact]
    public async Task Abort_ReturnsFalse_WhenProcessAlreadyGone()
    {
        var psi = new ProcessStartInfo { FileName = "/bin/sh", Arguments = "-c \"exit 0\"", RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process = Process.Start(psi);
        if (process == null)
            throw new InvalidOperationException("Could not start the stand-in pi process.");

        var session = new PiAgentSession(process, _ => { }, "test-model", AgentType.Planner);
        try
        {
            await process.WaitForExitAsync();   // ensure HasExited is true before aborting.
            bool ok = await session.AbortAsync(System.Threading.CancellationToken.None);
            Assert.False(ok);
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

}
