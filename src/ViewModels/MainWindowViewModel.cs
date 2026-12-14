using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection.Metadata.Ecma335;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;
using RepoWeaver.ViewModels;

namespace RepoWeaver.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    public ObservableCollection<NavigationItem> NavigationItems { get; } = new();

    [ObservableProperty]
    private ViewModelBase? _currentViewModel;

    [ObservableProperty]
    private NavigationItem? _selectedNavigationItem;

    [ObservableProperty]
    private ProjectModel? _currentProject;

    [ObservableProperty]
    private ObservableCollection<ProjectModel> _projects = new();

    [ObservableProperty]
    private string _projectName = "Welcome to Repoweaver";

    public event Action<ViewModelBase>? Navigated;

    [ObservableProperty]
    private string _currentViewName = "Issues";

    [ObservableProperty]
    private string _newProjectName = "";

    [ObservableProperty]
    private bool _isSidebarOpen = true;


[ObservableProperty]
private string _statusSummary = "";

[ObservableProperty]
private bool _isRunning;

    [ObservableProperty]
    private string _executionResult = "";

    [ObservableProperty]
    private bool _isPiDetected = true;   // optimistic: the button stays enabled until the probe proves otherwise.

    [ObservableProperty]
    private string _windowTitle = "Welcome to Repoweaver";

    private readonly IProjectSessionService _projectSessionService;

    private readonly ViewModelFactory _factory;

    private readonly IStorageService _storageService;

    private readonly IProjectService _projectService;

    // Cross-project running-session registry (Phase C): the bottom bar reads it, never global state.
    private readonly IWorkflowSessionTracker _sessionTracker;

    public MainWindowViewModel(
        ViewModelFactory factory,
        IProjectSessionService projectSessionService,
        IStorageService storageService,
        IProjectService projectService,
        IWorkflowSessionTracker sessionTracker
    )
    {
        _projectSessionService =
            projectSessionService ?? throw new ArgumentNullException(nameof(projectSessionService));

        _factory = factory;
        _storageService = storageService;
        _projectService = projectService;
        _sessionTracker = sessionTracker ?? throw new ArgumentNullException(nameof(sessionTracker));
        _sessionTracker.Changed += OnSessionsChanged;

        _projectSessionService.CurrentProjectChanged += OnCurrentProjectFromSession;

        Task.Run(() => LoadProjectsAsync());
        NavigationItems.Add(
            new NavigationItem
            {
                Title = "Issues / Tickets",

                ViewModel = factory.Create<IssuesViewModel>(),
            }
        );

     var workflowSetupView = factory.Create<WorkflowSetupViewModel>();
        NavigationItems.Add(
            new NavigationItem
            {
                Title = "Workflow",

                ViewModel = factory.Create<WorkflowSetupViewModel>(),
            }
        );

        var promptsViewModel = factory.Create<PromptsViewModel>();
        var promptsNavItem = new NavigationItem { Title = "Prompts", ViewModel = promptsViewModel };
        NavigationItems.Add(promptsNavItem);

        NavigationItems.Add(
            new NavigationItem
            {
                Title = "Settings",

                ViewModel =  factory.Create<SettingsViewModel>()
            }
        );


        NavigationItems.Add(
            new NavigationItem
            {
                Title = "History",

                ViewModel = factory.Create<HistoryViewModel>(),
            }
        );

        NavigationItems.Add(
            new NavigationItem
            {
                Title = "Knowledge Base",

                ViewModel = factory.Create<KnowledgeBaseViewModel>(),
            }
        );

        NavigationItems.Add(
            new NavigationItem
            {
                Title = "Wiki",
                ViewModel = factory.Create<DocumentationViewModel>()
            }
        );

        // Cross-view navigation hook (same pattern as ErrorService.Instance): child views jump to Prompts with a step pre-selected.
        OpenPromptInEditor = (workflow, step) => Dispatcher.UIThread.Post(() =>
        {
            if (workflow == null || step == null) return;

            promptsViewModel.SelectStepForEditing(workflow.Id, step);
            Navigate(promptsNavItem);   // SelectedNavigationItem change swaps the ContentControl to PromptsView.
        });

        SelectedNavigationItem = NavigationItems.First();
        // Probe pi off the UI thread (a missing binary can't block startup); flip the title + button on the result.
        _ = Task.Run(() =>
        {
            var detected = PiProcessService.IsAvailable();
            Dispatcher.UIThread.Post(() => { IsPiDetected = detected; UpdateWindowTitle(); });
        });

    }

    /// <summary>Fired by child views (WorkflowSetupViewModel edit button) to open PromptsView with a workflow/step pre-selected.</summary>
    internal static Action<WorkflowDefinitionModel?, WorkflowStepDefinitionModel?>? OpenPromptInEditor;

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarOpen = !IsSidebarOpen;
    }


    [RelayCommand]
    private void Navigate(NavigationItem? item)
    {
        if (item is null)
            return;

        SelectedNavigationItem = item;
        CurrentViewModel = item.ViewModel;

        Navigated?.Invoke(CurrentViewModel);
    }

    [RelayCommand]
    private async Task LoadProjectsAsync()
    {
        var projects = await _projectService.GetProjectsAsync();
        Projects = new ObservableCollection<ProjectModel>(projects);

        if (CurrentProject == null && projects.Any())
        {
            CurrentProject = projects.First();
            await _projectSessionService.SetCurrentProjectAsync(CurrentProject);
        }
    }

    [RelayCommand]
    private void OpenCreateProjectWindow()
    {
        var vm = _factory.Create<CreateNewProjectViewModel>();
        var window = new RepoWeaver.Views.CreateNewProjectFormWindow();
        window.SetViewModel(vm);
        window.Show();
    }

    // Status bar summary: running sessions only, joined per decision doc (Phase C); empty string when nothing runs.
    private void OnSessionsChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(SyncStatusSummary);

    private void SyncStatusSummary()
        => StatusSummary = string.Join(" | ", _sessionTracker.Sessions.Where(s => s.State == WorkflowStatus.Running).Select(s => $"Project: {s.Project.Name} - {s.WorkflowName}"));

    partial void OnSelectedNavigationItemChanged(NavigationItem? value)
    {
        if (value is not null)
            Navigate(value);
    }

    // Session-driven refresh: a freshly created project is not in the dropdown yet — reload, then select by Id so ComboBox matches a real row.
    private void OnCurrentProjectFromSession(object? sender, ProjectModel? project) => Dispatcher.UIThread.Post(async () =>
    {
        if (project != null && !Projects.Contains(project))
            await LoadProjectsAsync();   // new project — rebuild list.

        CurrentProject = Projects.FirstOrDefault(p => p.Id == project?.Id);
    });

    // Title bar text: the Pi warning wins whenever the probe found no pi; otherwise the project name (or the welcome fallback).
    private void UpdateWindowTitle()
        => WindowTitle = IsPiDetected
            ? (CurrentProject?.Name ?? "Welcome to Repoweaver")
            : "Pi agent not detected. Make sure you have installed it and configured it. More information at https://pi.dev";

    partial void OnCurrentProjectChanged(ProjectModel? value)
    {
        ProjectName = value?.Name ?? "Welcome to Repoweaver";
        UpdateWindowTitle();
        if (value is null) return;
        _ = _projectSessionService.SetCurrentProjectAsync(value);
    }
}
