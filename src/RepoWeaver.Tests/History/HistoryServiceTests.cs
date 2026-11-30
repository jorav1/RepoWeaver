using System;
using System.Linq;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests.History;

public class HistoryServiceTests : IAsyncLifetime
{
    private readonly TestDatabase _db = new();
    private HistoryService _service = null!;

    public async ValueTask InitializeAsync() => _service = new HistoryService(_db.DbFactory);

    public ValueTask DisposeAsync()
    {
        _db.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task<(Guid RunId, Guid ProjectId)> SeedRunAsync(string title, WorkflowStatus status)
    {
        using var db = await _db.DbFactory.CreateDbContextAsync();
        var project = new ProjectEntity { Name = $"P-{Guid.NewGuid():N}", Description = "", ProjectFolder = "/p", DocumentationFolder = "Wiki" };
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        var run = new WorkflowRunEntity { ProjectId = project.Id, IssueTitle = title, Status = status, StartedAt = DateTime.UtcNow };
        db.WorkflowRuns.Add(run);
        db.WorkflowEvents.Add(new WorkflowEventEntity { WorkflowRunId = run.Id, Type = WorkflowEventType.Started, Title = "hello", Timestamp = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return (run.Id, project.Id);
    }

    [Fact]
    public async Task GetRunsAsync_ReturnsOnlyTheProjectsRuns()
    {
        var (mine, myProject) = await SeedRunAsync("mine", WorkflowStatus.Completed);
        var (other, _) = await SeedRunAsync("other", WorkflowStatus.Failed);

        var runs = await _service.GetRunsAsync(myProject);

        Assert.Single(runs);
        Assert.Equal(mine, runs[0].Id);
        Assert.NotEqual(other, runs[0].Id);
    }

    [Fact]
    public async Task GetRunAsync_ReturnsRunWithEvents_AndNullForUnknown()
    {
        var (id, _) = await SeedRunAsync("with events", WorkflowStatus.Completed);

        var run = await _service.GetRunAsync(id);

        Assert.NotNull(run);
        Assert.Equal("with events", run!.IssueTitle);
        Assert.Single(run.Events);
        Assert.Equal("hello", run.Events[0].Title);

        Assert.Null(await _service.GetRunAsync(Guid.NewGuid()));
    }
}
