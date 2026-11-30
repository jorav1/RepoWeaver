using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IProjectSessionService
{
    event EventHandler<ProjectModel?>? CurrentProjectChanged;
    event EventHandler? IssuesUpdated;
    event EventHandler? RepositoryChanged;

    Task LoadProjectAsync(Guid projectId);
    ProjectModel CurrentProject { get; }
    bool HasProject { get; }
    void ClearProject();
    Task<bool> SetCurrentProjectAsync(ProjectModel project);

    // Prompt Management
    Task<IDictionary<string, string>> LoadPromptsAsync();
    Task ReloadPromptsAsync();
    Task SwitchPromptPackAsync(string version);
}
