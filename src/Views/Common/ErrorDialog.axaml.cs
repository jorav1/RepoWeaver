using Avalonia.Controls;
using Avalonia.Interactivity;

namespace RepoWeaver.Views;

public partial class ErrorDialog : Window
{
    public ErrorDialog()
    {
        InitializeComponent();
    }

    private void OnOkClick(object? sender, RoutedEventArgs e)
    {
        this.Close();
    }
}