using System;
using Avalonia;
using Avalonia.Controls;
using RepoWeaver.ViewModels;

namespace RepoWeaver.Views;

public partial class CreateNewProjectFormWindow : Window
{
    public CreateNewProjectFormWindow()
    {
        InitializeComponent();
    }

    public void SetViewModel(CreateNewProjectViewModel viewModel)
    {
        DataContext = viewModel;
        viewModel.RequestClose += CloseWindow;
    }

    private void CloseWindow(object? sender, EventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() => this.Close());
    }
}
