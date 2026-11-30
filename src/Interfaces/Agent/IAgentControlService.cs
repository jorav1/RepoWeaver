using System;
using System.Threading.Tasks;
using RepoWeaver.Services;

namespace RepoWeaver.Interfaces;

/// <summary>Routes control commands (steering) to whichever agent turn is currently streaming, keyed per project so parallel windows can't cross-wire.</summary>
public interface IAgentControlService
{
    /// <summary>Sends a steering message to this project's live worker turn. False if no turn is currently streaming for it.</summary>
    Task<bool> SteerAsync(Guid projectId, string message);

    // Producer side (WorkflowService): register/clear the session that owns the current turn around each SendPrompt.
    void SetActiveSession(Guid projectId, IAgentSession session);
    void ClearActiveSession(Guid projectId);
}
