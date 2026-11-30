using Avalonia.Controls;
using RepoWeaver.ViewModels;

namespace RepoWeaver.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();

        // Handle SelectionChanged to update SelectedProjectId
        var comboBox = this.FindControl<ComboBox>("ProjectComboBox");
        if (comboBox != null)
        {
            comboBox.SelectionChanged += OnSelectionChanged;
        }
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is SettingsViewModel viewModel && viewModel.SelectedProject != null)
        {
            viewModel.UpdateSelectedProjectId();
        }
    }
}
