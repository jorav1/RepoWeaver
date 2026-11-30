using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace RepoWeaver.ViewModels;

public partial class CreateStepDialogViewModel : ViewModelBase
{
    private readonly Func<string, string, Task> _onSave;

    public event Action? CloseRequested;   // Cancel or successful save both close w/o further state.

    // Explicit (no source-gen hook): the preview label below must refresh when Name changes.
    private string _name = "";

    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); OnPropertyChanged(nameof(OutputVariableLabel)); }
    }

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private bool _isBusy;

    /// <summary>Preview of the output variable PromptService.CreateStepAsync registers — mirrors its "<Name>Output" rule.</summary>
    public string OutputVariableLabel =>
        string.IsNullOrWhiteSpace(Name)
            ? "A prompt template and matching '<Name>Output' project variable are created automatically."
            : $"'{Name.Trim()}Output' will be available to later steps as {{ {Name.Trim().Replace(" ", "")}Output }}.";

    public CreateStepDialogViewModel(Func<string, string, Task> onSave)
    {
        _onSave = onSave;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Name)) return;

        IsBusy = true;
        try
        {
            await _onSave(Name.Trim(), Description);
        }
        finally
        {
            IsBusy = false;
        }

        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void Cancel()
    {
        // Usually handled by closing the window from the view.
    }
}
