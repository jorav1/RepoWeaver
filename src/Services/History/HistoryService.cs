using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;


public class HistoryService : IHistoryService
{
    private readonly IDbContextFactory<RepoWeaverDbContext> _dbFactory;

    public HistoryService(IDbContextFactory<RepoWeaverDbContext> dbFactory)
    {
        _dbFactory = dbFactory ?? throw new ArgumentNullException(nameof(dbFactory));
    }

    /// <summary>
    /// Gets all workflow runs for the current project.
    /// </summary>
    public async Task<List<WorkflowRunModel>> GetRunsAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var runs =  await _db.WorkflowRuns
                            .Include(wf => wf.Events)
                            .Where(wfr => wfr.ProjectId == projectId).ToListAsync();

        return runs.Select(r => r.ToModel()).ToList();
               
    }  

    /// <summary>
    /// Gets a specific workflow run by ID.
    /// </summary>
    public async Task<WorkflowRunModel?> GetRunAsync(Guid id)
    {
          using var _db = await _dbFactory.CreateDbContextAsync();
            var run =  await _db.WorkflowRuns.Include(wf => wf.Events).FirstOrDefaultAsync(wf => wf.Id == id);
            return run?.ToModel();
    } 

}
