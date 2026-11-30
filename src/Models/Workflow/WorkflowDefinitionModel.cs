using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.Models;

public partial class WorkflowDefinitionModel : ObservableObject
{
    [ObservableProperty]
    private Guid _id = Guid.NewGuid();

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private DateTime _created;

    [ObservableProperty]
    private DateTime _updated;

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private string _outputVariable = "";

    public List<WorkflowStepDefinitionModel> Steps { get; set; } = new();
}
