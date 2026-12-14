using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;
using RepoWeaver.Views;

namespace RepoWeaver.ViewModels;

public partial class IssuesViewModel : ViewModelBase, IDisposable
{
    private readonly IProjectSessionService _projectSessionService;
    private readonly IIssueService _issueService;
    private readonly IWorkflowService _workflowService;
    private readonly IPullRequestService _pullRequestService;
    private readonly IStorageService _storageService;
    private readonly IWorkflowSessionTracker _sessionTracker;   // sessions self-register into it (Phase A.3)
    private readonly IOpenAiChatService _openAiChatService;
    private readonly IAgentControlService? _agentControl;   // steering router — DI always provides it; tests may omit.

    private Guid? _currentProjectId;

    public IssuesViewModel(
        IProjectSessionService projectSessionService,
        IIssueService issueService,
        IWorkflowService workflowService,
        IPullRequestService pullRequestService,
        IStorageService storageService,
        IWorkflowSessionTracker sessionTracker,
        IOpenAiChatService openAiChatService,
        IAgentControlService? agentControl = null
    )
    {
        _agentControl = agentControl;
        _sessionTracker = sessionTracker ?? throw new ArgumentNullException(nameof(sessionTracker));
        _projectSessionService =
            projectSessionService ?? throw new ArgumentNullException(nameof(projectSessionService));
        _issueService = issueService ?? throw new ArgumentNullException(nameof(issueService));
        _workflowService =
            workflowService ?? throw new ArgumentNullException(nameof(workflowService));
        _pullRequestService = pullRequestService ?? throw new ArgumentNullException(nameof(pullRequestService));
        _storageService = storageService ?? throw new ArgumentNullException(nameof(storageService));
        _openAiChatService = openAiChatService ?? throw new ArgumentNullException(nameof(openAiChatService));

        // Execution progress no longer routes here — per-session events live on WorkflowSession (Phase B cutover).
        _projectSessionService.CurrentProjectChanged += OnCurrentProjectChanged;

        _projectSessionService.IssuesUpdated += OnIssuesUpdated;
    }

    private async void OnCurrentProjectChanged(object? sender, ProjectModel? project)
    {
        await Task.Yield(); 

        if (project == null)
        {
            _currentProjectId = null;
            RemoteIssuesEnabled = false;
            return;
        }

        _currentProjectId = project.Id;
        RemoteIssuesEnabled = project.EnableRemoteIssues;
        RefreshRemoteFetchPanel();
        await FetchIssuesAsync();
        await LoadWorkflowsAsync();
    }

    private async void OnIssuesUpdated(object? sender, EventArgs e)
    {
        await FetchIssuesAsync();
    }

    public void Dispose()
    {
        _projectSessionService.CurrentProjectChanged -= OnCurrentProjectChanged;
        _projectSessionService.IssuesUpdated -= OnIssuesUpdated;
    }

    // Non-completed issues (pending/running/failed/cancelled) — first tab, where workflow controls live.
    [ObservableProperty]
    private ObservableCollection<IssueModel>? _issues;

    // Issues completed by a workflow (merged to main) — second tab, read-only.
    [ObservableProperty]
    private ObservableCollection<IssueModel> _completedIssues = new();

    [ObservableProperty]
    private IssueModel? _selectedIssue;
    [ObservableProperty]
    private bool _isCreatingIssue;

    [ObservableProperty]
    private string _newIssueTitle = "";

    [ObservableProperty]
    private string _newIssueBody = "";

    [ObservableProperty]
    private string _newIssueAuthor = "";

    [ObservableProperty]
    private string _newIssueState = "Open";

    [ObservableProperty]
    private string _selectedWorkflowName = "";

    [ObservableProperty]
    private ObservableCollection<string> _availableWorkflows = new();

    // Remote-fetch side panel state — snapshot of the current issue configuration, refreshed on toggle/project change.
    [ObservableProperty]
    private bool _isRemoteFetchPaneExpanded;

    [ObservableProperty]
    private string _remoteProviderName = "";

    [ObservableProperty]
    private string _remoteBaseUrl = "";

    [ObservableProperty]
    private string _remoteOwnerOrOrganization = "";

    [ObservableProperty]
    private string _remoteRepositoryOrProject = "";

    // Expressions of every enabled stored filter — shown read-only in the pane, fused into the fetch query by the service.
    [ObservableProperty]
    private ObservableCollection<string> _enabledFilterExpressions = new();

    [ObservableProperty]
    private bool _areRemoteCredentialsRequired;

    [ObservableProperty]
    private bool _remoteIssuesEnabled = true;   // mirrors ProjectModel.EnableRemoteIssues — gates the remote-fetch buttons


    // The buttons pass the clicked issue via CommandParameter — SelectedIssue is not reliable here: a Button swallows the pointer press, so clicking a button on an unselected row never selects it.
    [RelayCommand]
    private void MoveIssueUp(IssueModel? issue = null)
    {
        issue ??= SelectedIssue;
        if (Issues == null || issue == null) return;
        int index = Issues.IndexOf(issue);
        if (index > 0)
        {
            var item = Issues[index];
            Issues.RemoveAt(index);
            Issues.Insert(index - 1, item);
            RenumberIssues();
        }
    }

    [RelayCommand]
    private void MoveIssueDown(IssueModel? issue = null)
    {
        issue ??= SelectedIssue;
        if (Issues == null || issue == null) return;
        int index = Issues.IndexOf(issue);
        if (index < Issues.Count - 1)
        {
            var item = Issues[index];
            Issues.RemoveAt(index);
            Issues.Insert(index + 1, item);
            RenumberIssues();
        }
    }

    [RelayCommand]
    private void RemoveIssue(IssueModel? issue = null)
    {
        issue ??= SelectedIssue;
        if (Issues == null || issue == null) return;
        Issues.Remove(issue);
        if (ReferenceEquals(SelectedIssue, issue))
            SelectedIssue = null;
        RenumberIssues();
    }

    private void RenumberIssues()
    {
        if (Issues != null)
            for (var i = 0; i < Issues.Count; i++)
                Issues[i].Order = i + 1;
        for (var i = 0; i < CompletedIssues.Count; i++)
            CompletedIssues[i].Order = i + 1;
    }

    // Shared persistence for the manual status toggles — refetch so the row physically moves between the Active and Completed tabs.
    private async Task SetIssueStatusAsync(IssueModel? issue, WorkflowStatus status)
    {
        if (issue == null || !_currentProjectId.HasValue) return;
        try
        {
            await _issueService.UpdateIssueStatusAsync(_currentProjectId.Value, issue.RemoteIssueId, status);
            await FetchIssuesAsync();
        }
        catch (Exception ex)
        {
            ErrorService.Instance.ReportError("Failed to update issue status.", ex);
        }
    }

    [RelayCommand]
    private async Task MarkComplete(IssueModel? issue = null)
    {
        await SetIssueStatusAsync(issue ?? SelectedIssue, WorkflowStatus.Completed);
    }

    [RelayCommand]
    private async Task ReopenIssue(IssueModel? issue = null)
    {
        await SetIssueStatusAsync(issue ?? SelectedIssue, WorkflowStatus.Pending);
    }

    // Deletes a completed issue from the database — irreversible, so confirm first. No SelectedIssue fallback: never delete a row the user didn't click.
    [RelayCommand]
    private async Task DeleteIssue(IssueModel? issue = null)
    {
        if (issue == null || !_currentProjectId.HasValue) return;

        var lifetime = Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        if (lifetime?.MainWindow is not { } owner) return;

        var dialog = new ConfirmDialog { Message = $"Permanently delete issue '{issue.Title}'?" };
        await dialog.ShowDialog(owner);
        if (dialog.Result != true) return;

        try
        {
            await _issueService.DeleteIssueAsync(_currentProjectId.Value, issue.RemoteIssueId);
            if (ReferenceEquals(SelectedIssue, issue)) SelectedIssue = null;
            await FetchIssuesAsync();
        }
        catch (Exception ex)
        {
            ErrorService.Instance.ReportError("Failed to delete issue.", ex);
        }
    }



 
 
 public ICommand ProcessAllIssuesCommand =>
 new RelayCommand(() => ProcessAllIssuesAsync());   // hub window opens Idle — no auto-start (Phase B)


 
 
 [RelayCommand]
 public async Task CreateIssue()
    {
        IsCreatingIssue = true;
        await Task.Yield();
    }

    [RelayCommand]
    private void CancelCreateIssue()
    {
        IsCreatingIssue = false;
    }

    [RelayCommand]
    public async Task SubmitNewIssue()
    {
        if (string.IsNullOrWhiteSpace(NewIssueTitle) || !_currentProjectId.HasValue) return;

        var newIssue = new IssueModel
        {
            RemoteIssueId = Guid.NewGuid().ToString(), 
            Title = NewIssueTitle,
            Description = NewIssueBody,
            Author = NewIssueAuthor,
            State = NewIssueState,
            CreatedAt = DateTime.UtcNow,
            ProjectId = _currentProjectId.Value,
        };

        try
        {
            await _issueService.SaveIssueAsync(newIssue);
            NewIssueTitle = "";
            NewIssueBody = "";
            NewIssueAuthor = "";
            IsCreatingIssue = false;
            await FetchIssuesAsync();
        }
        catch (Exception ex)
        {
            ErrorService.Instance.ReportError("Failed to create issue.", ex);
            IsCreatingIssue = false;
        }
    }
    [RelayCommand]
    private async Task FetchIssuesAsync()
    {
        if (!_currentProjectId.HasValue) return;
        try
        {
            var issues = await _issueService.GetIssuesAsync(_currentProjectId.Value);
            // Completed issues move to their own tab; the active list keeps everything else.
            Issues = new ObservableCollection<IssueModel>(issues.Where(i => i.Status != WorkflowStatus.Completed));
            CompletedIssues = new ObservableCollection<IssueModel>(issues.Where(i => i.Status == WorkflowStatus.Completed));
            RenumberIssues();
        }
        catch (Exception ex) { ErrorService.Instance.ReportError($"Failed to fetch issues: {ex.Message}", ex); }
    }
    // Collapsible remote-fetch side panel — same idiom as MarkdownEditor's variables pane (bool + IsVisible-bound border).
    [RelayCommand]
    private void ToggleRemoteFetchPane()
    {
        IsRemoteFetchPaneExpanded = !IsRemoteFetchPaneExpanded;
        if (IsRemoteFetchPaneExpanded) 
        {
            RefreshRemoteFetchPanel();
        }
    }

    // Non-editable snapshot of the project's default/first enabled source + its first filter expression.
    private void RefreshRemoteFetchPanel()
    {
        var config = _projectSessionService.CurrentProject?.IssueConfiguration;
        if (config == null || !config.Sources.Any()) return;
        var source =
            config.Sources.FirstOrDefault(s => s.IsDefault && s.Enabled) ?? config.Sources.FirstOrDefault(s => s.Enabled);
        RemoteProviderName = source != null ? source.Provider.ToString() : "";
        RemoteBaseUrl = source?.BaseUrl ?? "";
        RemoteOwnerOrOrganization = source?.OwnerOrOrganization ?? "";
        RemoteRepositoryOrProject = source?.RepositoryOrProject ?? "";
        EnabledFilterExpressions = new ObservableCollection<string>(
            config.Filters.Where(f => f.Enabled).Select(f => f.FilterExpression));
        AreRemoteCredentialsRequired =
            source != null && string.IsNullOrWhiteSpace(source.Username)
                && (string.IsNullOrWhiteSpace(source.Password) || string.IsNullOrWhiteSpace(source.AccessToken));
    }

    [RelayCommand]
    private async Task FetchFromSourceAsync()
    {
        if (!_currentProjectId.HasValue) return;
        if (!RemoteIssuesEnabled) return;   // remote issues switched off for this project
        var configEntity = await _issueService.GetIssueConfigurationAsync(_currentProjectId.Value);
        if (configEntity == null || !configEntity.Sources.Any(s => s.Enabled)) return;

        // All enabled filters ride in configEntity; the service fuses them into the request query string.
        var sourceEntity =
            configEntity.Sources.FirstOrDefault(s => s.IsDefault && s.Enabled) ?? configEntity.Sources.First(s => s.Enabled);
        await _issueService.FetchFromSourceAsync(sourceEntity, configEntity);

        // Refetch both tabs from the DB so saved remote issues show up in the list.
        if (_currentProjectId.HasValue) await FetchIssuesAsync();
    }

    [RelayCommand]
    private async Task LoadWorkflowsAsync()
    {
        if (!_currentProjectId.HasValue)
            return;

        var workflows = await _workflowService.GetAvailableWorkflowsAsync(_currentProjectId.Value);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => 
        {
            AvailableWorkflows.Clear();
            foreach (var w in workflows) AvailableWorkflows.Add(w);
        });
    }


    // Opens the hub window in Idle holding every active issue — no auto-start (decision: close is terminal, Start lives in the window).
    private void ProcessAllIssuesAsync()
    {
        if (!_currentProjectId.HasValue || Issues == null) return;

        var session = new WorkflowSession(
            _projectSessionService.CurrentProject!,
            Issues.ToList(),          // snapshot: the window holds exactly what it was spawned with (doc decision)
            SelectedWorkflowName,
            _sessionTracker,
            _projectSessionService,   // prompt source for Start/Retry snapshots
            _workflowService,
            _issueService,             // retry refresh source
            _pullRequestService       // session-end PR delivery
        );

        var vm = new WorkflowExecutionViewModel(session, _agentControl);
        var window = new RepoWeaver.Views.WorkflowExecutionWindow { DataContext = vm };
        window.Show();   // Close is terminal: the code-behind disposes VM → session (cancel-if-running + unregister)
    }

    [RelayCommand]
    private async Task AddIssueContextAsync(IssueModel issue)
    {
        if (issue == null || !_currentProjectId.HasValue) return;

        var dialog = new IssueContextDialog();
        dialog.DataContext = new IssueContextDialogViewModel(
            async context =>
            {
                // 1. Add to local model and save
                issue.Context.Add(context);
                issue.RefreshContext();
                await _issueService.SaveIssueAsync(issue);

                // 2. Immediate processing if it's a local file (Image/SourceFile)
                if (_projectSessionService.CurrentProject != null && context.Type != IssueContextType.Url) 
                {
                    try {
                        await _issueService.ProcessLocalContextAsync(
                            issue.Id, 
                            _projectSessionService.CurrentProject);
                    } catch (Exception ex) {
                         System.Diagnostics.Debug.WriteLine($"Immediate processing failed: {ex.Message}");
                    }
                }
            },
            _storageService
        );

        var lifetime = Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
        if (lifetime?.MainWindow != null)
        {
            await dialog.ShowDialog<object?>(lifetime. MainWindow);
        }
    }

    // Opens the enhance dialog for one issue: original vs AI-enhanced, LLM call in between.
    [RelayCommand]
    private async Task EnhanceDescriptionAsync(IssueModel issue)
    {
        if (issue == null || !_currentProjectId.HasValue) return;

        // Enhancement uses its own endpoint triple when configured; otherwise it falls back to the vision connection so existing projects keep working.
        var project = _projectSessionService.CurrentProject;
        if (project == null) return;

        var (endpoint, modelName, authToken) = string.IsNullOrWhiteSpace(project.IssueEnhancementEndpoint)
            ? (project.LlmEndPoint, project.VisionModelName, project.LlmAuthToken)
            : (project.IssueEnhancementEndpoint, project.IssueEnhancementModelName, project.IssueEnhancementAuthToken);

        bool saved = false;
        Func<string, Task> onSave = async text =>
        {
            issue.Description = text;
            await _issueService.SaveIssueAsync(issue);
            saved = true;   // captured flag: only refetch the list when a "Use this" actually landed
        };

        var vm = new IssueEnhancementDialogViewModel(
            issue.Description,
            async text => await _openAiChatService.EnhanceIssueDescriptionAsync(
                endpoint, modelName, authToken, text, CancellationToken.None),
            onSave);

        var dialog = new IssueEnhancementDialog { DataContext = vm };
        vm.CloseRequested += () => dialog.Close();   // Cancel or successful save both close w/o further state

        var lifetime = Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
        if (lifetime?.MainWindow != null)
        {
            // 94% of the main window, centered over it → ≈3% margins all round.
            dialog.Width = lifetime.MainWindow.Bounds.Width * 0.94;
            dialog.Height = lifetime.MainWindow.Bounds.Height * 0.94;

            await dialog.ShowDialog(lifetime.MainWindow);

            if (saved)
                await FetchIssuesAsync();   // IssueModel.Description is a plain field — refetch updates the list rows
        }
    }
}
