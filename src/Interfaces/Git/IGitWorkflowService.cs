using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

public interface IGitWorkflowService
{
    Task CreateFeatureBranchAsync(WorkflowContext context, CancellationToken ct);
    Task CommitChangesAsync(WorkflowContext context, string message, CancellationToken ct);
    Task MergeToMainAsync(WorkflowContext context, CancellationToken ct);
}
