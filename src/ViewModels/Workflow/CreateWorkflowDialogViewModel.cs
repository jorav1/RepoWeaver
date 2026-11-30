using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace RepoWeaver.ViewModels;

public partial class CreateWorkflowDialogViewModel : ViewModelBase
{
    private readonly Func<string, string, Task> _onSave;

    public event Action? CloseRequested;   // Cancel or successful save both close w/o further state.

    [ObservableProperty]
    private string _name = "";

    [ObservableProperty]
    private string _description = "";

    [ObservableProperty]
    private bool _isBusy;

    public CreateWorkflowDialogViewModel(Func<string, string, Task> onSave)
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
