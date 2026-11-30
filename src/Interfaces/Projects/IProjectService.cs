using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IProjectService
{
    Task<List<ProjectModel>> GetProjectsAsync();

    Task<ProjectModel?> GetCurrentProjectAsync();

    Task<ProjectModel> CreateProjectAsync(ProjectModel model);

    Task<ProjectModel> UpdateProjectAsync(ProjectModel model);

    Task DeleteProjectAsync(Guid projectId);

    Task SetCurrentProjectAsync(Guid projectId);

    Task<ProjectModel?> GetProjectByIdAsync(Guid projectId);


}
