using Avalonia.Controls;
using Avalonia.Interactivity;
using RepoWeaver.ViewModels;

namespace RepoWeaver.Views;

public partial class SecurityDialog : Window
{
    public SecurityDialog()
    {
        InitializeComponent();
    }

    private async void OnSubmitClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SecurityDialogViewModel vm) return;
        var ok = await vm.SubmitAsync(CurrentPasswordBox.Text ?? "", PasswordBox.Text ?? "", ConfirmPasswordBox.Text ?? "");
        if (ok) Close();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close();

    private void OnContinueLockedClick(object? sender, RoutedEventArgs e) => Close();
}
