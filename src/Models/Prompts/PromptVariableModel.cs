using System.Collections.Generic;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.Models;

public enum VariableType
{
    System = 1,
    User = 2,
}

public partial class PromptVariableModel : ObservableObject
{
    [ObservableProperty]
    private string _name  = "";

    [ObservableProperty]
    private string _description  = "";

    [ObservableProperty]
    private VariableType _type = VariableType.User;

    [ObservableProperty]
    private string _value = "";

    [ObservableProperty]
    private bool _allowDelete  = true;

    [ObservableProperty]
    private bool _allowEdit = true;
}

public partial class PromptVariablesFile : ObservableObject
{
    [ObservableProperty]
      private ObservableCollection<PromptVariableModel> _variables  = new();
}
