using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

public sealed class KnowledgeBaseService : IKnowledgeBaseService
{
    private static readonly string[] DefaultFolders =
    {
        "Architecture",
        "Features",
        "Components",
        "Workflows",
        "Decisions",
        "Memory",
        "UI",
        "Assets",
        "Archive",
    };

    public string GetVaultPath(ProjectModel project)
    {
        return Path.Combine(project.ProjectFolder, project.DocumentationFolder);
    }

    public Task<bool> ExistsAsync(ProjectModel project)
    {
        return Task.FromResult(Directory.Exists(GetVaultPath(project)));
    }

    public async Task<KnowledgeBaseModel> CreateAsync(ProjectModel project)
    {
        // An empty folder name would resolve the vault to the repository root and pollute it with .obsidian + default folders.
        if (string.IsNullOrWhiteSpace(project.DocumentationFolder))
            throw new System.InvalidOperationException("Documentation folder must be set before creating a knowledge base.");

        var model = new KnowledgeBaseModel
        {
            RepositoryPath = project.ProjectFolder,
            VaultPath = GetVaultPath(project),
            IsInitialized = true,
        };

        if(Directory.Exists(model.VaultPath))
        {
            await RefreshAsync(model);
            return model;
        }
        
        Directory.CreateDirectory(model.VaultPath);
        Directory.CreateDirectory(Path.Combine(model.VaultPath, ".obsidian"));

        foreach (var folder in DefaultFolders)
        {
            Directory.CreateDirectory(Path.Combine(model.VaultPath, folder));
        }

        await RegenerateTemplatesAsync(model, project);

        await RefreshAsync(model);

        return model;
    }

    public async Task<KnowledgeBaseModel> GetAsync(ProjectModel project)
    {
        var model = new KnowledgeBaseModel
        {
            RepositoryPath = project.ProjectFolder,
            VaultPath = GetVaultPath(project),
            // An empty folder name resolves to the repository root — never treat that as an initialized vault.
            IsInitialized = !string.IsNullOrWhiteSpace(project.DocumentationFolder) && Directory.Exists(GetVaultPath(project)),
        };

        if (model.IsInitialized)
            await RefreshAsync(model);

        return model;
    }

    public Task RefreshAsync(KnowledgeBaseModel model)
    {
        model.Folders.Clear();
        model.RootFiles.Clear();

        if (!Directory.Exists(model.VaultPath))
            return Task.CompletedTask;

        // 1. Add "Root" folder as a special entry to allow selecting the vault root itself in the list
        var rootFolder = new KnowledgeFolderModel
        {
            Name = "📁 Root",
            RelativePath = "" // Represents the base directory
        };
        model.Folders.Add(rootFolder);

        // 2. Collect all markdown files at the vault's top level (and add them to root folder)
        foreach (var file in Directory.GetFiles(model.VaultPath, "*.md"))
        {
            var mdFile = new KnowledgeFileModel
            {
                Name = Path.GetFileName(file),
                RelativePath = Path.GetRelativePath(model.VaultPath, file)
            };
            model.RootFiles.Add(mdFile);
            rootFolder.Files.Add(mdFile); // Allow selecting root folder and seeing its files
        }

        // 3. Collect subdirectories and their files
        foreach (var dir in Directory.GetDirectories(model.VaultPath))
        {
            var folderName = Path.GetFileName(dir);
            if (string.IsNullOrWhiteSpace(folderName)) continue;

            var folder = new KnowledgeFolderModel
            {
                Name = folderName,
                RelativePath = Path.GetRelativePath(model.VaultPath, dir),
            };

            foreach (var file in Directory.GetFiles(dir, "*.md"))
            {
                folder.Files.Add(
                    new KnowledgeFileModel
                    {
                        Name = Path.GetFileName(file),
                        RelativePath = Path.GetRelativePath(model.VaultPath, file),
                    }
                );
            }

            model.Folders.Add(folder);
        }

        return Task.CompletedTask;
    }

    public Task CreateFolderAsync(KnowledgeBaseModel model, string folderName)
    {
        Directory.CreateDirectory(Path.Combine(model.VaultPath, folderName));

        return RefreshAsync(model);
    }

    public Task DeleteFolderAsync(KnowledgeBaseModel model, KnowledgeFolderModel folder)
    {
        // Prevent deleting the "Root" entry itself if it's special (empty relative path or name prefix)
        if (string.IsNullOrEmpty(folder.RelativePath))
            return Task.CompletedTask;

        var path = Path.Combine(model.VaultPath, folder.RelativePath);

        if (Directory.Exists(path))
            Directory.Delete(path, true);

        return RefreshAsync(model);
    }

    public Task CreateMarkdownAsync(string vaultPath, KnowledgeFolderModel folder, string fileName)
    {
        // Folder paths are vault-relative — anchoring them at the process CWD (the old behavior) wrote notes outside the vault.
        var dir = Path.Combine(vaultPath, folder.RelativePath);
        var fullPath = Path.Combine(
            dir,
            fileName.EndsWith(".md") ? fileName : $"{fileName}.md"
        );

        Directory.CreateDirectory(dir);

        if (!File.Exists(fullPath))
            File.WriteAllText(fullPath, "");

        return Task.CompletedTask;
    }

    public Task DeleteMarkdownAsync(string vaultPath, KnowledgeFolderModel folder, KnowledgeFileModel file)
    {
        var path = Path.Combine(vaultPath, folder.RelativePath, file.Name);

        if (File.Exists(path))
            File.Delete(path);

        folder.Files.Remove(file);

        return Task.CompletedTask;
    }

    public Task RegenerateTemplatesAsync(KnowledgeBaseModel model, ProjectModel project)
    {
        CreateIfMissing(
            Path.Combine(model.VaultPath, "Index.md"),
            """
            # Knowledge Base

            ## Architecture

            ## Components

            ## Features

            ## Workflows

            ## Decisions

            ## Memory
            """
        );

        CreateIfMissing(
            Path.Combine(model.VaultPath, "Project.md"),
            """
            # Project
            """+  
            project.Description 
            + 
            """
            ## Overview

            ## Goals

            ## Architecture

            ## Technologies

            ## Current Status
            """
        );

        CreateIfMissing(
            Path.Combine(model.VaultPath, "Documentation Rules.md"),
            GetDocumentationRulesText()
        );

        return Task.CompletedTask;
    }

    private static void CreateIfMissing(string path, string content)
    {
        if (!File.Exists(path))
            File.WriteAllText(path, content);
    }

    public async Task OpenVaultAsync(KnowledgeBaseModel model)
    {
        if (!Directory.Exists(model.VaultPath))
            return;

        var psi = new System.Diagnostics.ProcessStartInfo
        {
            FileName = model.VaultPath,
            UseShellExecute = true,
        };

        System.Diagnostics.Process.Start(psi);
    }

    private static string GetDocumentationRulesText()
    {
        return """
# Documentation Rules

This vault is the project's long-term knowledge base.

Its purpose is to explain **why**, not only *what*.

---

# General Principles

Always:

* Explain *why*, not only *what*.
* Prefer updating existing notes over creating duplicates.
* Keep documents focused on a single topic.
* Link related concepts.
* Keep documentation synchronized with the codebase.

Avoid:

* Copying large code snippets.
* Duplicating information.
* Large "everything" documents.
* Describing implementation details obvious from the code.

---

# Folder Structure

Place notes only in existing folders.

Typical folders:


"Architecture",
"Features",
"Components",
"Workflows",
"Decisions",
"Memory",
"UI",
"Assets",
"Archive",

---# Naming

Use human-readable names.

Good:

* Workflow Service
* Project Loading
* Git Integration

Avoid using class names unless the document specifically describes that class.

---# Internal Links

Always use Obsidian wiki links. Always check that all .md files are listed in Index.md

Correct:

```text
[[Architecture/Workflow Service]]
[[Components/Git Service]]
[[Patterns/MVVM]]
```

Never use Markdown links or filesystem paths.

Every page should contain several meaningful links to related pages.

---# Frontmatter

Every page begins with YAML.

```yaml
---
type: architecture
status: current
tags:
- architecture
aliases: []
---
```

Common types:

* architecture
* component
* feature
* workflow
* decision
* pattern
* api
* domain
* memory

---# Standard Structure

Use appropriate headings depending on the document.

Architecture:

* Purpose
* Responsibilities
* Dependencies
* Important Classes
* Limitations
* Related

Component:

* Purpose
* Responsibilities
* Dependencies
* Public Interfaces
* Related

Feature:

* Overview
* Workflow
* Components
* Limitations
* Related

Decision:

* Context
* Problem
* Decision
* Consequences
* Related

Memory:

* Summary
* Context
* Resolution
* Lessons Learned
* Related

---# Relationships

Treat the vault as a knowledge graph.

Every note should connect to related:

* Architecture
* Components
* Features
* Decisions
* Workflows
* Memory

Avoid orphan pages.

---# AI Responsibilities

When code changes:

* Update affected documentation.
* Record important architectural decisions.
* Document significant lessons learned.
* Add links between related pages.
* Prefer modifying existing notes over creating new ones.

Documentation is considered complete when another developer can understand the concept without reading the implementation first.
""";
    }
}