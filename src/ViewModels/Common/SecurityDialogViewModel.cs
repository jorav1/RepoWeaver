using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using RepoWeaver.Interfaces;
using RepoWeaver.Services;

namespace RepoWeaver.ViewModels;

public enum SecurityDialogMode
{
    Enroll,
    Unlock,
    Change,
    Reset
}

/// <summary>
/// Backs the single SecurityDialog window in one of four modes. Passwords are read from the
/// named TextBoxes by the code-behind and passed to SubmitAsync — they never sit in bound properties.
/// </summary>
public partial class SecurityDialogViewModel : ObservableObject
{
    private readonly ILockableSecretProtector _protector;

    [ObservableProperty]
    private string _errorMessage = "";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _canSubmit = true;

    partial void OnIsBusyChanged(bool value) => CanSubmit = !value;

    public SecurityDialogMode Mode { get; }
    public string Title { get; }
    public string SubmitLabel { get; }
    public string InfoText { get; }
    public bool ShowCurrentPassword => Mode == SecurityDialogMode.Change;
    public bool ShowPassword => Mode != SecurityDialogMode.Reset;
    public bool ShowConfirm => Mode is SecurityDialogMode.Enroll or SecurityDialogMode.Change;
    public bool ShowContinueLocked => Mode == SecurityDialogMode.Unlock;
    public bool ShowDeleteConfirmation => Mode == SecurityDialogMode.Reset;

    public SecurityDialogViewModel(ILockableSecretProtector protector, SecurityDialogMode mode)
    {
        _protector = protector;
        Mode = mode;

        (Title, SubmitLabel, InfoText) = mode switch
        {
            SecurityDialogMode.Enroll => ("Set Master Password", "Set Password",
                "Stored secrets (LLM tokens, repository credentials) are encrypted with a key derived from this password. If you forget it, the stored secrets are unrecoverable — reset protection wipes them."),
            SecurityDialogMode.Unlock => ("Unlock Secrets", "Unlock",
                "Enter the master password to decrypt stored secrets in this session."),
            SecurityDialogMode.Change => ("Change Master Password", "Change Password",
                "Every stored secret is re-encrypted under the new password. The old password stops working immediately."),
            SecurityDialogMode.Reset => ("Reset Protection", "Reset",
                "Destructive: every stored secret is wiped and the master password is removed. Type DELETE below to confirm."),
            _ => throw new System.ArgumentOutOfRangeException(nameof(mode))
        };
    }

    /// <summary>Runs the mode's operation. Returns true when the dialog should close as a success.</summary>
    public async Task<bool> SubmitAsync(string currentPassword, string password, string confirmation)
    {
        ErrorMessage = "";
        IsBusy = true;
        try
        {
            return Mode switch
            {
                SecurityDialogMode.Enroll => await Enroll(password, confirmation),
                SecurityDialogMode.Unlock => await Unlock(password),
                SecurityDialogMode.Change => await Change(currentPassword, password, confirmation),
                SecurityDialogMode.Reset => await Reset(confirmation),
                _ => false
            };
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<bool> Enroll(string password, string confirmation)
    {
        if (string.IsNullOrEmpty(password)) { ErrorMessage = "Enter a master password."; return false; }
        if (password != confirmation) { ErrorMessage = "Passwords do not match."; return false; }
        await _protector.EnrollAsync(password);
        return true;
    }

    private async Task<bool> Unlock(string password)
    {
        if (string.IsNullOrEmpty(password)) { ErrorMessage = "Enter the master password."; return false; }
        if (await _protector.UnlockAsync(password)) return true;
        ErrorMessage = "Wrong master password.";
        return false;
    }

    private async Task<bool> Change(string currentPassword, string password, string confirmation)
    {
        if (string.IsNullOrEmpty(currentPassword)) { ErrorMessage = "Enter the current master password."; return false; }
        if (string.IsNullOrEmpty(password)) { ErrorMessage = "Enter a new master password."; return false; }
        if (password != confirmation) { ErrorMessage = "New passwords do not match."; return false; }
        try
        {
            await _protector.ChangePasswordAsync(currentPassword, password);
            return true;
        }
        catch (InvalidMasterPasswordException)
        {
            ErrorMessage = "Current master password is wrong.";
            return false;
        }
    }

    private async Task<bool> Reset(string confirmation)
    {
        if (confirmation != "DELETE") { ErrorMessage = "Type DELETE to confirm."; return false; }
        await _protector.ResetProtectionAsync();
        return true;
    }
}
