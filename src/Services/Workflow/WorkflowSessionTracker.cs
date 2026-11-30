using System;
using System.Collections.Generic;
using System.Linq;
using RepoWeaver.Interfaces;

namespace RepoWeaver.Services;

/// <summary>
/// Thread-safe registry of live sessions: locked list, snapshot getter under lock, Changed raised
/// outside the lock (MainVM handler posts via Dispatcher.UIThread.Post — raising inside would risk
/// reentrancy). Register/Unregister are idempotent.
/// </summary>
public class WorkflowSessionTracker : IWorkflowSessionTracker
{
    private readonly object _lock = new();

    private List<WorkflowSession> _sessions = new();   // guarded by _lock only — never touch outside it

    public IReadOnlyList<WorkflowSession> Sessions
    {
        get
        {
            lock (_lock) return _sessions.ToArray();   // fresh snapshot: callers can't race a later mutation
        }
    }

    public event EventHandler? Changed;

    /// <summary>Raised after the list actually changed (or on any registered session's state transition).</summary>
    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public void Register(WorkflowSession session)
    {
        var added = false;
        lock (_lock)
        {
            if (!_sessions.Contains(session))   // idempotent: re-register of a live session is a no-op
            {
                _sessions.Add(session);
                session.StateChanged += OnStateChanged;   // state transitions also fire Changed (add/remove AND state change)
                added = true;
            }
        }

        if (!added) return;
        RaiseChanged();
    }

    public void Unregister(WorkflowSession session)
    {
        var removed = false;
        lock (_lock)
        {
            if (_sessions.Remove(session))   // idempotent: double-unregister removes nothing, fires nothing
            {
                session.StateChanged -= OnStateChanged;
                removed = true;
            }
        }

        if (!removed) return;
        RaiseChanged();
    }

    private void OnStateChanged(object? sender, EventArgs e) => RaiseChanged();   // event already left the session's thread — no tracker lock held here
}
