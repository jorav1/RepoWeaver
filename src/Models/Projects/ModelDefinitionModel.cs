using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;

namespace RepoWeaver.Models;

public partial class ModelDefinitionModel : ObservableObject
{
    [ObservableProperty]
    private string id = "";

    [ObservableProperty]
    private string name = "";

    [ObservableProperty]
    private int contextLength = 32768;

    public ObservableCollection<string> Inputs { get; set; }
        = new();
}