using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.ViewModels;

/// <summary>Read-only browser for the app wiki bundled into the assembly. Mirrors
/// <see cref="KnowledgeBaseViewModel"/>'s tree/selection shape but with no project dependency, no
/// create/edit commands, and no variable highlighting.</summary>
public partial class DocumentationViewModel : ViewModelBase
{
    private readonly IAppWikiService _wiki;
    private readonly MarkdownEditorViewModel _editorViewModel;

    public MarkdownEditorViewModel EditorViewModel => _editorViewModel;

    [ObservableProperty]
    private WikiTreeModel _wikiTree = new();

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private ObservableCollection<WikiPageModel> _searchResults = new();

    [ObservableProperty]
    private WikiPageModel? _selectedSearchResult;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(IsSearching));
        ApplySearch();
    }

    partial void OnSelectedSearchResultChanged(WikiPageModel? value)
    {
        if (value is not null)
            _ = OpenPageAsync(value);
    }

    /// <summary>Header note so users know the docs are a snapshot bundled with this build, not live.</summary>
    public string VersionStamp { get; } = BuildVersionStamp();

    public DocumentationViewModel(IAppWikiService wiki, MarkdownEditorViewModel editorViewModel)
    {
        _wiki = wiki ?? throw new ArgumentNullException(nameof(wiki));
        _editorViewModel = editorViewModel ?? throw new ArgumentNullException(nameof(editorViewModel));

        // The wiki is read-only app documentation: no variable highlighting, no editing.
        _editorViewModel.EnableVariableHighlighting = false;
        _editorViewModel.IsReadOnlyMode = true;

        Title = "Wiki";
        _ = LoadAsync();
    }

    private static string BuildVersionStamp()
    {
        var version = typeof(DocumentationViewModel).Assembly.GetName().Version?.ToString();
        return string.IsNullOrEmpty(version)
            ? "RepoWeaver documentation — bundled with this build."
            : $"RepoWeaver documentation — bundled with build v{version}.";
    }

    private async Task LoadAsync()
    {
        try
        {
            var tree = await _wiki.GetTreeAsync();
            tree.PropertyChanged -= OnWikiTreeChanged;
            tree.PropertyChanged += OnWikiTreeChanged;
            WikiTree = tree;

            StatusMessage = $"Loaded {_wiki.PageCount} pages.";

            // Landing page: index.md, else the first root page, else the first page anywhere.
            var landing =
                tree.RootPages.FirstOrDefault(p => p.Path.Equals("index.md", StringComparison.OrdinalIgnoreCase))
                ?? tree.RootPages.FirstOrDefault()
                ?? tree.Folders.SelectMany(f => f.Pages).FirstOrDefault();

            if (landing is not null)
                tree.SelectedPage = landing;   // fires OnWikiTreeChanged → loads content
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to load wiki: {ex.Message}";
        }
    }

    private void OnWikiTreeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WikiTreeModel.SelectedPage) && WikiTree.SelectedPage is { } page)
            _ = OpenPageAsync(page);
    }

    private async Task OpenPageAsync(WikiPageModel page)
    {
        try
        {
            await _editorViewModel.LoadReadOnlyAsync(page.Path, page.Content);
            StatusMessage = page.Title;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to open page: {ex.Message}";
        }
    }

    private void ApplySearch()
    {
        SearchResults.Clear();
        if (string.IsNullOrWhiteSpace(SearchText))
            return;

        foreach (var page in _wiki.Search(SearchText))
            SearchResults.Add(page);
    }
}