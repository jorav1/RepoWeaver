using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Interfaces;
using RepoWeaver.Views;

namespace RepoWeaver.ViewModels;

/// <summary>App-level master-password status and actions. Lives in Settings, not Project Settings — the password is per installation.</summary>
public partial class SecuritySettingsViewModel : ObservableObject
{
    private readonly ILockableSecretProtector _protector;

    [ObservableProperty]
    private string _statusText = "";

    [ObservableProperty]
    private bool _showEnroll;

    [ObservableProperty]
    private bool _showUnlock;

    [ObservableProperty]
    private bool _showChange;

    [ObservableProperty]
    private bool _showReset;

    public SecuritySettingsViewModel(ILockableSecretProtector protector)
    {
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        var enrolled = _protector.IsEnrolled;
        var locked = _protector.IsLocked;
        StatusText = enrolled
            ? (locked
                ? "Master password set — secrets are locked and hidden until unlocked."
                : "Master password set — secrets are unlocked for this session.")
            : "No master password set. Stored secrets use machine-bound encryption only.";
        ShowEnroll = !enrolled;
        ShowUnlock = locked;
        ShowChange = enrolled && !locked;
        ShowReset = enrolled;
    }

    [RelayCommand]
    private async Task EnrollAsync()
    {
        if (_protector.IsEnrolled) return;
        await ShowDialogAsync(SecurityDialogMode.Enroll);
    }

    [RelayCommand]
    private async Task UnlockAsync()
    {
        if (!_protector.IsLocked) return;
        await ShowDialogAsync(SecurityDialogMode.Unlock);
    }

    [RelayCommand]
    private async Task ChangePasswordAsync()
    {
        if (!_protector.IsEnrolled) return;
        await ShowDialogAsync(SecurityDialogMode.Change);
    }

    [RelayCommand]
    private async Task ResetProtectionAsync()
    {
        if (!_protector.IsEnrolled) return;
        await ShowDialogAsync(SecurityDialogMode.Reset);
    }

    private async Task ShowDialogAsync(SecurityDialogMode mode)
    {
        var dialog = new SecurityDialog { DataContext = new SecurityDialogViewModel(_protector, mode) };
        var lifetime = (IClassicDesktopStyleApplicationLifetime?)Avalonia.Application.Current?.ApplicationLifetime;
        if (lifetime?.MainWindow is { } owner)
            await dialog.ShowDialog(owner);
        RefreshStatus();
    }
}
