using System;
using System.ComponentModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace RepoWeaver.ViewModels;

/// <summary>
/// Enhancement dialog state. The two delegates keep the VM decoupled from the LLM endpoint and DB:
/// _enhanceAsync sends a description to the LLM endpoint, _onSave persists whichever text the user picked.
/// </summary>
public partial class IssueEnhancementDialogViewModel : ViewModelBase
{
    // Returns the enhanced text (Task<string>) so the await below yields a string.
    private readonly Func<string, Task<string>> _enhanceAsync;
    private readonly Func<string, Task> _onSave;

    [ObservableProperty]
    private string _originalText = "";

    // Both areas are editable — the model here is a plain POCO field on IssueModel.
    [ObservableProperty]
    private string _enhancedText = "";

    [ObservableProperty]
    private bool _isEnhancing;

    // Empty until first use: "Enhancing..." while in flight, error message after a failed call.
    [ObservableProperty]
    private string _statusText = "";

    /// <summary>Raised when the dialog must close (Cancel or successful save). The view wires it to Window.Close.</summary>
    public event Action? CloseRequested;

    public IssueEnhancementDialogViewModel(
        string originalText,
        Func<string, Task<string>> enhanceAsync,
        Func<string, Task> onSave)
    {
        OriginalText = originalText ?? throw new ArgumentNullException(nameof(originalText));
        _enhanceAsync = enhanceAsync ?? throw new ArgumentNullException(nameof(enhanceAsync));
        _onSave = onSave ?? throw new ArgumentNullException(nameof(onSave));
    }

    // CT.Mvvm 8.4.1 has no [NotifyPropertyChangedInvokes]; raise CanEnhance manually when IsEnhancing changes.
    partial void OnIsEnhancingChanged(bool value) => OnPropertyChanged(nameof(CanEnhance));

    public bool CanEnhance => !IsEnhancing;

    [RelayCommand]
    private async Task EnhanceAsync()
    {
        if (IsEnhancing) return;   // button is disabled via CanEnhance, but guard anyway

        IsEnhancing = true;
        StatusText = "Enhancing...";
        try
        {
            EnhancedText = await _enhanceAsync(OriginalText);
            StatusText = "";   // response arrived — don't leave a stale "Enhancing..." under the re-enabled button
        }
        catch (Exception ex)
        {
            // Surface LLM endpoint failures in the status line and keep the dialog open.
            StatusText = ex.Message;
        }
        finally
        {
            IsEnhancing = false;   // OnIsEnhancingChanged re-enables the button after the response arrives
        }
    }

    [RelayCommand]
    private async Task UseOriginalAsync() => await SaveAndCloseAsync(OriginalText);

    [RelayCommand]
    private async Task UseEnhancedAsync() => await SaveAndCloseAsync(EnhancedText);

    /// <summary>Cancel — close without saving.</summary>
    [RelayCommand]
    private void Cancel()
    {
        CloseRequested?.Invoke();
    }

    private async Task SaveAndCloseAsync(string text)
    {
        try
        {
            await _onSave(text);
        }
        catch (Exception ex)
        {
            // Stay open on save failure so the user can retry or cancel.
            StatusText = ex.Message;
            return;
        }

        CloseRequested?.Invoke();
    }
}
