using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using RepoWeaver.Data.Entities;
using RepoWeaver.Models;
using RepoWeaver.Interfaces;

namespace RepoWeaver.Data;

public class RepoWeaverDbContext : DbContext
{
    private readonly ISecretFieldProtector? _secretProtector;

    public RepoWeaverDbContext(DbContextOptions<RepoWeaverDbContext> options, ISecretFieldProtector? secretProtector = null)
        : base(options) => _secretProtector = secretProtector;

    public DbSet<ProjectEntity> Projects => Set<ProjectEntity>();

    public DbSet<PromptTemplateEntity> PromptTemplates => Set<PromptTemplateEntity>();
    public DbSet<PromptVariableDefinitionEntity> PromptVariableDefinitions =>
        Set<PromptVariableDefinitionEntity>();
    public DbSet<PromptVariableValueEntity> PromptVariableValues =>
        Set<PromptVariableValueEntity>();
    public DbSet<PromptTemplateVariableEntity> PromptTemplateVariables =>
        Set<PromptTemplateVariableEntity>();

    public DbSet<RepositorySettingsEntity> RepositorySettings => Set<RepositorySettingsEntity>();

    public DbSet<IssueEntity> Issues => Set<IssueEntity>();

    public DbSet<IssueContextEntity> IssueContexts => Set<IssueContextEntity>();

    public DbSet<IssueConfigurationEntity> IssueConfigurations => Set<IssueConfigurationEntity>();

    public DbSet<IssueSourceEntity> IssueSources => Set<IssueSourceEntity>();

    public DbSet<IssueFilterEntity> IssueFilters => Set<IssueFilterEntity>();

    public DbSet<DoomLoopSettingsEntity> DoomLoopSettings => Set<DoomLoopSettingsEntity>();

    public DbSet<WorkflowRunEntity> WorkflowRuns => Set<WorkflowRunEntity>();
    public DbSet<WorkflowEventEntity> WorkflowEvents => Set<WorkflowEventEntity>();
    public DbSet<WorkflowDefinitionEntity> WorkflowDefinitions => Set<WorkflowDefinitionEntity>();
    public DbSet<WorkflowStepDefinitionEntity> WorkflowStepDefinitions =>
        Set<WorkflowStepDefinitionEntity>();

    public DbSet<AgentStreamEntity> AgentStreams => Set<AgentStreamEntity>();
    public DbSet<AgentStreamFrameEntity> AgentStreamFrames => Set<AgentStreamFrameEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureProject(modelBuilder);

        ConfigurePromptSystem(modelBuilder);

        ConfigureRepository(modelBuilder);

        ConfigureIssues(modelBuilder);

        ConfigureWorkflow(modelBuilder);

        if (_secretProtector is { } protector)
        {
            var converter = new ValueConverter<string, string>(
                v => protector.Protect(v),
                v => protector.Unprotect(v));

            modelBuilder.Entity<ProjectEntity>().Property(p => p.LlmAuthToken).HasConversion(converter);
            modelBuilder.Entity<ProjectEntity>().Property(p => p.IssueEnhancementAuthToken).HasConversion(converter);
            modelBuilder.Entity<RepositorySettingsEntity>().Property(p => p.Password).HasConversion(converter);
            modelBuilder.Entity<RepositorySettingsEntity>().Property(p => p.AccessToken).HasConversion(converter);
            modelBuilder.Entity<IssueSourceEntity>().Property(p => p.Password).HasConversion(converter);
            modelBuilder.Entity<IssueSourceEntity>().Property(p => p.AccessToken).HasConversion(converter);
        }
    }

    private static void ConfigureProject(ModelBuilder builder)
    {
        builder.Entity<ProjectEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.Property(x => x.Name).HasMaxLength(200).IsRequired();

            e.Property(x => x.Description).HasMaxLength(4000);

            e.HasIndex(x => x.Name).IsUnique();
        });

        builder.Entity<DoomLoopSettingsEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.Project)
                .WithOne(x => x.DoomLoopSettings)
                .HasForeignKey<DoomLoopSettingsEntity>(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => x.ProjectId).IsUnique();
        });
    }

    private static void ConfigurePromptSystem(ModelBuilder builder)
    {
        builder.Entity<PromptTemplateEntity>(e =>
        {
            e.HasKey(x => x.Id);

            // Single relationship: WorkflowStepDefinitionEntity.PromptTemplate owns the link (its PromptTemplateId FK).
            // The bare WorkflowStepId column is unmapped and stays NULL — GetPromptTemplatesAsync scopes via `== null ||`.

          //  e.HasIndex(x => new { x.Name }).IsUnique();
        });

        builder.Entity<PromptVariableDefinitionEntity>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ProjectId, x.Name }).IsUnique();   // per-project names: every project defines its own PlannerOutput/IssueTitle/etc.
        });

        builder.Entity<PromptVariableValueEntity>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.Project)
                .WithMany()
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.VariableDefinition)
                .WithMany(v => v.Values)
                .HasForeignKey(x => x.VariableDefinitionId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => new { x.ProjectId, x.VariableDefinitionId }).IsUnique();
        });

        builder.Entity<PromptTemplateVariableEntity>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasOne(x => x.PromptTemplate)
                .WithMany(t => t.TemplateVariables)
                .HasForeignKey(x => x.PromptTemplateId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.PromptVariableDefinition)
                .WithMany()
                .HasForeignKey(x => x.PromptVariableDefinitionId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => new { x.PromptTemplateId, x.PromptVariableDefinitionId }).IsUnique();
        });
    }

    private static void ConfigureRepository(ModelBuilder builder)
    {
        builder.Entity<RepositorySettingsEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.Project)
                .WithOne(x => x.RepositorySettings)
                .HasForeignKey<RepositorySettingsEntity>(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => x.ProjectId).IsUnique();
        });
    }

    private static void ConfigureIssues(ModelBuilder builder)
    {
        builder.Entity<IssueConfigurationEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.Project)
                .WithOne(x => x.IssueConfiguration)
                .HasForeignKey<IssueConfigurationEntity>(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => x.ProjectId).IsUnique();
        });

        builder.Entity<IssueSourceEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.IssueConfiguration)
                .WithMany(x => x.Sources)
                .HasForeignKey(x => x.IssueConfigurationId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => x.IssueConfigurationId);
        });

        builder.Entity<IssueFilterEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.IssueConfiguration)
                .WithMany(x => x.Filters)
                .HasForeignKey(x => x.IssueConfigurationId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => x.IssueConfigurationId);
        });

        builder.Entity<IssueEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.Project)
                .WithMany()
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(x => x.RemoteIssueId).HasMaxLength(128);

            e.Property(x => x.Title).HasMaxLength(512);

            e.Property(x => x.Description).HasMaxLength(4000);

            e.Property(x => x.State).HasMaxLength(50);

            e.Property(x => x.Labels).HasMaxLength(512);

            e.Property(x => x.Author).HasMaxLength(128);
            e.Property(x => x.Assignee).HasMaxLength(128);

            e.Property(x => x.Hash).HasMaxLength(64);

            e.HasIndex(x => x.ProjectId);
            e.HasIndex(x => x.RemoteIssueId);
        });

        builder.Entity<IssueContextEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.Issue)
                .WithMany(x => x.Context)
                .HasForeignKey(x => x.IssueId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(x => x.Reference).HasMaxLength(256);

            e.Property(x => x.Title).HasMaxLength(256);

            e.Property(x => x.Description).HasMaxLength(4000);

            e.HasIndex(x => x.IssueId);
        });
    }

    private static void ConfigureWorkflow(ModelBuilder builder)
    {
        builder.Entity<WorkflowDefinitionEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.Project)
                .WithMany()
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Description).HasMaxLength(4000);

            e.HasIndex(x => new { x.ProjectId, x.Name });
        });

        builder.Entity<WorkflowStepDefinitionEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.WorkflowDefinition)
                .WithMany(w => w.Steps)
                .HasForeignKey(x => x.WorkflowDefinitionId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.PromptTemplate)
                .WithMany()
                .HasForeignKey(x => x.PromptTemplateId)
                .OnDelete(DeleteBehavior.SetNull);

            e.HasIndex(x => new { x.WorkflowDefinitionId, x.Order });
        });

        builder.Entity<WorkflowRunEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.Project)
                .WithMany(x => x.WorkflowRuns)
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(x => x.RemoteIssueId).HasMaxLength(128);

            e.Property(x => x.IssueTitle).HasMaxLength(512);

            e.Property(x => x.Branch).HasMaxLength(256);

            e.Property(x => x.FinalCommitSha).HasMaxLength(64);

            e.Property(x => x.Summary);

            e.HasIndex(x => x.ProjectId);

            e.HasIndex(x => x.Status);

            e.HasIndex(x => x.StartedAt);

            e.HasIndex(x => new { x.ProjectId, x.StartedAt });

            e.HasIndex(x => new { x.ProjectId, x.RemoteIssueId });
        });

        builder.Entity<WorkflowEventEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.WorkflowRun)
                .WithMany(x => x.Events)
                .HasForeignKey(x => x.WorkflowRunId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(x => x.Title).HasMaxLength(256);

            e.Property(x => x.Message);

            e.Property(x => x.PayloadJson);

            e.HasIndex(x => x.WorkflowRunId);

            e.HasIndex(x => x.Timestamp);

            e.HasIndex(x => x.Type);

            e.HasIndex(x => x.Stage);

            e.HasIndex(x => new { x.WorkflowRunId, x.Timestamp });

            e.HasIndex(x => new { x.WorkflowRunId, x.Type });
        });

        builder.Entity<AgentStreamEntity>(e =>
        {
            e.HasKey(x => x.Id);

            e.HasOne(x => x.Project)
                .WithMany()
                .HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);

            // One prompt send hangs off the run it happened inside; deleting a run deletes its streams + frames with it.
            e.HasOne(x => x.WorkflowRun)
                .WithMany()
                .HasForeignKey(x => x.WorkflowRunId)
                .OnDelete(DeleteBehavior.Cascade);

            // Nullable on purpose: stream audit history must survive the step definition being removed or renamed (SetNull, not Restrict).
            e.HasOne(x => x.StepDefinition)
                .WithMany()
                .HasForeignKey(x => x.StepDefinitionId)
                .OnDelete(DeleteBehavior.SetNull);

            // PromptText / StdErrTail are unbounded on purpose — verbatim fidelity is the point of this table.

            e.HasIndex(x => x.ProjectId);
            e.HasIndex(x => x.WorkflowRunId);
        });

        builder.Entity<AgentStreamFrameEntity>(e =>
        {
            e.HasKey(x => x.Id);

            // Frames live or die with their send — the stream's wire-order replay is meaningless without its header.
            e.HasOne(x => x.AgentStream)
                .WithMany()
                .HasForeignKey(x => x.AgentStreamId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(x => x.FrameType).HasMaxLength(128);   // short label; the payload itself is unbounded.

            e.HasIndex(x => new { x.AgentStreamId, x.SequenceNo }).IsUnique();
        });
    }
}
