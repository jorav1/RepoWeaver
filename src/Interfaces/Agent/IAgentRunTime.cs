using System;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

public interface IAgentRuntime
{
    Task<AgentExecutionResultModel> ExecuteAsync(
        AgentExecutionRequestModel request,
        CancellationToken cancellationToken = default);

    event EventHandler<AgentProgressEventModel>? Progress;
}

/// <summary>
/// An agent runtime that can keep a single process open across several prompt turns (pi's --mode rpc JSONL protocol).
/// </summary>
public interface IPersistentAgentRuntime : IAgentRuntime
{
    /// <summary>Starts one live session process; no turn is sent yet. Turns go through SendPrompt, and the caller disposes it when done.</summary>
    Task<IAgentSession> OpenSession(AgentExecutionRequestModel request, CancellationToken cancellationToken = default);
}

/// <summary>A single open agent process that stays alive between turns: each call is one prompt/answer round inside the same session context.</summary>
public interface IAgentSession : IAsyncDisposable
{
    /// <summary>Sends one turn to the still-open process and waits for its final assistant output; the process remains usable afterwards.</summary>
    Task<AgentExecutionResultModel> SendPrompt(string message, CancellationToken cancellationToken = default);

    /// <summary>Queues a steering message for the live turn — delivered after its current tool calls, before the next LLM call. True iff it reached stdin.</summary>
    Task<bool> SteerAsync(string message);

    /// <summary>Aborts the current operation in-place: sends pi's abort command and waits until the session is idle again. The process and session stay alive for a follow-up prompt (doom-loop recovery) — nothing is killed or re-created. True iff the abort was delivered and acknowledged.</summary>
    Task<bool> AbortAsync(CancellationToken cancellationToken = default);
}