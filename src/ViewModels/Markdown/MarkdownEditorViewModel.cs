using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AvaloniaEdit;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;

namespace RepoWeaver.ViewModels;

public partial class MarkdownEditorViewModel : ViewModelBase
{
    private readonly IPromptVariableService _variableService;
    private readonly IPromptService _promptService;
    private readonly IPromptParserService _parserService;
    private AvaloniaEdit.TextEditor? _editor;

    [ObservableProperty]
    private string _text = "NO FILE CONTENT AVAILABLE";

    [ObservableProperty]
    private Guid? _templateId;

    [ObservableProperty]
    private string _filePath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSaved))]
    private bool _isDirty;

    [ObservableProperty]
    private string _fileName = string.Empty;

    public bool IsSaved => !IsDirty;

    /// <summary>When true the editor is a read-only document viewer: no dirty tracking, no save, no variable refresh.</summary>
    [ObservableProperty]
    private bool _isReadOnlyMode;

    [ObservableProperty]
    private bool _isTemplateMode;

    private List<PromptVariableDefinitionModel> _allVariables = new();
    private readonly List<PromptVariableDefinitionModel> _discoveredVariables = new();

    [ObservableProperty]
    private ObservableCollection<PromptVariableDefinitionModel> _variables = new();

    [ObservableProperty]
    private string _searchText = string.Empty;

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    // For the Add/Edit popup
    [ObservableProperty]
    private PromptVariableDefinitionModel? _editingVariable;

    [ObservableProperty]
    private bool _isVariablePopupOpen;

    [ObservableProperty]
    private bool _enableVariableHighlighting = true;

    [ObservableProperty]
    private bool _isVariablesPaneExpanded = true;

    partial void OnIsVariablesPaneExpandedChanged(bool value)
    {
        VariablesPaneWidth = value ? 280 : 120;
    }

    [ObservableProperty]
    private double _variablesPaneWidth = 280;

    [ObservableProperty]
    private string _variableDialogTitle = "";

    public MarkdownEditorViewModel(
        IPromptVariableService variableService,
        IPromptService promptService,
        IPromptParserService parserService
    )
    {
        _variableService =
            variableService ?? throw new ArgumentNullException(nameof(variableService));
        _promptService = promptService ?? throw new ArgumentNullException(nameof(promptService));
        _parserService = parserService ?? throw new ArgumentNullException(nameof(parserService));
        _ = RefreshVariablesAsync();
    }

    public void SetEditor(AvaloniaEdit.TextEditor editor)
    {
        _editor = editor;
    }

    private async Task UpdateDiscoveredVariablesAsync()
    {
        try 
        {
            var names = _parserService.DiscoverVariables(Text);
            _discoveredVariables.Clear();

            foreach (var name in names)
            {
                if (!_allVariables.Any(v => string.Equals(name, v.Name, System.StringComparison.OrdinalIgnoreCase)))
                {
                    _discoveredVariables.Add(new PromptVariableDefinitionModel 
                    { 
                        Name = name, 
                        Description = $"Discovered: {name}" 
                    });
                }
            }

            ApplyFilter();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error discovering variables: {ex.Message}");
        }
    }

    public async Task RefreshVariablesAsync()
    {
        try
        {
            var vars = await _variableService.GetVariablesAsync();
            _allVariables = vars.ToList();
            await UpdateDiscoveredVariablesAsync();
        }
        catch (Exception ex)
        {
            // A failed refresh must not kill the ctor's fire-and-forget call — keep last-known state.
            System.Diagnostics.Debug.WriteLine($"Error refreshing variables: {ex.Message}");
        }
    }

    public async Task LoadFileAsync(string filePath, string content)
    {
        IsTemplateMode = false;
        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
        Text = content ?? "NO FILE CONTENT AVAILABLE";
        IsDirty = false;
        await RefreshVariablesAsync();
    }

    /// <summary>Loads content for read-only display: no variable refresh, no dirty tracking.</summary>
    public Task LoadReadOnlyAsync(string filePath, string content)
    {
        IsTemplateMode = false;
        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
        Text = content ?? string.Empty;
        IsDirty = false;
        return Task.CompletedTask;
    }

    public async Task LoadTemplateAsync(Guid templateId, string content)
    {
        IsTemplateMode = true;
        TemplateId = templateId;
        FileName = "Template";
        Text = content ?? "NO FILE CONTENT AVAILABLE";
        IsDirty = false;
        await RefreshVariablesAsync();
    }

    [RelayCommand]
    public async Task Save()
    {
        if (IsReadOnlyMode) return;
        try 
        {
            if (IsTemplateMode && TemplateId.HasValue)
            {
                await _promptService.UpdateTemplateAsync(TemplateId.Value, Text);
                IsDirty = false;
            }
            else if (!string.IsNullOrEmpty(FilePath) && !string.IsNullOrEmpty(Text))
            {
                await File.WriteAllTextAsync(FilePath, Text);
                IsDirty = false;
            }
        }
        catch (Exception ex)
        {
            ErrorService.Instance.ReportError("Failed to save content.", ex);
        }
    }

    [RelayCommand]
    private void InsertVariable(PromptVariableDefinitionModel variable)
    {
        if (_editor == null || variable == null)
            return;

        var caret = _editor.TextArea.Caret;
        if (caret == null)
            return;

        string textToInsert = "{" + $"{{{variable.Name}}}" + "}";
        _editor.Document.Insert(caret.Offset, textToInsert);

        // Document.Insert doesn't move the caret — park it after what we inserted.
        caret.Offset += textToInsert.Length;

        _editor.Focus();
    }

    [RelayCommand]
    private async Task AddVariable()
    {
        VariableDialogTitle = "Add Variable";
        EditingVariable = new PromptVariableDefinitionModel { Name = "", Description = "" };
        IsVariablePopupOpen = true;
    }

    [RelayCommand]
    private async Task SaveVariable()
    {
        if (EditingVariable == null)
            return;

        if (string.IsNullOrWhiteSpace(EditingVariable.Name))
            return;

        if (EditingVariable.Type == PromptVariableType.UserEditable)
        {
            if (EditingVariable.Id != Guid.Empty)
            {
                await _variableService.UpdateVariableAsync(EditingVariable);
            }
            else
            {
                await _variableService.AddVariableAsync(EditingVariable);
            }
        }

        await RefreshVariablesAsync();
        IsVariablePopupOpen = false;
    }

    [RelayCommand]
    private async Task EditVariable(PromptVariableDefinitionModel variable)
    {
        if (variable.Type == PromptVariableType.SystemGenerated)
            return;
        VariableDialogTitle = "Edit Variable";
        EditingVariable = variable;
        IsVariablePopupOpen = true;
    }

    [RelayCommand]
    private async Task DeleteVariable(PromptVariableDefinitionModel variable)
    {
        if (variable.Type == PromptVariableType.SystemGenerated)
            return;

        await _variableService.DeleteVariableAsync(variable.Id);
        await RefreshVariablesAsync();
    }

    [RelayCommand]
    private void ToggleVariables()
    {
        IsVariablesPaneExpanded = !IsVariablesPaneExpanded;
        VariablesPaneWidth = IsVariablesPaneExpanded ? 280 : 120;
    }

    [RelayCommand]
    private void CloseVariablePopup()
    {
        IsVariablePopupOpen = false;
    }

    public void MarkAsDirty()
    {
        if (IsReadOnlyMode) return;
        IsDirty = true;
        _ = UpdateDiscoveredVariablesAsync(); // Re-scan variables when content changes
    }

    private void ApplyFilter()
    {
        var combinedItems = _allVariables.Concat(_discoveredVariables)
            .OrderBy(v => v.Name);

        var filteredList = new List<PromptVariableDefinitionModel>();

        foreach (var v in combinedItems)
        {
            if (string.IsNullOrWhiteSpace(SearchText))
            {
                filteredList.Add(v);
            }
            else
            {
                bool matchesName = v.Name?.Contains(SearchText, System.StringComparison.OrdinalIgnoreCase) ?? false;
                bool matchesDesc = v.Description?.Contains(SearchText, System.StringComparison.OrdinalIgnoreCase) ?? false;

                if (matchesName || matchesDesc)
                {
                    filteredList.Add(v);
                }
            }
        }

        // Called on every keystroke/search change — only refire CollectionChanged when the
        // set actually changed, else a no-op rebuild fires N+1 events per character typed.
        if (Variables.Count == filteredList.Count && Variables.SequenceEqual(filteredList))
            return;

        Variables.Clear();
        foreach (var item in filteredList)
        {
            Variables.Add(item);
        }
    }
}