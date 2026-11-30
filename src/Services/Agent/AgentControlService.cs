using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using RepoWeaver.Interfaces;

namespace RepoWeaver.Services;

/// <summary>Per-project registry of the session that owns the currently-streaming turn, so a window can steer its own live agent.</summary>
public sealed class AgentControlService : IAgentControlService
{
    private readonly ConcurrentDictionary<Guid, IAgentSession> _active = new();

    public Task<bool> SteerAsync(Guid projectId, string message)
    {
        if (!_active.TryGetValue(projectId, out var session))
            return Task.FromResult(false);   // no live turn for this project right now.

        return session.SteerAsync(message);
    }

    public void SetActiveSession(Guid projectId, IAgentSession session) => _active[projectId] = session;

    public void ClearActiveSession(Guid projectId) => _active.TryRemove(projectId, out _);
}
