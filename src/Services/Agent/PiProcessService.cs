using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Helpers;
using RepoWeaver.Models;


namespace RepoWeaver.Services;

public sealed class PiProcessService : IPersistentAgentRuntime, IAsyncDisposable
{
    public event EventHandler<AgentProgressEventModel>? Progress;

    /// <summary>Rises once per pi frame as it arrives on stdout — the byte-identical JSONL line plus a short type label, for stream persistence.</summary>
    public event EventHandler<AgentStreamFrameModel>? RawFrames;

    /// <summary>True iff pi launches and reports a version — the same PATH-resolved "pi" the app runs, probed with a hard timeout so a missing binary can't hang startup.</summary>
    public static bool IsAvailable()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "pi",
                Arguments = "--version",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(psi);
            if (process == null) return false;
            if (!process.WaitForExit(3000)) { process.Kill(); return false; }
            return process.ExitCode == 0;
        }
        catch
        {
            return false;   // not on PATH or failed to launch — treat as undetected.
        }
    }

    /// <summary>Runs one prompt in its own dedicated RPC session — streaming rides this class's Progress event; RawOutput becomes agent_end's last assistant text.</summary>
    public async Task<AgentExecutionResultModel> ExecuteAsync(
        AgentExecutionRequestModel request,
        CancellationToken cancellationToken = default
    )
    {
        // Fresh process per call: the per-step session isolation this flow counts on (--no-session, ephemeral).
        var session = await OpenSession(request, cancellationToken);

        try
        {
            return await session.SendPrompt(request.FullPrompt, cancellationToken);
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

    /// <summary>
    /// Starts one live session (pi --mode rpc): the process stays open after each turn so a rework round can be fed in
    /// without re-sending the original prompt. The first turn goes through SendPromptAsync on the returned session.
    /// </summary>
    public Task<IAgentSession> OpenSession(
        AgentExecutionRequestModel request,
        CancellationToken cancellationToken = default)
    {
        // --no-session: pi never persists sessions to disk — continuity inside one step stays in-process, and each call is a clean start.
        var process = StartPiProcess($"--model {request.Model} --mode rpc --no-session", request.WorkingDirectory);

        // Session pump events ride the same class-level Progress event one-shot runs use, so consumers subscribe exactly as before. Raw frames do too — byte-identical lines for stream persistence.
        return Task.FromResult<IAgentSession>(new PiAgentSession(process, e => Progress?.Invoke(this, e), request.Model, request.AgentType, (type, line) => { var rawHandler = RawFrames; if (rawHandler != null) rawHandler.Invoke(this, new AgentStreamFrameModel(type, line)); }));
    }

    /// <summary>Starts pi with stdio redirected; reports + throws on launch failure.</summary>
    private static Process StartPiProcess(string arguments, string workingDirectory)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "pi",
            Arguments = arguments,
            WorkingDirectory = workingDirectory,

            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,

            // No BOM: .NET writes the encoding's Preamble to redirected stdin; pi's JSONL parser rejects a leading U+FEFF ("Failed to parse command").
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,

            UseShellExecute = false,
            CreateNoWindow = false,
        };

        var process = Process.Start(startInfo);

        if (process == null)
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError("Unable to start Pi process. Please ensure 'pi' is installed and in your PATH.");
            throw new InvalidOperationException("Unable to start Pi process.");
        }

        return process;
    }


    ValueTask IAsyncDisposable.DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}