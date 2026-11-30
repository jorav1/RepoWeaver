using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using RepoWeaver.Interfaces;
using RepoWeaver.Data;
using RepoWeaver.Models;
using System.Threading.Tasks;

namespace RepoWeaver.Services;

/// <summary>
/// State owner for one workflow run. Captures its project snapshot and ordered issue list at construction (never re-read from global state) and owns the cancellation token source, so two sessions are structurally incapable of cross-talking. Window data is read-only: changing the set means closing and reopening.
/// </summary>
public class WorkflowSession : IDisposable
{
    public ProjectModel Project { get; }

    public IReadOnlyList<IssueModel> Issues { get; }

    public string? WorkflowName { get; }

    private readonly IWorkflowSessionTracker _tracker;   // self-registered: ctor adds, Dispose removes — that is how the status bar gets a live list
    private readonly IProjectSessionService _promptSource;   // prompt pack captured at run start — a run cannot see mid-run prompt changes
    private readonly IWorkflowService _workflowService;     // drives one execute call per issue in sequence (sequential by design)
    private readonly IIssueService _issueService;            // Retry re-reads persisted statuses through this
    private readonly IPullRequestService _pullRequestService;   // session-end delivery: push batch branch + open the PR listing completed issues

    // Own cancellation token source — assigned per attempt, shared with every ExecuteAsync call. A retry gets a fresh one: never resume on a cancelled token.
    private CancellationTokenSource? _cts;

    /// <summary>Raised for each progress event this session's reporter receives — no global bus.</summary>
    public EventHandler<AgentProgressEventModel>? Progress;   // plain delegate field (not event): consumers +=/-= as usual, tests invoke directly — no behavior difference

    /// <summary>Fired on every state transition (reuses the existing WorkflowStatus enum).</summary>
    public EventHandler? StateChanged;

    private WorkflowStatus _state = WorkflowStatus.Pending;   // Pending → Running → Completed/Failed/Cancelled — Start/Retry own which moves are legal

    public WorkflowStatus State => _state;

    /// <summary>The progress object handed to every ExecuteAsync call: executor output comes back on this session only.</summary>
    private readonly Progress<AgentProgressEventModel> _reporter;

    public WorkflowSession(
        ProjectModel project,
        IReadOnlyList<IssueModel> issues,
        string? workflowName,
        IWorkflowSessionTracker tracker,
        IProjectSessionService promptSource,
        IWorkflowService workflowService,
        IIssueService issueService,
        IPullRequestService pullRequestService
    )
    {
        if (project == null) throw new ArgumentNullException(nameof(project));
        if (issues == null) throw new ArgumentNullException(nameof(issues));
        _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
        _promptSource = promptSource ?? throw new ArgumentNullException(nameof(promptSource));
        _workflowService = workflowService ?? throw new ArgumentNullException(nameof(workflowService));
        _issueService = issueService ?? throw new ArgumentNullException(nameof(issueService));
        _pullRequestService = pullRequestService ?? throw new ArgumentNullException(nameof(pullRequestService));

        Project = project;
        Issues = issues.ToList();   // copied: the session's list outlives any reordering of the source collection
        WorkflowName = workflowName;
        _reporter = new(RaiseProgress);

        _tracker.Register(this);    // self-register at construction (Changed fires here, outside any lock)
    }

    public CancellationTokenSource? Cts => _cts;     // test hook — lets tests observe which token a run used.

    /// <summary>Transitions the batch state (reuses WorkflowStatus), raising StateChanged on change.</summary>
    public void SetState(WorkflowStatus next)
    {
        if (_state == next) return;   // only real transitions fire — no event for a same-value re-set
        _state = next;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Start from Idle: guard, capture the prompt pack, then run every issue in order.</summary>
    public async Task StartAsync()
    {
        if (_state != WorkflowStatus.Pending) return;   // start is only legal from Idle — window buttons mirror state (Phase B binds them)

        var blockedBy = _tracker.Sessions.FirstOrDefault(
            s => !ReferenceEquals(s, this) && s.Project.Id == Project.Id && s.State == WorkflowStatus.Running);
        if (blockedBy != null)
        {
            RaiseProgress(new AgentProgressEventModel
            {
                Message = $"Start refused — '{blockedBy.WorkflowName}' is already running on project {Project.Name}. Only one run at a time per repository."
            });
            return;   // stay Pending: the next press re-evaluates the guard
        }

        await RunAsync(Issues);
    }

    /// <summary>Resume after Cancelled/Failed: drop issues whose persisted status is Completed, resume at step 1 on the first remaining issue.</summary>
    public async Task RetryAsync()
    {
        if (_state != WorkflowStatus.Cancelled && _state != WorkflowStatus.Failed) return;   // retry from Idle or Running has nothing to resume

        var refreshed = await _issueService.GetIssuesAsync(Issues.Select(i => i.Id), Project.Id);

        var remaining = new List<IssueModel>();
        foreach (var issue in Issues)   // snapshot order kept — the first non-completed is where step 1 resumes
        {
            var fresh = refreshed.FirstOrDefault(x => x.Id == issue.Id);
            if (fresh is null || fresh.Status != WorkflowStatus.Completed) remaining.Add(issue);
        }

        if (remaining.Count == 0)
        {
            RaiseProgress(new AgentProgressEventModel
            {
                Message = "Nothing to retry — every issue is already completed."
            });
            return;   // stay in the terminal state
        }

        await RunAsync(remaining);
    }

    private async Task RunAsync(IReadOnlyList<IssueModel> issues)
    {
        IDictionary<string, string> prompts;
        try
        {
            prompts = await _promptSource.LoadPromptsAsync();   // captured before the run begins — a run cannot see prompt changes made while it runs
        }
        catch (Exception ex)
        {
            RaiseProgress(new AgentProgressEventModel
            {
                Message = $"Workflow failed: {ex.Message}"
            });
            return;   // stay in the pre-run state, no token created yet
        }

        _cts = new CancellationTokenSource();
        SetState(WorkflowStatus.Running);

        var settings = Project.RepositorySettings;
        var batchBranch = settings is { Enabled: true, AutoPullRequest: true } && !string.IsNullOrWhiteSpace(settings.RepositoryUrl)
            ? BuildBatchBranchName(settings.BranchPrefix)   // one shared branch for the whole session — the PR opens onto it when the run completes
            : null;

        try
        {
            var done = 0;
            foreach (var issue in issues)      // one execute call per issue, sequential by design — same order the window was spawned with
            {
                if (_cts!.Token.IsCancellationRequested) break;   // checkpoint like today's loop top

                try
                {
                    await _workflowService.ExecuteAsync(
                        Project, new List<IssueModel> { issue }, prompts, WorkflowName, progress: _reporter, cancellationToken: _cts.Token, batchBranch: batchBranch);
                }
                catch (OperationCanceledException)
                {
                    break;   // cooperative cancel — the per-issue finally marks that row Cancelled/Failed like today does
                }

                done++;
            }

            if (batchBranch != null && !_cts!.Token.IsCancellationRequested)   // a cancelled run keeps its work local — no PR on an explicit stop
                await FinalizePullRequestAsync(batchBranch);

            SetState(_cts!.Token.IsCancellationRequested && done < issues.Count ? WorkflowStatus.Cancelled : WorkflowStatus.Completed);   // terminal state from the unwind reason, not an exception type: a late cancel after all work finished still reads Completed
        }
        catch (Exception ex)      // non-cancellation failure — today's outer-abort shape: the batch stops here
        {
            RaiseProgress(new AgentProgressEventModel
            {
                Message = $"Workflow failed: {ex.Message}"
            });
            SetState(WorkflowStatus.Failed);
        }
    }

    /// <summary>
    /// Session-end delivery: re-reads persisted statuses, pushes the batch branch, and opens (or refreshes) the pull request listing every completed issue.
    /// Best-effort by design — issue outcomes are the session's contract, so a push/PR failure reports loudly but never rewrites them.
    /// </summary>
    private async Task FinalizePullRequestAsync(string batchBranch)
    {
        try
        {
            var refreshed = await _issueService.GetIssuesAsync(Issues.Select(i => i.Id), Project.Id);
            var completed = Issues.Where(i => refreshed.FirstOrDefault(x => x.Id == i.Id)?.Status == WorkflowStatus.Completed).ToList();
            var outcome = await _pullRequestService.FinalizeBatchAsync(Project, batchBranch, completed, CancellationToken.None);
            RaiseProgress(new AgentProgressEventModel
            {
                Message = outcome.Url is null
                    ? $"No issues completed — no pull request created. Work stays on local branch '{batchBranch}'."
                    : $"{(outcome.Created ? "Created" : "Updated")} pull request with {outcome.CompletedIssueCount} issue(s): {outcome.Url}"
            });
        }
        catch (Exception ex)
        {
            RaiseProgress(new AgentProgressEventModel
            {
                Message = $"Pull request finalization failed: {ex.Message}. Work remains on local branch '{batchBranch}' — push it and open the pull request manually."
            });
        }
    }

    private static string BuildBatchBranchName(string? prefix)
    {
        prefix = string.IsNullOrWhiteSpace(prefix) ? "ai" : prefix.TrimEnd('/');
        return $"{prefix}/batch-{DateTime.Now:yyyyMMdd-HHmmss}";
    }

    /// <summary>Terminal (window close wires this in Phase B): cancels a live run, tears down its token source, and unregisters.</summary>
    public void Dispose()
    {
        if (_cts != null)
        {
            _cts.Cancel();   // close is the cancel-if-running path — no run outlives its window's teardown
            _cts.Dispose();
        }

        _tracker.Unregister(this);
    }

    private void RaiseProgress(AgentProgressEventModel e) => Progress?.Invoke(this, e);
}
