using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.Views;

/// <summary>Yes/No confirmation dialog — Result is null when dismissed without a choice (Esc / window close).</summary>
public partial class ConfirmDialog : Window
{
    public ConfirmDialog()
    {
        InitializeComponent();
        DataContext = this;   // Message lives on the window itself — no separate view model for a two-button dialog
    }

    // Plain property: Message is set once via object initializer before ShowDialog, so no change notification is needed.
    public string Message { get; set; } = "";

    public bool? Result { get; private set; }

    private void OnYesClick(object? sender, RoutedEventArgs e)
    {
        Result = true;
        Close();
    }

    private void OnNoClick(object? sender, RoutedEventArgs e)
    {
        Result = false;
        Close();
    }
}
