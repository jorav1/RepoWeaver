using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RepoWeaver.Models;
using RepoWeaver.Interfaces;

namespace RepoWeaver.Services;

public class ProjectSessionService : IProjectSessionService
{
    private readonly IProjectService _projectService;

    private ProjectModel? _currentProject;
    private Dictionary<string, string> _promptCache = new();


 
 
// Session/project events (the global execution path is gone as of Phase D)

 
 public event EventHandler<ProjectModel?>? CurrentProjectChanged;
    public event EventHandler? IssuesUpdated;
    public event EventHandler? RepositoryChanged;

    public ProjectSessionService(IProjectService projectService)
    {
        _projectService = projectService ?? throw new ArgumentNullException(nameof(projectService));
    }

    public ProjectModel CurrentProject => _currentProject!;

    public bool HasProject => _currentProject != null;

    public void ClearProject()
    {
        _currentProject = null;
        _promptCache.Clear();
        CurrentProjectChanged?.Invoke(this, null!);
    }

    public async Task<bool> SetCurrentProjectAsync(ProjectModel project)
    {
        if (_currentProject?.Id == project.Id)
            return false;

        _currentProject = project;
        await ReloadPromptsAsync();
        CurrentProjectChanged?.Invoke(this, _currentProject);
        return true;
    }

    public async Task LoadProjectAsync(Guid projectId)
    {
        var project = await _projectService.GetProjectByIdAsync(projectId);
        if (project == null)
            return;

        _currentProject = project;
        await ReloadPromptsAsync();
        CurrentProjectChanged?.Invoke(this, _currentProject);
    }



    public void ReportIssuesUpdated() => IssuesUpdated?.Invoke(this, EventArgs.Empty);

    public void ReportRepositoryChanged() => RepositoryChanged?.Invoke(this, EventArgs.Empty);

    public Task<IDictionary<string, string>> LoadPromptsAsync()
    {
        return Task.FromResult<IDictionary<string, string>>(_promptCache);
    }

    public async Task ReloadPromptsAsync()
    {
        await Task.CompletedTask;
    }

    public async Task SwitchPromptPackAsync(string version)
    {
        await ReloadPromptsAsync();
    }
}