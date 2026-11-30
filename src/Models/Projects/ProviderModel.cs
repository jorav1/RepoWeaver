using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace RepoWeaver.Models;

public partial class ProviderModel : ObservableObject
{
    [ObservableProperty]
    private string id = "";

    [ObservableProperty]
    private string baseUrl = "";

    [ObservableProperty]
    private string name = "";

    [ObservableProperty]
    private string api = "openai-completions";

    [ObservableProperty]
    private string apiKey = "";

    public ObservableCollection<ModelDefinitionModel> Models {get; set;}= [];
    public IReadOnlyList<string> AvailableApis { get; } =
    [
        "openai-completions",
        "openai-responses",
        "anthropic-messages"
    ];
}