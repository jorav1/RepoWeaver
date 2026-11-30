using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using System;
using System.Linq;
using Avalonia.Markup.Xaml;
using RepoWeaver.ViewModels;
using RepoWeaver.Views;
using RepoWeaver.Services;
using Avalonia.Threading;

namespace RepoWeaver;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Subscribe to global error events
        ErrorService.Instance.ErrorOccurred += (message, ex) =>
        {
            Dispatcher.UIThread.Post(() => ShowErrorDialog(message, ex));
        };

        Dispatcher.UIThread.UnhandledException += (s, e) =>
        {
            e.Handled = true;
            ShowErrorDialog("An unexpected UI error occurred.", e.Exception);
        };

        base.OnFrameworkInitializationCompleted();
    }

    private void ShowErrorDialog(string message, Exception? ex)
    {
        var dialog = new ErrorDialog
        {
            DataContext = new ErrorDialogViewModel(message, ex != null ? ex.Message : "Unknown Error", ex?.InnerException?.Message)
        };
        
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (desktop.MainWindow is { } owner) dialog.Show(owner);
        }
    }
}