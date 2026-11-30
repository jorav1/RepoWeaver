using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using RepoWeaver.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.ViewModels;

public partial class WorkflowSetupViewModel : ViewModelBase
{
    private readonly IProjectSessionService _projectSessionService;
    private readonly IPromptService _promptService;

    [ObservableProperty]
    private ObservableCollection<WorkflowDefinitionModel> _workflows = new();

    [ObservableProperty]
    private WorkflowDefinitionModel? _selectedWorkflow;

    [ObservableProperty]
    private ObservableCollection<WorkflowStepDefinitionModel> _steps = new();

    // Left-pane split lists (same model references as Steps): active/enabled on top, disabled below.
    [ObservableProperty]
    private ObservableCollection<WorkflowStepDefinitionModel> _activeSteps = new();

    [ObservableProperty]
    private ObservableCollection<WorkflowStepDefinitionModel> _disabledSteps = new();

    [ObservableProperty]
    private WorkflowStepDefinitionModel? _selectedStep;

    [ObservableProperty]
    private ObservableCollection<PromptTemplateModel> _promptTemplates = new();

    [ObservableProperty]
    private string _stepName = "";


    [ObservableProperty]
    private string _stepDescription = "";

    [ObservableProperty]
    private bool _stepContinueOnFailure;

    [ObservableProperty]
    private int _stepRetryCount;

    [ObservableProperty]
    private string _stepOutputVariable = "";

    // Read-only display of the step's auto-created prompt template (edit happens in PromptsView).
    [ObservableProperty]
    private string _stepPromptTemplateName = "";

    [ObservableProperty]
    private string _stepModelName = "";

    // Run gate: dropdown over sibling steps; save derives '{Name}Output' — matches the auto-registered '<Name>Output' variable per step. Composite/documenter roles hide these inputs by design.
    [ObservableProperty]
    private ObservableCollection<string> _requiredStepsOptions = new();

    /// <summary>Selected row text (a sibling's Name); "" = always run.</summary>
    [ObservableProperty]
    private string? _selectedRequiredStepName;

    [ObservableProperty]
    private bool _showConditionInputs = true;

    // Role note shown instead of the condition inputs for composite/documenter roles.
    [ObservableProperty]
    private bool _showRoleNote;

    [ObservableProperty]
    private string? _roleNoteText = "";

    // Required case-sensitive substring of the named step's raw output for the gate to pass (forks); empty = off.
    [ObservableProperty]
    private string _stepRequiredString = "";

    public WorkflowSetupViewModel(
        IProjectSessionService projectSessionService,
        IPromptService promptService
    )
    {
        _projectSessionService =
            projectSessionService ?? throw new ArgumentNullException(nameof(projectSessionService));
        _promptService = promptService ?? throw new ArgumentNullException(nameof(promptService));

        _projectSessionService.CurrentProjectChanged += OnCurrentProjectChanged;
    }

    private async void OnCurrentProjectChanged(object? sender, ProjectModel? project)
    {
        if (project == null)
            return;

        await LoadWorkflowsAsync();
    }

    public async Task LoadWorkflowsAsync()
    {
        var project = _projectSessionService.CurrentProject;
        if (project == null)
            return;

        var workflows = await _promptService.GetWorkflowsAsync(project.Id);
        Workflows = new ObservableCollection<WorkflowDefinitionModel>(workflows);

        if (Workflows.Count > 0)
        {
            SelectedWorkflow = Workflows[0];
            await LoadStepsAsync();
        }
    }

    private async Task LoadStepsAsync()
    {
        if (SelectedWorkflow == null)
            return;

        var steps = await _promptService.GetStepsForWorkflowAsync(SelectedWorkflow.Id);
        Steps = new ObservableCollection<WorkflowStepDefinitionModel>(steps);

        // Split into the two left-pane lists; selection and right pane survive because references are shared.
        ActiveSteps.Clear(); DisabledSteps.Clear();
        foreach (var s in steps)
            if (s.Enabled) ActiveSteps.Add(s); else DisabledSteps.Add(s);
        await LoadPromptTemplatesAsync();
    }

    private async Task LoadPromptTemplatesAsync()
    {
        var project = _projectSessionService.CurrentProject;
        if (project == null)
            return;

        var templates = await _promptService.GetPromptTemplatesAsync(project.Id);
        PromptTemplates = new ObservableCollection<PromptTemplateModel>(templates);
    }

    partial void OnSelectedWorkflowChanged(WorkflowDefinitionModel? value)
    {
        _ = LoadStepsAsync();
    }



    partial void OnSelectedStepChanged(WorkflowStepDefinitionModel? value)
    {
        if (value == null)
        {
            StepName = "";
            StepDescription = "";
            StepContinueOnFailure = false;
            StepRetryCount = 0;
            RequiredStepsOptions.Clear();
            SelectedRequiredStepName = null;
            ShowRoleNote = false;
            RoleNoteText = null;
            StepRequiredString = "";
            StepOutputVariable = "";
            StepPromptTemplateName = "";
            _stepModelName = ""; // Reset model name if step is cleared
            return;
        }

        StepName = value.Name;
        StepDescription = value.Description;
        StepRequiredString = value.RequiredString ?? "";
        StepContinueOnFailure = value.ContinueOnFailure;
        StepRetryCount = value.RetryCount;
        StepOutputVariable = value.OutputVariable;

        RefreshRunGateEditors(value);   // dropdown options + auto-select from stored condition + role visibility.
        // No dropdown: the template is auto-created with the step; show its name read-only.
        StepPromptTemplateName = PromptTemplates.FirstOrDefault(t => t.Id == value.PromptTemplateId)?.Name ?? "";

        // Use ModelName from step, or fallback to Project's DefaultModelName if empty/null
        var projectDefault = _projectSessionService.CurrentProject?.DefaultModelName ?? "";
        StepModelName = !string.IsNullOrWhiteSpace(value.ModelName) ? value.ModelName : projectDefault;
    }

    /// <summary>Fills the required-step dropdown (siblings only — self-gating never fires), auto-selects from the stored condition, hides run inputs for composite/documenter roles.</summary>
    private void RefreshRunGateEditors(WorkflowStepDefinitionModel value)
    {
        RequiredStepsOptions.Clear();
        RequiredStepsOptions.Add("");   // blank row = always run.
        foreach (var s in ActiveSteps.Where(s => !ReferenceEquals(s, value)))
            if (!string.IsNullOrWhiteSpace(s.Name))
                RequiredStepsOptions.Add(s.Name);

        SelectedRequiredStepName = ResolveSelectedRequiredStep(value.Condition);

        string? note = null;
        switch (value.Role)
        {
            case PromptRole.Worker:
                note = "The worker/reviewer retry composite always runs when a worker exists — the reviewer re-runs it until approval or RetryCount is exhausted, fatal by design."; break;
            case PromptRole.Reviewer:
                note = "This reviewer is owned by its worker's composite: every attempt ends here (cap: RetryCount) and both condition fields are ignored in code, so none apply to this step."; break;
            case PromptRole.Documenter:
                note = "Documenter runs whenever project documentation is enabled and feeds the doc commit rather than step variables — no run inputs apply to it."; break;
        }

        ShowConditionInputs = note == null;
        ShowRoleNote = note != null;
        if (note is not null)
            RoleNoteText = note;
    }

    /// <summary>Reverse-derives the dropdown row from a stored condition: strips legacy brackets + the Output suffix, matches a sibling step name; "" when nothing matches.</summary>
    private string ResolveSelectedRequiredStep(string? condition)
    {
        var raw = (condition ?? "").Trim();
        while (raw.StartsWith("{") && raw.EndsWith("}"))
            raw = raw.Substring(1, raw.Length - 2);

        if (!string.IsNullOrWhiteSpace(raw) && raw.EndsWith("Output", StringComparison.Ordinal))
            raw = raw.Substring(0, raw.Length - "Output".Length).Trim();

        return ActiveSteps.FirstOrDefault(s => s.Name == raw)?.Name ?? "";
    }

    /// <summary>Add a step to the selected workflow; PromptService.CreateStepAsync persists it plus its prompt template and registers '<Name>Output' as project variable.</summary>
    [RelayCommand]
    private async Task CreateStepAsync()
    {
        if (SelectedWorkflow == null || _projectSessionService.CurrentProject is not { } project)
            return;

        bool created = false;
        string? createdName = null;

        var dialogVm = new CreateStepDialogViewModel(async (name, description) =>
        {
            var step = await _promptService.CreateStepAsync(project.Id, SelectedWorkflow!.Id,
                new WorkflowStepDefinitionModel { Name = name, Description = description }, CancellationToken.None);
            createdName = step.Name;
            created = true;
        });

        var dialog = new CreateStepDialog { DataContext = dialogVm };

        dialogVm.CloseRequested += () => dialog.Close();   // Cancel or successful save both close w/o further state.

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime &&
            lifetime.MainWindow != null)
        {
            await dialog.ShowDialog(lifetime.MainWindow);

            if (created)
            {
                await LoadStepsAsync();
                await LoadPromptTemplatesAsync();   // template row must exist before OnSelectedStepChanged matches it by Id.

                SelectedStep = Steps.FirstOrDefault(s => s.Name == createdName);   // show the new step in right pane.
            }
        }
    }

    /// <summary>Create a new active workflow definition and select it; OnSelectedWorkflowChanged loads its steps.</summary>
    [RelayCommand]
    private async Task CreateWorkflowAsync()
    {
        if (_projectSessionService.CurrentProject is not { } project)
            return;

        bool created = false;
        WorkflowDefinitionModel? newWorkflow = null;

        var dialogVm = new CreateWorkflowDialogViewModel(async (name, description) =>
        {
            newWorkflow = await _promptService.CreateWorkflowAsync(project.Id, name, description);
            created = true;
        });

        var dialog = new CreateWorkflowDialog { DataContext = dialogVm };

        dialogVm.CloseRequested += () => dialog.Close();   // Cancel or successful save both close w/o further state.

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime &&
            lifetime.MainWindow != null)
        {
            await dialog.ShowDialog(lifetime.MainWindow);

            if (created && newWorkflow != null)
            {
                // Select before the change event fires: OnSelectedWorkflowChanged must load steps against an already-current list.
                SelectedWorkflow = newWorkflow;
                Workflows.Add(newWorkflow);
            }
        }
    }

    [RelayCommand]
    private async Task SaveStepAsync()
    {
        if (SelectedStep == null)
            return;

        // Update the model from the properties before saving
        SelectedStep.Name = StepName;
        SelectedStep.Description = StepDescription;
        if (ShowConditionInputs)   // composite/documenter roles are handled in code — stored values stay untouched, runtime ignores them.
        {
            SelectedStep.Condition = string.IsNullOrWhiteSpace(SelectedRequiredStepName)
                ? null
                : "{" + SelectedRequiredStepName!.Trim() + "Output}";   // '<Name>Output' is the registered variable name the service gate looks up.
            SelectedStep.RequiredString = StepRequiredString;
        }
        SelectedStep.ContinueOnFailure = StepContinueOnFailure;
        SelectedStep.RetryCount = StepRetryCount;
        // If user cleared the textbox, we might want to keep it empty in model so fallback works elsewhere, 
        // or explicitly set it. User said "if string is empty/null, use DefaultModelName".
        // This implies if they leave it blank, the step doesn't HAVE a specific name and uses default.
        SelectedStep.ModelName = StepModelName;

        await _promptService.SaveStepAsync(SelectedStep, CancellationToken.None);
        // Refresh steps to ensure UI is in sync with DB
        await LoadStepsAsync();
    }

    [RelayCommand]
    private void SelectStep()
    {
        SelectedStep = null;
    }

    /// <summary>Jump to PromptsView with this step's prompt template pre-selected.</summary>
    [RelayCommand]
    private void OpenPromptEditor()
    {
        if (SelectedStep == null || SelectedWorkflow == null) return;

        MainWindowViewModel.OpenPromptInEditor?.Invoke(SelectedWorkflow, SelectedStep);   // Hook owned by MainWindowViewModel.
    }

    [RelayCommand]
    private async Task SaveWorkflowAsync()
    {
        if (SelectedWorkflow == null)
            return;

        await _promptService.SaveWorkflowAsync(SelectedWorkflow, CancellationToken.None);

        // The workflow save only writes the definition — persist every step so edited orders stick.
        foreach (var s in Steps)
            await _promptService.SaveStepAsync(s, CancellationToken.None);
    }

    /// <summary>Swap the selected step up within the ACTIVE list only — disabled steps are never touched.</summary>
    [RelayCommand]
    private void MoveStepUp()
    {
        if (SelectedStep == null)
            return;
        var index = ActiveSteps.IndexOf(SelectedStep);
        if (index > 0)
        {
            // Move, not indexer swap: the item never leaves the collection, so list selection survives.
            ActiveSteps.Move(index, index - 1);

            RenumberOrders();   // orders persisted by Save Workflow.
        }
    }

    /// <summary>Swap the selected step down within the ACTIVE list only.</summary>
    [RelayCommand]
    private void MoveStepDown()
    {
        if (SelectedStep == null)
            return;
        var index = ActiveSteps.IndexOf(SelectedStep);
        if (index < ActiveSteps.Count - 1)
        {
            // Target i+2 lands the item after its original neighbour — same swap, one ItemMoved.
            ActiveSteps.Move(index, index + 2);

            RenumberOrders();
        }
    }

    /// <summary>Right-pane button: moves the selected step between ENABLED and DISABLED, then persists.</summary>
    [RelayCommand]
    private async Task ToggleStepEnabled()
    {
        if (SelectedStep is not { } step) return;   // no-op with nothing selected.

        if (ActiveSteps.Contains(step))      // ENABLED → DISABLED.
        {
            step.RestoreOrder = step.Order;  // remember the slot before renumbering compacts it away.
            ActiveSteps.Remove(step); DisabledSteps.Add(step);
            step.Enabled = false;
        }
        else if (DisabledSteps.Contains(step))   // DISABLED → ENABLED — back into its remembered slot.
        {
            var targetIndex = step.RestoreOrder > 0 ? Math.Min(step.RestoreOrder - 1, ActiveSteps.Count) : ActiveSteps.Count;
            DisabledSteps.Remove(step); ActiveSteps.Insert(targetIndex, step);
            step.Enabled = true;
        }
        else return;    // can't happen: every loaded step is in exactly one list.

        RenumberOrders();                       // orders reflect the new split before persisting (was stale when done after save).
        await _promptService.SaveStepAsync(step, CancellationToken.None);   // SaveStep writes Step.Enabled → entity.
    }

    /// <summary>Order pass: active first (1..n), disabled continue — same shape as the pre-split renumber.</summary>
    private void RenumberOrders()
    {
        var k = 0;
        foreach (var s in ActiveSteps) { s.Order = ++k; }
        foreach (var s in DisabledSteps) { s.Order = ++k; }
    }

    public void Dispose()
    {
        _projectSessionService.CurrentProjectChanged -= OnCurrentProjectChanged;
    }
}
