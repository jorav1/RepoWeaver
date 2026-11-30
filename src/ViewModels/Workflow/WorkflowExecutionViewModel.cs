using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;

namespace RepoWeaver.ViewModels;

public partial class WorkflowExecutionViewModel : ViewModelBase, IDisposable
{
    private readonly WorkflowSession _session;
    private readonly IAgentControlService? _agentControl;   // steering router — DI always provides it; tests may omit.
    private readonly IRepositoryService? _gitService;    // dirty-tree guard before the first commit; tests may omit.
    private readonly Stopwatch _stopwatch = new();
    private readonly System.Timers.Timer _timer;

    public WorkflowExecutionViewModel(WorkflowSession session, IAgentControlService? agentControl = null, IRepositoryService? gitService = null)
    {
        _agentControl = agentControl;
        _gitService = gitService;
        _session = session ?? throw new ArgumentNullException(nameof(session));

        // Per-session routing: this window sees only its own run's events (the global service subscription is gone as of the hub cutover).
        _session.Progress += OnProgress;
        _session.StateChanged += OnStateChanged;

        ProjectName = _session.Project.Name;
        WorkflowName = _session.WorkflowName ?? "(default)";

        // Elapsed-time readout: created once, but only ticks while the run is live (Running).
        // Start/pause are driven by session state in SyncCommands — not here.
        _timer = new System.Timers.Timer(1000);
        _timer.Elapsed += (_, _) => ExecuteOnUIThread(() => TimeElapsed = _stopwatch.Elapsed.ToString(@"hh\:mm\:ss"));
    }

    // Window data is read-only after spawn — bound once at load, no change notifications needed.
    public string ProjectName { get; }

    public string? WorkflowName { get; }

    protected virtual void ExecuteOnUIThread(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
            action();
        else
                // In unit tests, this ensures the action runs immediately and synchronously 
                // on the current thread to allow immediate assertions.
            action();
    }

    private void OnProgress(object? sender, AgentProgressEventModel progress)
    {
        ExecuteOnUIThread(() =>
        {
            RouteAgentStream(progress);

            if (progress.Activity == AgentActivity.UsageReported)   // one event per completed send — the window total sums across every step and attempt.
            {
                InputTokens += progress.InputTokens ?? 0;
                OutputTokens += progress.OutputTokens ?? 0;
            }
            if (progress.Stage != WorkflowStage.None)
                CurrentStage = progress.Stage.ToString();

            LastMessage = progress.Message;
            CurrentBranch = progress.CurrentBranch;

            if (progress.Message.StartsWith("Reviewer rejected"))
                RetryCount++;
            if (progress.Message.StartsWith("Starting processing "))
            {
                var parts = progress.Message.Split("Starting processing ", StringSplitOptions.None);
                if (parts.Length > 1)
                    CurrentIssueTitle = parts[1];
            }

            string statusPart = progress.Success ? "SUCCESS" : "FAILED";
            string titlePart = string.IsNullOrEmpty(progress.HistoryTitle) ? "" : $"{progress.HistoryTitle}: ";
            string stagePart = (progress.Stage == WorkflowStage.None) ? "" : $"[{progress.Stage}] ";

            // Session frames are live-tab only — the Logs list must mirror what history persists.
            if (!progress.IsSessionFrame && Logs != null)
            {
                switch (progress.EventType)
                {
                    case WorkflowEventType.InputSent:
                        Logs.Add($"[INPUT]\n{progress.Message}");
                        break;
                    case WorkflowEventType.OutputReceived:
                        Logs.Add($"[OUTPUT]\n{progress.Message}");
                        break;
                    default:
                        Logs.Add($"[{statusPart}] {titlePart}{stagePart}{progress.Message}");
                        break;
                }
            }
        });
    }

    private void OnStateChanged(object? sender, EventArgs e)
        => ExecuteOnUIThread(SyncCommands);   // state moves come from the session's run thread — marshal before touching bound properties

    /// <summary>State-driven command availability: Pending can start, Running can cancel/steer, Cancelled/Failed can retry.</summary>
    private void SyncCommands()
    {
        CanStart = _session.State == WorkflowStatus.Pending;
        CanCancel = _session.State == WorkflowStatus.Running;

        // Steering only makes sense while a worker turn may be live — bound to Running for parity with Cancel.
        CanSteer = _session.State == WorkflowStatus.Running;
        CanRetry = _session.State is WorkflowStatus.Cancelled or WorkflowStatus.Failed;

        // Elapsed timer tracks the live run: start on Running, pause whenever it leaves (cancel/fail/finish).
        // Stopwatch keeps accumulated time across pauses, so a retry resumes from where it stopped.
        if (_session.State == WorkflowStatus.Running)
        {
            if (!_stopwatch.IsRunning) _stopwatch.Start();
            _timer.Enabled = true;
        }
        else
        {
            _stopwatch.Stop();
            _timer.Enabled = false;
        }
    }

    [RelayCommand]
    private async Task Start()
    {
        if (!await ConfirmDiscardLocalChangesAsync()) return;   // refuse to sweep uncommitted user edits into agent commits
        await _session.StartAsync();   // guard + same-project refusal live in the session (Phase A)
    }

    [RelayCommand]
    private void Cancel() { if (_session.Cts != null) _session.Cts.Cancel(); }   // cooperative — checkpoint unwinds, state <- Cancelled via StateChanged

    // Steering: inject a message into this window's live worker turn (delivered after its current tool calls). No-op when no turn is streaming.
    [RelayCommand]
    private async Task Steer()
    {
        if (_agentControl is null) return;   // tests may omit the router — nothing to route through then.

        string text = SteeringText.Trim();
        if (text.Length == 0) return;   // empty box — nothing to send.

        bool ok = await _agentControl.SteerAsync(_session.Project.Id, text);
        ExecuteOnUIThread(() =>
        {
            if (ok)
                SteeringText = "";   // delivered — clear the box so the user sees it was accepted.
            else
                Logs.Add("[STEER] No active agent turn to steer right now.");   // keep their text; explain why nothing happened without silently eating it.
        });
    }

    [RelayCommand]
    private async Task Retry()
    {
        if (!await ConfirmDiscardLocalChangesAsync()) return;   // a retry re-enters the same working tree — same guard applies
        await _session.RetryAsync();   // skip-completed + fresh CTS live in the session (Phase A.4)
    }

    public void Dispose()
    {
        _session.Progress -= OnProgress;
        _session.StateChanged -= OnStateChanged;

        _timer.Stop();
        _timer.Dispose();

        _session.Dispose();   // cancel-if-running + unregister from the tracker — window close is terminal (decision Q1), so exactly one owner disposes here
    }

    /// <summary>
    /// Dirty-tree guard: refuses to start when uncommitted local changes would be swept into agent commits,
    /// unless the user explicitly confirms discarding them. Headless (no main window) defaults to refuse — never silently discard.
    /// </summary>
    private async Task<bool> ConfirmDiscardLocalChangesAsync()
    {
        var project = _session.Project;
        if (!project.EnableGit || _gitService is null) return true;   // no git work — nothing to dirty
        if (await _gitService.BuildWorkingTreeCleanAsync(project)) return true;   // clean tree — proceed

        var lifetime = Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (lifetime?.MainWindow is not { } owner) return false;

        var dialog = new RepoWeaver.Views.ConfirmDialog
        {
            Message = $"Uncommitted local changes in {project.ProjectFolder} will be discarded when the workflow commits. Start anyway?"
            
        };
        await dialog.ShowDialog(owner);
        if (dialog.Result != true) return false;

        await _gitService.CleanWorkingTreeAsync(project);   // user confirmed — clear the tree so agent commits contain only agent work
        return true;
    }

    [ObservableProperty]
    private string? _currentIssueTitle;

    [ObservableProperty]
    private string? _currentStage;

    [ObservableProperty]
    private int _retryCount;

    // This window's run total: each send settles with one UsageReported event, added as it arrives.
    [ObservableProperty]
    private long _inputTokens;

    [ObservableProperty]
    private long _outputTokens;


    [ObservableProperty]
    private string? _lastMessage;

    [ObservableProperty]
    private string? _currentBranch;

    [ObservableProperty]
    private bool _canStart = true;   // session is born Pending — the Start button begins enabled (Idle window)

    [ObservableProperty]
    private bool _canCancel;

    /// <summary>Steer button availability: enabled while a run is in progress (a worker turn may be live).</summary>
    [ObservableProperty]
    private bool _canSteer;

    // Steering input for the live worker turn — cleared on successful delivery, kept when there's no turn to steer.
    [ObservableProperty]
    private string _steeringText = "";

    [ObservableProperty]
    private bool _canRetry;

    [ObservableProperty]
    private string _timeElapsed = "00:00:00";

    // RPC stream pinned to the bottom until the user scrolls up (the view toggles this off on scroll-up).
    [ObservableProperty]
    private bool _enableAutoScroll = true;

    /// <summary>Routes live pi-stream events onto the Activity tab — workflow bookkeeping logs never reach it (default Text activity / non-Streaming progress type).</summary>
    private void RouteAgentStream(AgentProgressEventModel p)
    {
        if (p.Activity == AgentActivity.ToolStarted && !string.IsNullOrEmpty(p.ToolName))   // start frames carry no text yet — they open the block.
        {
            Stream.ToolStart(p.ToolName!);
            return;
        }

        if (string.IsNullOrEmpty(p.Message))
            return;

        switch (p.Activity)
        {
            case AgentActivity.Thinking:
                Stream.Thinking(p.Message);
                break;

            case AgentActivity.PromptSent:   // prompt actually handed to pi — show it in the stream where it landed.
                Stream.Prompted(p.Message);
                break;

            case AgentActivity.Error:       // session-level failure (rejection / process exit) with its diagnostic.
                Stream.Errored(p.Message);
                break;

            case AgentActivity.Steer:   // steering text actually delivered to the live turn — show it where it landed.
                Stream.Steered(p.Message);
                break;

            case AgentActivity.CompactionStarted or AgentActivity.CompactionEnded:   // pi folding session context — mark start/end in the stream.
                Stream.Compaction(p.Message);
                break;
        }

        if (p.ProgressType == AgentProgressType.Streaming && p.Activity == AgentActivity.Text)
            Stream.Text(p.Message);   // assistant text — only real deltas carry the Streaming progress type.
    }

    public AgentStreamFeed Stream { get; } = new();

    [ObservableProperty]
    private ObservableCollection<string> _logs = new();
}

/// <summary>
/// One block in the Activity tab (a thinking segment, a tool run, or the streamed answer).
/// Body grows live as deltas arrive; Header is empty for headerless blocks.
/// </summary>
public sealed class AgentStreamEntry : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private string _header = "";
    private string _body = "";

    /// <summary>Label line (empty for the headerless answer block).</summary>
    public string Header { get => _header; set { if (_header == value) return; _header = value; OnPropertyChanged(nameof(Header), nameof(Display)); } }

    /// <summary>Growing streamed content.</summary>
    public string Body { get => _body; set { if (_body == value) return; _body = value; OnPropertyChanged(nameof(Body), nameof(Display)); } }

    // One render unit: label line (when present) + wrapped body — no visibility logic needed in XAML.
    public string Display => Header.Length > 0 ? $"{Header}\n{Body}" : Body;

    private void OnPropertyChanged(params string[] names)
    {
        foreach (var name in names)   // each bound property must get its own PropertyChanged — one event argument carries a single name.
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>Turns a flat stream of typed agent events into display blocks (one per kind-segment — pi frames are sequential within one session).</summary>
public sealed class AgentStreamFeed
{
    public ObservableCollection<AgentStreamEntry> Entries { get; } = new();

    private AgentStreamEntry? _thinking;
    private AgentStreamEntry? _tool;
    private AgentStreamEntry? _text;

    /// <summary>Appends one reasoning delta (a fresh segment opens a block, closing the other kinds).</summary>
    public void Thinking(string delta)
    {
        if (_thinking == null) { _tool = null; _text = null; _thinking = NewBlock("🧠 Thinking"); }

        Append(_thinking, delta);
    }

    /// <summary>Opens a tool block — pi runs tools one at a time, so every start frame is fresh.</summary>
    public void ToolStart(string name)
    {
        _thinking = null;
        _text = null;
        _tool = NewBlock($"🔧 {name}");
    }

    /// <summary>Sets (replaces) the current tool's body — partialResult/results carry accumulated content per protocol.</summary>
    public void ToolText(string name, string text)
    {
        if (_tool == null) { _thinking = null; _text = null; _tool = NewBlock($"🔧 {name}"); }

        SetBody(_tool, text);
    }

    /// <summary>Appends one assistant-text delta (headerless answer block).</summary>
    public void Text(string delta)
    {
        if (_text == null) { _thinking = null; _tool = null; _text = NewBlock(""); }

        Append(_text, delta);
    }

    /// <summary>User steering text delivered to the live turn — its own labeled block so it's visible where it landed.</summary>
    public void Steered(string text)
    {
        _thinking = null;
        _tool = null;
        _text = null;
        var entry = NewBlock("🎯 Steering");

        SetBody(entry, text);
    }

    /// <summary>Compaction marker (start or end) — a one-line block between agent blocks.</summary>
    public void Compaction(string message)
    {
        _thinking = null;
        _tool = null;
        _text = null;
        NewBlock($"🗜 {message}");
    }

    /// <summary>Prompt block: the text actually written to pi's stdin, its own labeled row.</summary>
    public void Prompted(string text)
    {
        _thinking = null;
        _tool = null;
        _text = null;
        var entry = NewBlock("📤 Prompt");

        SetBody(entry, text);
    }

    /// <summary>Session-level error block (rejection / process exit) — the diagnostic as its body.</summary>
    public void Errored(string message)
    {
        _thinking = null;
        _tool = null;
        _text = null;
        var entry = NewBlock("⛔ Error");

        SetBody(entry, message);
    }

    private AgentStreamEntry NewBlock(string header)
    {
        var entry = new AgentStreamEntry { Header = header };
        Entries.Add(entry);

        return entry;
    }

    private void SetBody(AgentStreamEntry entry, string text) => entry.Body = text;

    private static void Append(AgentStreamEntry entry, string delta) => entry.Body += delta;
}