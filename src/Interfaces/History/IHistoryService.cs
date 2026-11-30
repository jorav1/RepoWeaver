using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RepoWeaver.Models;
namespace RepoWeaver.Interfaces;
public interface IHistoryService
{
    Task<List<WorkflowRunModel>> GetRunsAsync(Guid projectId);

    Task<WorkflowRunModel?> GetRunAsync(Guid id);

  
}