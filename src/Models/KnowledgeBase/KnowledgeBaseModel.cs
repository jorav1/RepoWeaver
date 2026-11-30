using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;

namespace RepoWeaver.Models;

public partial class KnowledgeBaseModel : ObservableObject
{
    /// <summary>
    /// Root path of the Git repository.
    /// </summary>
    [ObservableProperty]
    private string repositoryPath = "";

    /// <summary>
    /// Full path to the Project vault.
    /// </summary>
    [ObservableProperty]
    private string vaultPath = "";

    /// <summary>
    /// True if the knowledge base has already been initialized.
    /// </summary>
    [ObservableProperty]
    private bool isInitialized;

    /// <summary>
    /// Top-level folders in the vault.
    /// </summary>
    [ObservableProperty]
    private ObservableCollection<KnowledgeFolderModel> folders = [];

    /// <summary>
    /// Markdown files located at the root of the vault.
    /// </summary>
    [ObservableProperty]
    private ObservableCollection<KnowledgeFileModel> rootFiles = [];

    /// <summary>
    /// Currently selected folder.
    /// </summary>
    [ObservableProperty]
    private KnowledgeFolderModel? _selectedFolder;

    partial void OnSelectedFolderChanged(KnowledgeFolderModel? value) => SelectedFile = null;

    /// <summary>
    /// Currently selected markdown file.
    /// </summary>
    [ObservableProperty]
    private KnowledgeFileModel? _selectedFile;


    [ObservableProperty]
    private DateTime? lastIndexedAt;

    [ObservableProperty]
    private int documentCount;

    [ObservableProperty]
    private int linkCount;

    [ObservableProperty]
    private int unresolvedLinkCount;

    /// <summary>
    /// Number of folders.
    /// </summary>
    public int FolderCount => Folders.Count;

    /// <summary>
    /// Total number of markdown files (root + all subfolders).
    /// </summary>
    public int FileCount => RootFiles.Count + Folders.Sum(f => f.Files.Count);

    /// <summary>
    /// Returns true when a vault exists and contains folders or root files.
    /// </summary>
    public bool HasContent => IsInitialized && (Folders.Count > 0 || RootFiles.Count > 0);

    public KnowledgeBaseModel(ProjectModel project)
    {
        repositoryPath = project.ProjectFolder;
        vaultPath = project.DocumentationFolder;
    }

    public KnowledgeBaseModel(){}
}