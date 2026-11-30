using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using Xunit;

namespace RepoWeaver.Tests;

/// <summary>Graph rules of the stream tables: FK cascade, SetNull on step removal, verbatim prompt round-trip.</summary>
public class AgentStreamPersistenceTests : IDisposable
{
    private readonly TestDatabase _testDb = new();   // fresh in-memory SQLite per test instance — facts never share state.

    public AgentStreamPersistenceTests()
    {
        // SQLite does not enforce ON DELETE clauses unless foreign_keys is switched on; the DDL under test lives in those clauses. All pooled contexts share this one connection, so it sticks for every scope below.
        using var pragma = _testDb.CreateContext();
        pragma.Database.ExecuteSqlRaw("PRAGMA foreign_keys = ON;");
    }

    public void Dispose() => _testDb.Dispose();

    [Fact]
    public void Prompt_And_Frames_Roundtrip_Bit_Identical_In_A_Fresh_Scope()
    {
        var (project, run, step) = SeedGraph();

        const string prompt = "Rework round 1\n\n- keep the public API unchanged\n\ttabbed line ✓";   // verbatim fidelity: newline, tab and non-ASCII must survive byte-for-byte.
        using (var writeDb = _testDb.CreateContext())
        {
            AddStream(writeDb, project.Id, run.Id, step.Id, prompt);
            AddStream(writeDb, project.Id, run.Id, step.Id, "");   // empty-string case: the column is NOT NULL by design — "" must come back as "", never null.
        }

        using var read = _testDb.CreateContext();
        var streams = read.AgentStreams.Where(s => s.WorkflowRunId == run.Id).ToList();
        Assert.Equal(2, streams.Count);

        // Match on the exact string: a byte-for-byte mismatch would find no row and fail here.
        var stream = Assert.Single(streams, s => s.PromptText == prompt);
        Assert.True(stream.StepDefinitionId.HasValue && step.Id == stream.StepDefinitionId.Value);
        Assert.True(streams.Any(s => s.PromptText.Length == 0), "empty prompt must round-trip as empty string");

        // Frame replay in sequence order: dense from zero, then wire-order payloads byte-identical to what was written.
        var frames = read.AgentStreamFrames.Where(f => f.AgentStreamId == stream.Id).OrderBy(f => f.SequenceNo).ToList();
        Assert.Equal(3, frames.Count);

        for (int i = 0; i < frames.Count; i++)
            Assert.True(frames[i].SequenceNo == i);

        var wire = frames.Select(f => (f.FrameType, f.PayloadJson)).ToArray();
        Assert.Equal(new[] { ("assistant_message_event", "{\"a\":1}"), ("tool_execution_start", "{\"b\":2}"), ("raw", "unparseable line") }, wire);
    }

    [Fact]
    public void Run_Deletion_Cascades_Streams_And_Frames()
    {
        var (project, run, step) = SeedGraph();
        using (var writeDb = _testDb.CreateContext())
            AddStream(writeDb, project.Id, run.Id, step.Id, "prompt text");

        using (var db = _testDb.CreateContext())
        {
            var row = Assert.Single(db.WorkflowRuns.Where(r => r.Id == run.Id));   // tracked entity — Remove issues the SQL delete the cascade then fires on.
            db.Remove(row);
            db.SaveChanges();
        }

        using var read = _testDb.CreateContext();
        Assert.Empty(read.AgentStreams.ToList());
        Assert.Empty(read.AgentStreamFrames.ToList());
    }

    [Fact]
    public void Step_Definition_Removal_Nulls_Stream_Fk_But_Keeps_It()
    {
        var (project, run, step) = SeedGraph();
        using (var writeDb = _testDb.CreateContext())
            AddStream(writeDb, project.Id, run.Id, step.Id, "keep me");

        using (var db = _testDb.CreateContext())
        {
            var row = Assert.Single(db.WorkflowStepDefinitions.Where(s => s.Id == step.Id));
            db.Remove(row);
            db.SaveChanges();
        }

        // SetNull on purpose: the audit rows outlive their step definition; frames stay replayable.
        using var read = _testDb.CreateContext();
        var streams = read.AgentStreams.ToList();
        Assert.Single(streams);
        Assert.Null(streams[0].StepDefinitionId);
        Assert.Equal(3, read.AgentStreamFrames.Where(f => f.AgentStreamId == streams[0].Id).ToList().Count);
    }

    private (ProjectEntity project, WorkflowRunEntity run, WorkflowStepDefinitionEntity step) SeedGraph()
    {
        using var db = _testDb.CreateContext();

        // Minimal graph the header hangs off: one definition chain so the nullable SetNull FK has a target.
        var project = new ProjectEntity { Id = Guid.NewGuid() };
        var definition = new WorkflowDefinitionEntity { Id = Guid.NewGuid(), ProjectId = project.Id };
        var step = new WorkflowStepDefinitionEntity { Id = Guid.NewGuid(), WorkflowDefinitionId = definition.Id };
        var run = new WorkflowRunEntity { Id = Guid.NewGuid(), ProjectId = project.Id };

        db.Projects.Add(project);
        db.WorkflowDefinitions.Add(definition);
        db.WorkflowStepDefinitions.Add(step);
        db.WorkflowRuns.Add(run);
        db.SaveChanges();

        return (project, run, step);   // tuple element names feed the deconstruction.
    }

    private void AddStream(RepoWeaverDbContext db, Guid projectId, Guid runId, Guid stepDefId, string promptText)
    {
        var stream = new AgentStreamEntity { Id = Guid.NewGuid(), ProjectId = projectId, WorkflowRunId = runId, StepDefinitionId = stepDefId, PromptText = promptText };

        int sequenceNo = 0;   // dense from zero — the composite unique index under test.
        foreach ((string type, string payload) in new[] { ("assistant_message_event", "{\"a\":1}"), ("tool_execution_start", "{\"b\":2}"), ("raw", "unparseable line") })
            db.AgentStreamFrames.Add(new AgentStreamFrameEntity { Id = Guid.NewGuid(), AgentStreamId = stream.Id, SequenceNo = sequenceNo++, FrameType = type, PayloadJson = payload });

        db.AgentStreams.Add(stream);
        db.SaveChanges();
    }
}
