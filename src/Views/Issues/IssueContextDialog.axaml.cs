using Avalonia.Controls;
using RepoWeaver.ViewModels;

namespace RepoWeaver.Views;

public partial class IssueContextDialog : Window
{
    public IssueContextDialog()
    {
        InitializeComponent();
    }

    public void CloseWithResult()
    {
        Close();
    }
}
