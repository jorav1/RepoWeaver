using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.ViewModels;

public partial class PromptsViewModel : ViewModelBase, IDisposable
{
    private readonly IProjectSessionService _projectSessionService;
    private readonly IPromptService _promptService;

    [ObservableProperty]
    private ObservableCollection<WorkflowDefinitionModel> _workflows = new();

    [ObservableProperty]
    private WorkflowDefinitionModel? _selectedWorkflow;

    [ObservableProperty]
    private ObservableCollection<WorkflowStepDefinitionModel> _steps = new();

    [ObservableProperty]
    private WorkflowStepDefinitionModel? _selectedStep;

    [ObservableProperty]
    private MarkdownEditorViewModel _editorViewModel;

    public PromptsViewModel(
        IProjectSessionService projectSessionService,
        IPromptService promptService,
        MarkdownEditorViewModel editorViewModel
    )
    {
        _projectSessionService =
            projectSessionService ?? throw new ArgumentNullException(nameof(projectSessionService));
        _promptService = promptService ?? throw new ArgumentNullException(nameof(promptService));
        _editorViewModel =
            editorViewModel ?? throw new ArgumentNullException(nameof(editorViewModel));

        // Subscribe to MainWindowViewModel's ProjectChanged event
        _projectSessionService.CurrentProjectChanged += OnCurrentProjectChanged;
    }

    private async void OnCurrentProjectChanged(object? sender, ProjectModel? project)
    {
        if (project == null)
            return;

        var workflows = await _promptService.GetWorkflowsAsync(project.Id);
        Workflows = new ObservableCollection<WorkflowDefinitionModel>(workflows);

        if (Workflows.Count > 0)
        {
            SelectedWorkflow = Workflows[0];
            await LoadStepsAsync();
        }

        // Refresh variables in the editor view model to ensure they match the new project
        await EditorViewModel.RefreshVariablesAsync();
    }

    public void Dispose()
    {
        _projectSessionService.CurrentProjectChanged -= OnCurrentProjectChanged;
    }

    // Same refresh path as WorkflowSetupViewModel — switching workflows must replace the step list, and
    // drop any stale step selected from a previous workflow (its template no longer applies).
    partial void OnSelectedWorkflowChanged(WorkflowDefinitionModel? value)
    {
        SelectedStep = null;

        _ = LoadStepsAsync();
    }

    private async Task LoadStepsAsync()
    {
        if (SelectedWorkflow == null)
            return;

        var steps = await _promptService.GetStepsForWorkflowAsync(SelectedWorkflow.Id);
        Steps = new ObservableCollection<WorkflowStepDefinitionModel>(steps);
    }

    partial void OnSelectedStepChanged(WorkflowStepDefinitionModel? value)
    {
        _ = SelectStepAsync(value);
    }

    [RelayCommand]
    private async Task SelectStepAsync(WorkflowStepDefinitionModel? step)
    {
        if (step == null)
            return;

        if (step.PromptTemplateId.HasValue)
        {
            // Read the template fresh from DB — the in-memory step model is a snapshot that goes stale after save.
            var content = await _promptService.GetTemplateContentAsync(step.PromptTemplateId.Value);
            await EditorViewModel.LoadTemplateAsync(step.PromptTemplateId.Value, content ?? step.PromptContent);
        }
        else
        {
            // If it's not a template, we load it as regular content.
            // We don't want to be in "Template Mode" if we are just editing a step's specific content.
            await EditorViewModel.LoadFileAsync(string.Empty, step.PromptContent);
        }
    }

    /// <summary>Pre-selects a workflow/step so its prompt template loads in the editor (called from WorkflowSetupView's edit button).</summary>
    public void SelectStepForEditing(Guid workflowId, WorkflowStepDefinitionModel step)
    {
        SelectedWorkflow = Workflows.FirstOrDefault(w => w.Id == workflowId);
        SelectedStep = step;   // OnSelectedStepChanged loads the template into the editor.
    }
}

