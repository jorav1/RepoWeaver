using CommunityToolkit.Mvvm.ComponentModel;

namespace RepoWeaver.ViewModels;

public abstract class ViewModelBase : ObservableObject
{
    
    public string Title { get; set; } ="";

}
