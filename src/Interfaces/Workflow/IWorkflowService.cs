using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IWorkflowService
{
    Task InitializeDefaultWorkflowAsync(Guid projectId);
    Task<IEnumerable<string>> GetAvailableWorkflowsAsync(Guid projectId);
    Task ExecuteAsync(ProjectModel currentProject,
        IReadOnlyList<IssueModel> issues,
        IDictionary<string, string> promptPack,
        string? selectedWorkflowName = null,
        IProgress<AgentProgressEventModel>? progress = null,
        CancellationToken cancellationToken = default,
        string? batchBranch = null);
}
