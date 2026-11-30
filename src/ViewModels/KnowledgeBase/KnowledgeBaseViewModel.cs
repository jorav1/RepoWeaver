using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Views.Controls;

namespace RepoWeaver.ViewModels;

public partial class KnowledgeBaseViewModel : ViewModelBase
{
    private readonly IKnowledgeBaseService _knowledgeBaseService;
    private readonly IProjectSessionService _projectSessionService;
    private readonly IProjectService _projectService;
    private readonly MarkdownEditorViewModel _editorViewModel;

    public MarkdownEditorViewModel EditorViewModel => _editorViewModel;

    [ObservableProperty]
    private KnowledgeBaseModel knowledgeBase = new();

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusMessage = "";

    // The project's documentation folder name — editable in the view, persisted on focus loss.
    [ObservableProperty]
    private string documentationFolder = "";

    public bool HasProject => _projectSessionService.HasProject;

    public bool HasDocumentationFolder => !string.IsNullOrWhiteSpace(DocumentationFolder);

    // No folder name → no vault to create: the explorer below stays hidden.
    public bool CanCreateVault => HasProject && HasDocumentationFolder && !KnowledgeBase.IsInitialized;

    public bool CanManageVault => HasProject && KnowledgeBase.IsInitialized;

    public KnowledgeBaseViewModel(
        IKnowledgeBaseService knowledgeBaseService,
        IProjectSessionService projectSessionService,
        IProjectService projectService,
        MarkdownEditorViewModel editorViewModel
    )
    {
        _knowledgeBaseService = knowledgeBaseService;
        _projectSessionService = projectSessionService;
        _projectService = projectService ?? throw new ArgumentNullException(nameof(projectService));
        _editorViewModel = editorViewModel;

        // Disable variable highlighting for the Knowledge Base editor
        _editorViewModel.EnableVariableHighlighting = false;

        _projectSessionService.CurrentProjectChanged += OnCurrentProjectChanged;

        SyncDocumentationFolder();

        if (_projectSessionService.CurrentProject is not null)
            _ = LoadAsync();
    }

    private void SetupKnowledgeBaseObservers()
    {
        // Ensure we don't attach multiple times if LoadAsync is called repeatedly
        KnowledgeBase.PropertyChanged -= OnKnowledgeBasePropertyChanged;
        KnowledgeBase.PropertyChanged += OnKnowledgeBasePropertyChanged;
    }

    private async void OnKnowledgeBasePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(KnowledgeBase.SelectedFile))
        {
            await LoadSelectedFileAsync();
        }
    }

    private async Task LoadSelectedFileAsync()
    {
        var file = KnowledgeBase.SelectedFile;
        if (file is null) return;

        try
        {
            // Reconstruct full path: VaultPath + RelativePath (relative to vault)
            string fullPath = Path.Combine(KnowledgeBase.VaultPath, file.RelativePath);
            
            if (File.Exists(fullPath))
            {
                string content = await File.ReadAllTextAsync(fullPath);
                await _editorViewModel.LoadFileAsync(fullPath, content);
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading file: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"Failed to load knowledge base file: {ex}");
        }
    }

    private async void OnCurrentProjectChanged(object? sender, ProjectModel? e)
    {
        SyncDocumentationFolder();
        await LoadAsync();
    }

    // The TextBox edits the project's documentation folder name; the Reload button persists it.
    partial void OnDocumentationFolderChanged(string value)
    {
        OnPropertyChanged(nameof(HasDocumentationFolder));
        OnPropertyChanged(nameof(CanCreateVault));
    }

    private void SyncDocumentationFolder()
    {
        DocumentationFolder = _projectSessionService.CurrentProject?.DocumentationFolder ?? "";
    }

    [RelayCommand]
    private async Task ReloadDocumentationFolder()
    {
        var project = _projectSessionService.CurrentProject;
        if (project is null) return;

        try
        {
            IsBusy = true;
            project.DocumentationFolder = DocumentationFolder.Trim();
            await _projectService.UpdateProjectAsync(project);
            StatusMessage = string.IsNullOrWhiteSpace(DocumentationFolder)
                ? "Documentation folder cleared."
                : $"Documentation folder set to '{DocumentationFolder}'.";
            // SetCurrentProjectAsync does not fire for the same project Id — reload directly.
            await LoadAsync();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to save documentation folder: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (_projectSessionService.CurrentProject is null)
            return;

        IsBusy = true;

        try
        {
            KnowledgeBase = await _knowledgeBaseService.GetAsync(
                _projectSessionService.CurrentProject
            );
            SetupKnowledgeBaseObservers(); // Attach to the new instance!

            StatusMessage = KnowledgeBase.IsInitialized
                ? "Knowledge Base loaded."
                : "Knowledge Base not initialized.";
        }
        finally
        {
            IsBusy = false;

            OnPropertyChanged(nameof(CanCreateVault));
            OnPropertyChanged(nameof(CanManageVault));
        }
    }

    [RelayCommand]
    public async Task CreateVaultAsync()
    {
        if (_projectSessionService.CurrentProject is null)
            return;

        IsBusy = true;

        try
        {
            KnowledgeBase = await _knowledgeBaseService.CreateAsync(
                _projectSessionService.CurrentProject
            );
            SetupKnowledgeBaseObservers(); // Attach to the new instance!

            StatusMessage = "Knowledge Base created.";
        }
        finally
        {
            IsBusy = false;

            OnPropertyChanged(nameof(CanCreateVault));
            OnPropertyChanged(nameof(CanManageVault));
        }
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        await _knowledgeBaseService.RefreshAsync(KnowledgeBase);
        StatusMessage = "Knowledge Base refreshed.";
    }

    [RelayCommand]
    public async Task AddFolderAsync()
    {
        const string folderName = "New Folder";
        await _knowledgeBaseService.CreateFolderAsync(KnowledgeBase, folderName);
        StatusMessage = "Folder created.";
    }

    [RelayCommand]
    public async Task RemoveFolderAsync()
    {
        if (KnowledgeBase.SelectedFolder is null) return;
        await _knowledgeBaseService.DeleteFolderAsync(KnowledgeBase, KnowledgeBase.SelectedFolder);
        StatusMessage = "Folder deleted.";
    }

    [RelayCommand]
    public async Task AddMarkdownAsync()
    {
        if (KnowledgeBase.SelectedFolder is null) return;
        const string fileName = "New Document";
        await _knowledgeBaseService.CreateMarkdownAsync(KnowledgeBase.VaultPath, KnowledgeBase.SelectedFolder, fileName);
        await RefreshAsync();
        StatusMessage = "Document created.";
    }

    [RelayCommand]
    public async Task DeleteMarkdownAsync()
    {
        if (KnowledgeBase.SelectedFolder is null || KnowledgeBase.SelectedFile is null) return;
        await _knowledgeBaseService.DeleteMarkdownAsync(KnowledgeBase.VaultPath, KnowledgeBase.SelectedFolder, KnowledgeBase.SelectedFile);
        await RefreshAsync();
        StatusMessage = "Document deleted.";
    }

    [RelayCommand]
    public async Task RegenerateTemplatesAsync()
    {
        await _knowledgeBaseService.RegenerateTemplatesAsync(KnowledgeBase, _projectSessionService.CurrentProject!);
        await RefreshAsync();
        StatusMessage = "Templates regenerated.";
    }
}