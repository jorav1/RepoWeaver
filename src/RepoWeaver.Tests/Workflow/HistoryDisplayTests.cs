using System;
using System.Text.Json;
using RepoWeaver.Data;
using RepoWeaver.Models;
using Xunit;

namespace RepoWeaver.Tests;

public class HistoryDisplayTests
{
    [Fact]
    public void PayloadText_UnwrapsJsonQuotedString()
    {
        var e = new WorkflowEventModel { PayloadJson = JsonSerializer.Serialize("line1\nline2") };
        Assert.Equal("line1\nline2", e.PayloadText);
    }

    [Fact]
    public void PayloadText_ReturnsRawForObjectPayload()
    {
        const string json = "{\"attempt\":1}";
        var e = new WorkflowEventModel { PayloadJson = json };
        Assert.Equal(json, e.PayloadText);
    }

    [Fact]
    public void PayloadText_NullWhenEmpty()
    {
        var e = new WorkflowEventModel();
        Assert.Null(e.PayloadText);
        Assert.False(e.HasPayload);
    }

    [Fact]
    public void RunStatusColor_FollowsThemeColors()
    {
        Assert.Equal("#4CAF50", new WorkflowRunModel { Status = WorkflowStatus.Completed }.StatusColor);
        Assert.Equal("#D32F2F", new WorkflowRunModel { Status = WorkflowStatus.Failed }.StatusColor);
        Assert.Equal("#D32F2F", new WorkflowRunModel { Status = WorkflowStatus.Cancelled }.StatusColor);
        Assert.Equal("#FFB300", new WorkflowRunModel { Status = WorkflowStatus.Running }.StatusColor);
    }

    [Fact]
    public void EventStatusColor_FollowsSuccess()
    {
        Assert.Equal("#4CAF50", new WorkflowEventModel { Success = true }.StatusColor);
        Assert.Equal("#D32F2F", new WorkflowEventModel { Success = false }.StatusColor);
    }

    [Fact]
    public void DurationText_FormatsByMagnitude()
    {
        var start = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal("45s", new WorkflowRunModel { StartedAt = start, FinishedAt = start.AddSeconds(45) }.DurationText);
        Assert.Equal("1m 30s", new WorkflowRunModel { StartedAt = start, FinishedAt = start.AddSeconds(90) }.DurationText);
        Assert.Equal("2h 05m", new WorkflowRunModel { StartedAt = start, FinishedAt = start.AddHours(2).AddMinutes(5) }.DurationText);
        Assert.Equal("—", new WorkflowRunModel { StartedAt = start }.DurationText);
    }

    [Fact]
    public void StageLabel_UsesFriendlyNames()
    {
        Assert.Equal("Planning", new WorkflowEventModel { Stage = WorkflowStage.Planning }.StageLabel);
        Assert.Equal("General", new WorkflowEventModel { Stage = WorkflowStage.None }.StageLabel);
        Assert.Equal("Merging", new WorkflowEventModel { Stage = WorkflowStage.Merging }.StageLabel);
    }

    [Fact]
    public void BodyText_EmptyWhenDescriptionRepeatsTitle()
    {
        var e = new WorkflowEventModel { Title = "Worker run 1", Description = "Worker run 1" };
        Assert.Equal("", e.BodyText);
        e.Description = "extra detail";
        Assert.Equal("extra detail", e.BodyText);
    }
}
