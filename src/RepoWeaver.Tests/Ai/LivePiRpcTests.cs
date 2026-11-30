using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests;

/// <summary>Drives the REAL PiProcessService → live pi process (no stand-ins). Fails with frame-level diagnostics instead of a generic throw.</summary>
public class LivePiRpcTests
{
    // Machine-specific, timing-sensitive diagnostics. Opt-in via PW_LIVE_TESTS=1 so a host that merely has pi installed does not flake normal test runs.
    private static bool LiveEnvAvailable(string workingDirectory = "/home/win/Projects/Distillr/")
        => Environment.GetEnvironmentVariable("PW_LIVE_TESTS") == "1" && Directory.Exists(workingDirectory) && FindPi() != null;

    private static string? FindPi()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator))
        {
            try { var candidate = Path.Combine(dir, OperatingSystem.IsWindows() ? "pi.exe" : "pi"); if (File.Exists(candidate)) return candidate; }
            catch { /* unreadable PATH entry */ }
        }
        return null;
    }

    /// <summary>Tentative: does bare Process.Start boot under this host's env at all?</summary>
    [Fact]
    public async Task Diagnostic_Bare_Process_Start_Boots()
    {
        if (!LiveEnvAvailable()) return;   // machine-specific diagnostic — skip where pi/Distillr are absent
        var psi = new ProcessStartInfo("pi", "--model qwen3.8-UD --mode rpc --no-session")
        {
            WorkingDirectory = "/home/win/Projects/Distillr/",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using (var p = Process.Start(psi))
        {
            var outTask = p!.StandardOutput.ReadToEndAsync();   // drain frames until EOF.
            var errTask = p.StandardError.ReadToEndAsync();
            await Task.Delay(100);
            p.StandardInput.Close();                            // EOF: expect clean boot frames then exit 0 (probe A behavior).

            string output = await outTask;
            string errorOutput = await errTask;
            p.WaitForExit();
            int code = p.ExitCode;
            string tail = output.Length > 500 ? output.Substring(output.Length - 500) : output;

            Assert.True(output.Contains("extension_ui_request"), $"code={code} stderr={errorOutput}; stdout tail: {tail}");
        }
    }

    /// <summary>Tentative: mirror of PiAgentSession's pump (reads stdout lines) but sends NO responses — does the read loop itself kill pi?</summary>
    [Fact]
    public async Task Diagnostic_PumpMirror_NoWrites_Boots()
    {
        if (!LiveEnvAvailable()) return;   // machine-specific diagnostic — skip where pi/Distillr are absent
        var psi = new ProcessStartInfo("pi", "--model qwen3.8-UD --mode rpc --no-session")
        {
            WorkingDirectory = "/home/win/Projects/Distillr/",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        var p = Process.Start(psi);
        int linesRead = 0;
        Task pump = Task.Run(async () =>
        {
            string? line;
            while ((line = await p!.StandardOutput.ReadLineAsync()) != null)
                Interlocked.Increment(ref linesRead);   // consume only, like the real pump minus responses.
        });

        try
        {
            await Task.Delay(5000);                     // let boot frames arrive with stdin still open (no EOF); 5s margin for slow/straced boots.
            Assert.True(linesRead > 0, "pump read zero lines from a live pi in 5s — reader alone is fatal?");
        }
        finally { SafeKill(p); _ = p.WaitForExitAsync(); await Task.Delay(100); GC.KeepAlive(pump); }
    }

    /// <summary>Tentative: mirror of PiAgentSession's pump INCLUDING the extension_ui_response echoes — do my reply lines kill pi?</summary>
    [Fact]
    public async Task Diagnostic_Response_Echo_Boots()
    {
        if (!LiveEnvAvailable()) return;   // machine-specific diagnostic — skip where pi/Distillr are absent
        var psi = new ProcessStartInfo("pi", "--model qwen3.8-UD --mode rpc --no-session")
        {
            WorkingDirectory = "/home/win/Projects/Distillr/",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(false),   // mirror of OpenSession: no BOM preamble on redirected stdin.
            StandardOutputEncoding = Encoding.UTF8,
        };

        var p = Process.Start(psi);
        int framesSeen = 0;
        Task pump = Task.Run(async () =>
        {
            string? line;
            while ((line = await p!.StandardOutput.ReadLineAsync()) != null)
            {
                Interlocked.Increment(ref framesSeen);
                if (line.Contains("\"type\":\"extension_ui_request\"") && ExtractRequestId(line, out string id))
                    // my session's exact reply:
                    await p.StandardInput.WriteLineAsync($"{{\"type\":\"extension_ui_response\",\"id\":\"{id}\",\"cancelled\":true}}");
            }
        });

        try
        {
            await Task.Delay(4000);                     // let boot frames + echoes flow; stdin stays open (no EOF). 4s: slow boots saw only 5 frames at 2s.
            Assert.True(!p.HasExited, "pi died while receiving my extension_ui_response echoes");
            Assert.True(framesSeen > 5, $"expected a burst of boot frames, saw {framesSeen}");
        }
        finally { SafeKill(p); _ = p.WaitForExitAsync(); await Task.Delay(100); GC.KeepAlive(pump); }
    }

    [Fact]
    public async Task Live_Pi_Session_AcceptsPrompt_And_CompletesTurn()
    {
        if (!LiveEnvAvailable(Environment.GetEnvironmentVariable("PW_LIVE_CWD") ?? "/home/win/Projects/Distillr/")) return;   // machine-specific diagnostic — skip where pi/cwd are absent
        var model = Environment.GetEnvironmentVariable("PW_LIVE_MODEL") ?? "qwen3.8-UD";   // live DB's Projects.DefaultModelName (LM Studio, running).
        string workingDirectory = Environment.GetEnvironmentVariable("PW_LIVE_CWD") ?? "/home/win/Projects/Distillr/";

        var frameKinds = new ConcurrentBag<string>();
        EventHandler<AgentProgressEventModel> capture = (_, e) =>
            frameKinds.Add($"{e.Activity}|{e.ProgressType}");

        using (var cts = new CancellationTokenSource(TimeSpan.FromMinutes(10)))
        {
            // Wire-identical to WorkflowService.BuildExecutionRequest — no stand-ins.
            var service = new PiProcessService();
            service.Progress += capture;
            try
            {
                var request = new AgentExecutionRequestModel
                {
                    FullPrompt = "Reply with exactly the single word ok.",
                    Model = model,
                    WorkingDirectory = workingDirectory,
                    AgentType = AgentType.Planner,
                };

                var result = await service.ExecuteAsync(request, cts.Token);

                string framesSeenText = string.Join(" ", frameKinds);
                if (!result.Success)
                    throw new Exception($"SendPrompt failed for {model}@{workingDirectory}: {result.RawOutput} stderr={string.Join(' ', result.Warnings)} frames=[{framesSeenText}]");

                Assert.False(string.IsNullOrWhiteSpace(result.RawOutput), $"No assistant text from agent_end; saw {frameKinds.Count} progress events.");
            }
            finally
            {
                service.Progress -= capture;
            }
        }
    }

    /// <summary>Tentative: the REAL session writes a prompt line through StreamWriter at boot — do C#'s stdin bytes kill pi?</summary>
    [Fact]
    public async Task Diagnostic_PromptWrite_At_Boot()
    {
        if (!LiveEnvAvailable()) return;   // machine-specific diagnostic — skip where pi/Distillr are absent
        var psi = new ProcessStartInfo("pi", "--model qwen3.8-UD --mode rpc --no-session")
        {
            WorkingDirectory = "/home/win/Projects/Distillr/",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(false),   // mirror of OpenSession: no BOM preamble on redirected stdin.
            StandardOutputEncoding = Encoding.UTF8,
        };

        // Session's exact wire line (System.Text.Json defaults: \uXXXX-escaped, ASCII-only) — pure bytes in.
        string jsonLine = System.Text.Json.JsonSerializer.Serialize(new { type = "prompt", id = "req-1", message = "Reply with exactly the single word ok." });

        var p = Process.Start(psi);
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Task pump = Task.Run(async () =>
        {
            string? line;
            while ((line = await p!.StandardOutput.ReadLineAsync()) != null)
                lines.Enqueue(line);                 // collect — the ack frame is what this fact must prove.
        });

        bool wroteOk = true;
        try
        {
            await Task.Delay(20);                     // boot-time write, same as SendPrompt timing.
            byte[] bytes = Encoding.UTF8.GetBytes(jsonLine + "\n");   // session's WriteLineAsync byte-for-byte (raw stream, no StreamWriter preamble).
            await p.StandardInput.BaseStream.WriteAsync(bytes, System.Threading.CancellationToken.None);
        }
        catch (Exception)
        {
            wroteOk = false;
        }

        bool deadAtCheck = p.HasExited;              // capture before cleanup below can force it true.
        try
        {
            await Task.Delay(4000);                   // room for ack + agent frames; stdin stays open like an awaiting session.
        }
        finally { SafeKill(p); _ = p.WaitForExitAsync(); GC.KeepAlive(pump); }

        string? ack = null;
        while (lines.TryDequeue(out string l)) if (l.Contains("\"type\":\"response\"")) { ack = l; break; }
        Assert.True(wroteOk && !deadAtCheck, $"wrote={wroteOk} dead@check={deadAtCheck}; C#'s boot-time prompt write is fatal");
        Assert.NotNull(ack);
        Assert.Contains("\"success\":true", ack!);   // the ack itself — a BOM-prefixed line would be success:false here.
    }

    private static void SafeKill(Process p)
    {
        try
        {
            if (!p.HasExited) p.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // diagnostic helper only — a kill failure must not mask the real assertion.
        }
    }

    private static bool ExtractRequestId(string line, out string id)
    {
        int i = line.IndexOf("\"id\":\"", StringComparison.Ordinal);
        if (i < 0) { id = ""; return false; }
        int start = i + 6;
        int end = line.IndexOf('"', start);
        if (end <= start) { id = ""; return false; }
        id = line[start..end];
        return true;
    }
}
