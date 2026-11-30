using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using RepoWeaver.Data;

namespace RepoWeaver.Models;

public enum WorkflowStepType
{
    BuiltIn,
    Agent,
}

public partial class WorkflowStepDefinitionModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id = Guid.NewGuid();

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private WorkflowStepType _type;

    [ObservableProperty]
    private PromptRole? _role;

    [ObservableProperty]
    private string _promptContent = "";

    [ObservableProperty]
    private string _outputVariable = "";

    [ObservableProperty]
    private string _modelName = "";

    [ObservableProperty]
    private bool _enabled = true;

    [ObservableProperty]
    private int _order;

    [ObservableProperty]
    private bool _continueOnFailure;

    [ObservableProperty]
    private string? _builtInStepName;

    [ObservableProperty]
    private Guid? _promptTemplateId;

    [ObservableProperty]
    private int _retryCount;

    [ObservableProperty]
    private string? _condition;

    // Case-sensitive substring required inside that step's raw output for the gate to pass (forks); empty = off.
    [ObservableProperty]
    private string? _requiredString;

    /// <summary>Transient: the 1-based slot the step returns to when re-enabled. Not persisted — after a reload it is 0 and re-enable appends at the end.</summary>
    public int RestoreOrder { get; set; }
}

