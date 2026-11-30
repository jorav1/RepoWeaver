using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.ViewModels;

public partial class HistoryViewModel : ViewModelBase
{
    private readonly IProjectSessionService _projectSessionService;

    private readonly IHistoryService _historyService;

    [ObservableProperty]
    private ObservableCollection<WorkflowRunModel> historyRuns = [];

    [ObservableProperty]
    private WorkflowRunModel? selectedRun;

    [ObservableProperty]
    private WorkflowEventModel? selectedEvent;

    // Empty-state hints: the app has no value-converter infrastructure, so plain bools keep the XAML honest.
    [ObservableProperty]
    private bool showNoRunsHint;

    [ObservableProperty]
    private bool showSelectRunHint;

    [ObservableProperty]
    private bool showNoStepsHint;

    [ObservableProperty]
    private bool hasSelectedStep;

    [ObservableProperty]
    private bool hasSelectedRun;

    public HistoryViewModel(
        IHistoryService historyService,
        IProjectSessionService projectSessionService
    )
    {
        _projectSessionService = projectSessionService;
        _historyService = historyService;

        _projectSessionService.CurrentProjectChanged += OnCurrentProjectChanged;
    }

    private async void OnCurrentProjectChanged(object? sender, ProjectModel? e)
    {
        await LoadAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        HistoryRuns.Clear();

        SelectedRun = null;
        SelectedEvent = null;

        var project = _projectSessionService.CurrentProject;

        if (project == null)
            return;

        var runs = await _historyService.GetRunsAsync(project.Id);

        foreach (var run in runs.OrderByDescending(x => x.StartedAt))
        {
            // Timeline order + per-step offset from run start, annotated once at load.
            run.Events.Sort((a, b) => a.Timestamp.CompareTo(b.Timestamp));
            foreach (var e in run.Events)
                e.RelativeTime = HistoryDisplay.FormatOffset(e.Timestamp - run.StartedAt);

            HistoryRuns.Add(run);
        }

        ShowNoRunsHint = HistoryRuns.Count == 0;
        SelectedRun = HistoryRuns.FirstOrDefault();
    }

    partial void OnSelectedRunChanged(WorkflowRunModel? value)
    {
        SelectedEvent = value?.Events.OrderBy(x => x.Timestamp).FirstOrDefault();
        HasSelectedRun = value is not null;
        ShowSelectRunHint = value is null;
        ShowNoStepsHint = value is not null && value.Events.Count == 0;
    }

    partial void OnSelectedEventChanged(WorkflowEventModel? value)
    {
        HasSelectedStep = value is not null;
    }
}
