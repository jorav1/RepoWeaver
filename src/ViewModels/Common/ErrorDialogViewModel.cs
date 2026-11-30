using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace RepoWeaver.ViewModels;

public partial class ErrorDialogViewModel : ObservableObject
{
    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private string _innerError =  string.Empty;

    [ObservableProperty]
    private string _errorType = "Error";

    public ErrorDialogViewModel(string message, string errorType = "Error", string? innerErrorMesssage = null)
    {
        ErrorMessage = message;
        ErrorType = errorType;
        _innerError = innerErrorMesssage ?? string.Empty;
    }

    [RelayCommand]
    private void Close()
    {
        // The view will handle the actual window closing.
    }
}