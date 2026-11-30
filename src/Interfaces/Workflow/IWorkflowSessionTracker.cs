using System;
using System.Collections.Generic;
using RepoWeaver.Services;

namespace RepoWeaver.Interfaces;

/// <summary>
/// Singleton registry of live sessions. Sessions self-register at construction and unregister on
/// dispose — the status bar reads this list, never global state. Changed fires on add/remove AND
/// on every session state transition (raised outside any lock: MainVM posts via Dispatcher).
/// </summary>
public interface IWorkflowSessionTracker
{
    /// <summary>Snapshot of live sessions in registration order.</summary>
    IReadOnlyList<WorkflowSession> Sessions { get; }

    event EventHandler? Changed;

    void Register(WorkflowSession session);
    void Unregister(WorkflowSession session);
}
