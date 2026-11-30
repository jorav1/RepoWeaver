using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Helpers;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;
using RepoWeaver.Services;

public class WorkflowService : IWorkflowService
{
    private readonly IRepositoryService _gitService;
    private readonly IDbContextFactory<RepoWeaverDbContext> _dbFactory;
    private readonly IAgentRuntime? _agentRuntime;
    private readonly IGitWorkflowService _gitWorkflowService;
    private readonly IWorkflowLogger _logger;
    private readonly IWorkflowProgressService _progressService;
    private readonly IIssueService _issueService;

        private readonly IAgentControlService? _control;   // steering router — DI always provides it; tests may omit.

    public List<WorkflowStepDefinitionModel> StepDefinitions { get; set; } = new();

    public WorkflowService(
        IRepositoryService gitService,
        IDbContextFactory<RepoWeaverDbContext> dbFactory,
        IAgentRuntime? agentRuntime = null,
        IGitWorkflowService? gitWorkflowService = null,
        IWorkflowLogger? logger = null,
        IWorkflowProgressService? progressService = null,
        IIssueService issueService = null!,
        IAgentControlService? control = null
    )
    {
        _gitService = gitService;
        _dbFactory = dbFactory;
        _agentRuntime = agentRuntime;
        _control = control;
        _gitWorkflowService =
            gitWorkflowService ?? throw new ArgumentNullException(nameof(gitWorkflowService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _progressService =
            progressService ?? throw new ArgumentNullException(nameof(progressService));
        _issueService = issueService;
    }


    // Builds the agent's prompt: template content with all run variables resolved.
    private async Task<string> BuildPromptAsync(
        WorkflowContext context,
        WorkflowStepDefinitionModel stepDef
    )
    {
        using var db = await _dbFactory.CreateDbContextAsync();
        var workflowStep = await db
            .WorkflowStepDefinitions.Include(a => a.PromptTemplate)
            .FirstOrDefaultAsync(a => a.Id == stepDef.Id);

        if (workflowStep == null)
            throw new Exception($"Agent step \"{stepDef.Name}\" not found.");

        var template = workflowStep.PromptTemplate;
        if (template == null)
            throw new Exception(
                $"Template for role \"{workflowStep.Role}\" not found for agent step \"{stepDef.Name}\"."
            );
        return ApplySubstitutions(template.Content, await BuildSubstitutionValuesAsync(context));
    }

    // Run variables shared by every prompt and condition: common issue/project values plus the runtime git shas,
    // then every registered project variable (context data written by earlier steps wins).
    private async Task<Dictionary<string, string>> BuildSubstitutionValuesAsync(WorkflowContext context)
    {
        using var db = await _dbFactory.CreateDbContextAsync();

        string contextItemList = "";

        if (context.Issue.ContextItems != null)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Issue has related attachments at paths:");
            foreach (var contextItem in context.Issue.ContextItems)
            {
                if (string.IsNullOrEmpty(contextItem.Reference))
                {
                    continue;
                }
                sb.AppendLine(contextItem.Reference);
            }
            contextItemList = sb.ToString();
        }

        var substitutionValues = new Dictionary<string, string>
        {
            { "IssueTitle", context.Issue?.Title ?? "" },
            { "IssueBody" , context.Issue?.Description ?? ""},
            { "WikiFolder", (context.Project?.ProjectFolder ?? "") + context.Project?.DocumentationFolder},
            { "ProjectId", context.Project?.Id.ToString() ?? "" },
            { "IssueId", (context.Issue?.Id ?? Guid.Empty).ToString() },
            { "AttachmentList", contextItemList},
            { "BaseCommitSha", context.OriginalSha ?? "" },
            { "CommitSha", context.CommitSha ?? "" },
            { "ProjectName", context.Project?.Name ?? "" }
        };

        foreach (var variable in await db.PromptVariableDefinitions.Where(v => v.ProjectId == context.Project!.Id).ToListAsync())
        {
            var name = variable.Name;
            if (!substitutionValues.ContainsKey(name))
                substitutionValues[name] = ""; // registered but no value for this run

            var output = context.Get<string>(name);
            if (output != null)
                substitutionValues[name] = output;
        }

        return substitutionValues;
    }

    // Single {Key} convention site — prompts and conditions share it.
    private static string ApplySubstitutions(string content, IDictionary<string, string> values)
    {
        var result = content;
        foreach (var kvp in values)
            result = result.Replace($"{{{kvp.Key}}}", kvp.Value);

        return result;
    }

    // The Condition field holds exactly one bare variable name (e.g. ArchitectOutput); legacy `{Name}` / `{{Name}}` forms are stripped down to that same token.
    // Null = not a single variable name → callers treat the field as literal text and run without the gate.
    private static string? UnwrapConditionName(string condition)
    {
        var name = condition.Trim();
        while (name.StartsWith("{") && name.EndsWith("}"))
            name = name.Substring(1, name.Length - 2);

        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsWhiteSpace))
            return null;

        return name;
    }

    // Runs one agent step with a fully built prompt and captures its plain-text output.
    private async Task<string> ExecuteAgentStepAsync(
        WorkflowContext context,
        WorkflowStepDefinitionModel stepDef,
        string fullPrompt,
        CancellationToken cancellationToken,   // rework round index — retry call sites pass their own loop counter.
        int attemptNumber = 0
    )
    {
        var runtime = _agentRuntime ?? new PiProcessService();
        context.AgentRuntime = runtime;

        // Bridge runtime progress to workflow progress — and feed a per-step doom-loop detector on the SAME pipeline (ticket #14: one detector per step execution), configured from the project's saved settings (Phase 18). One-shot steps can't abort in-place, so this is report-only: it logs once when the loop trips Critical.
        var (doomEnabled, doomOptions) = ResolveDoomSettings(context.Project);
        var doomDetector = new DoomLoopDetector(doomOptions);
        bool doomLogged = false;
        EventHandler<AgentProgressEventModel>? progressHandler = null;
        progressHandler = (s, e) =>
        {
            _progressService.Report(context, e);   // full model overload: typed Activity/ToolName reach the per-session Reporter as one event each.
            if (!doomEnabled) return;   // detection fully off — no scoring, no reports.
            var analysis = doomDetector.Update(e);
            if (analysis.State == DoomLoopState.Critical && !doomLogged)
            {
                doomLogged = true;
                _progressService.Report(context, $"Possible repetitive behavior detected in step \"{stepDef.Name}\" (score {analysis.Score}). Report-only: one-shot steps cannot abort in-place.", StageForRole(stepDef.Role), WorkflowEventType.Error);
            }
        };
        runtime.Progress += progressHandler;

        // Raw stream capture engages only for a real pi process — an injected fake runtime carries no frames, so nothing persists from it. (ponytail: concrete-type check keeps IAgentRuntime stable; add to the interface if another real runtime ever appears.)
        var rawFramesRuntime = runtime as PiProcessService;
        AgentStreamCapture streamCapture = new();   // fresh per-send buffer — windows can't leak into each other by construction.
        EventHandler<AgentStreamFrameModel>? rawHandler = null;
        if (rawFramesRuntime is not null)
        {
            rawHandler = (_, f) => streamCapture.Record(f.FrameType, f.RawLine);
            rawFramesRuntime.RawFrames += rawHandler;
        }
        _progressService.Report(context, $"Starting {stepDef.Name} step", StageForRole(stepDef.Role), WorkflowEventType.Started);   // Step boundary — the execution window's CurrentStage readout comes from these

        AgentExecutionResultModel? result = null;      // hoisted so a throwing/cancelled send is still persisted below.
        string modelName = "";                        // assigned inside try once request exists (one place for model resolution).
        try
        {
            var request = BuildExecutionRequest(context, stepDef, fullPrompt);   // shared shape with the persistent session path — one place for drift.

            modelName = request.Model;

            result = await runtime.ExecuteAsync(request, cancellationToken);

            if (result == null)
                throw new Exception($"Agent step \"{stepDef.Name}\" returned no result.");
            if (!result.Success)
                // Self-documenting failure: which branch + stderr tail, so a live death is diagnosable from the message alone.
                throw new Exception($"Agent step \"{stepDef.Name}\" process failed. {result.RawOutput} [{string.Join(" ", result.Warnings)}]");

            RecordStepOutput(context, stepDef, result.RawOutput);   // history + OutputVariable — shared with the session path.

            return result.RawOutput;
        }
        finally
        {
            if (progressHandler != null)
                runtime.Progress -= progressHandler;

            if (rawFramesRuntime is not null && rawHandler is not null)
                rawFramesRuntime.RawFrames -= rawHandler;

            // Persist this send even when it failed or was cancelled — its partial frames are exactly the audit history that matters most when things die. Best-effort inside: a persistence failure must never mask this step's real outcome (mirrors the run-end status-write guard).
            if (rawFramesRuntime is not null)
                await SaveAgentStreamBestEffortAsync(context, stepDef, modelName, attemptNumber, fullPrompt, result, streamCapture.Frames);
        }
    }

    // Pre-Role-vintage step rows store their identity only in BuiltInStepName; recover Role for them.
    private static PromptRole? RoleFromBuiltInStep(string? builtIn) => builtIn switch
    {
        "Planner" => PromptRole.Planner,
        "Worker" => PromptRole.Worker,
        "Reviewer" => PromptRole.Reviewer,
        "Documentation" => PromptRole.Documenter,
        _ => null,
    };

    // Step-boundary stage for the execution window's CurrentStage readout; custom roles report None.
    private static WorkflowStage StageForRole(PromptRole? role) => role switch
    {
        PromptRole.Planner => WorkflowStage.Planning,
        PromptRole.Worker => WorkflowStage.Coding,
        PromptRole.Reviewer => WorkflowStage.Reviewing,
        PromptRole.Documenter => WorkflowStage.Documentation,
        _ => WorkflowStage.None,
    };

    public async Task InitializeDefaultWorkflowAsync(Guid projectId)
    {
        using var db = await _dbFactory.CreateDbContextAsync();

        var workflowEntity = new WorkflowDefinitionEntity
        {
            ProjectId = projectId,
            Name = "Default Workflow",
            Description = "Standard issue handling workflow",
            Created = DateTime.UtcNow,
            Updated = DateTime.UtcNow,
            IsActive = true,
            Steps = new List<WorkflowStepDefinitionEntity>
            {
                new()
                {
                    Name = "Planner",
                    Type = WorkflowStepType.Agent,
                    Order = 1,
                    BuiltInStepName = "Planner",
                    Role = PromptRole.Planner,
                    Enabled = true,
                    ContinueOnFailure = false,
                    OutputVariable = "PlannerOutput",
                    PromptTemplate = new PromptTemplateEntity
                    {
                        Content = FullPrompts.GetFullPlannerPrompt(),
                        Role = PromptRole.Planner,
                        Name ="Planner"
                    },
                },
                new()
                {
                    Name = "Worker",
                    Type = WorkflowStepType.Agent,
                    Order = 2,
                    BuiltInStepName = "Worker",
                    Role = PromptRole.Worker,
                    RetryCount = 3,
                    Enabled = true,
                    ContinueOnFailure = false,
                    OutputVariable = "WorkerOutput",
                    PromptTemplate = new PromptTemplateEntity
                    {
                        Content = FullPrompts.GetFullWorkerPrompt(),
                        Role = PromptRole.Worker,
                        Name = "Worker"
                    },
                },
                new()
                {
                    Name = "Reviewer",
                    Type = WorkflowStepType.Agent,
                    Order = 3,
                    BuiltInStepName = "Reviewer",
                    Role = PromptRole.Reviewer,
                    Enabled = true,
                    ContinueOnFailure = false,
                    OutputVariable = "ReviewerOutput",
                    PromptTemplate = new PromptTemplateEntity
                    {
                        Content = FullPrompts.GetFullReviewerPrompt(),
                        Role = PromptRole.Reviewer,
                        Name ="Reviewer"
                    },
                },
                new()
                {
                    Name = "Documentation",
                    Type = WorkflowStepType.Agent,
                    Order = 4,
                    BuiltInStepName = "Documentation",
                    Role = PromptRole.Documenter,
                    Enabled = true,
                    ContinueOnFailure = false,
                    OutputVariable = "DocumentationOutput",
                    PromptTemplate = new PromptTemplateEntity
                    {
                        Content = FullPrompts.GetFullDocumenterPrompt(),
                        Role = PromptRole.Documenter,
                        Name = "Documenter"
                    },
                },
            },
        };

        db.WorkflowDefinitions.Add(workflowEntity);

        foreach (var step in workflowEntity.Steps)
        {
            if (string.IsNullOrEmpty(step.OutputVariable))
                continue;
            var existingVariable = await db.PromptVariableDefinitions.FirstOrDefaultAsync(v =>
                v.ProjectId == projectId && v.Name == step.OutputVariable
            );
            if (existingVariable == null)
            {
                db.PromptVariableDefinitions.Add(
                    new PromptVariableDefinitionEntity
                    {
                        Id = Guid.NewGuid(),
                        ProjectId = projectId,
                        Name = step.OutputVariable,
                        Description = $"Output from {step.Name} step",
                        Type = PromptVariableType.UserEditable,
                        AllowDelete = false,
                        AllowEdit = false,
                    }
                );
            }
        }
        await db.SaveChangesAsync();
    }

    public async Task<IEnumerable<string>> GetAvailableWorkflowsAsync(Guid projectId)
    {
        using var db = await _dbFactory.CreateDbContextAsync();
        return await db.WorkflowDefinitions
            .Where(w => w.ProjectId == projectId && w.IsActive)
            .Select(w => w.Name)
            .ToListAsync();
    }

    public async Task ExecuteAsync(
        ProjectModel currentProject,
        IReadOnlyList<IssueModel> issues,
        IDictionary<string, string> promptPack,
        string? selectedWorkflowName = null,
        IProgress<AgentProgressEventModel>? progress = null,
        CancellationToken cancellationToken = default,
        string? batchBranch = null
    )
    {
        if (issues.Count == 0)
            return;

        _progressService.Report(
            new WorkflowContext { Project = currentProject, Issue = issues[0], Reporter = progress },   // every context the executor builds carries the caller's reporter — per-session routing
            $"Starting workflow ({issues.Count} issues)",
            WorkflowStage.None,
            WorkflowEventType.Started
        );

        // Load relevant steps from DB for the project and optionally selected workflow
        using (var db = await _dbFactory.CreateDbContextAsync())
        {
            var query = db.WorkflowDefinitions
                .Include(w => w.Steps)
                    .ThenInclude(s => s.PromptTemplate)
                .Where(w => w.ProjectId == currentProject.Id && w.IsActive);

            if (!string.IsNullOrEmpty(selectedWorkflowName))
            {
                query = query.Where(w => w.Name == selectedWorkflowName);
            }

            var workflowEntity = await query.FirstOrDefaultAsync() ?? throw new Exception($"No active workflow found for project {currentProject.Id}.");

            StepDefinitions = workflowEntity.Steps.Select(s => new WorkflowStepDefinitionModel
                    {
                        Id = s.Id,
                        Name = s.Name,
                        Description = s.Description,
                        Type = s.Type,
                        ModelName = s.ModelName,
                        Role = s.Role ?? RoleFromBuiltInStep(s.BuiltInStepName),   // pre-Role-vintage rows carry identity only in BuiltInStepName
                        OutputVariable = s.OutputVariable,
                        Enabled = s.Enabled,
                        Order = s.Order,
                        Condition = s.Condition,
                        RequiredString = s.RequiredString,
                        ContinueOnFailure = s.ContinueOnFailure,
                        RetryCount = s.RetryCount,
                        BuiltInStepName = s.BuiltInStepName,
                    }).ToList();
        }
        foreach(var step in StepDefinitions)
        {
        }
        foreach (var issue in issues)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _progressService.Report(
                new WorkflowContext { Project = currentProject, Issue = issue, Reporter = progress },
                $"Starting processing {issue.Title}",
                WorkflowStage.None,
                WorkflowEventType.Log
            );

            bool isSuccess = false;
            bool wasCancelled = false;
            string summary = $"Completed {issue.Title}";
            Guid? currentRunEntityId = null;
            WorkflowContext? context = null;

            try
            {
                context = new WorkflowContext
                {
                    Project = currentProject,
                    Issue = issue,
                    GitService = _gitService,
                    AgentRuntime = _agentRuntime ?? new PiProcessService(),
                    Reporter = progress,   // per-session routing
                    BatchBranch = batchBranch,   // pull-request mode: one shared branch for the whole session
                };

                // Task 2: Process local attachments for this issue before starting workflow steps
                 if (currentProject.EnableImageContext)
                 {
                     try {
                        await _issueService.ProcessLocalContextAsync(issue.Id, currentProject);
                     } catch (Exception ex) { _logger.Log(context, WorkflowStage.None, $"Issue context processing failed for '{issue.Title}': {ex.Message}", WorkflowEventType.Error); }   // Best-effort: a bad attachment must not sink the issue — but leave a trace.
                 }

                using var dbRun = await _dbFactory.CreateDbContextAsync();
                var runEntity = new WorkflowRunEntity
                {
                    Id = Guid.NewGuid(),
                    ProjectId = currentProject.Id,
                    RemoteIssueId = issue.RemoteIssueId,
                    IssueId = issue.Id,
                    IssueTitle = issue.Title,
                    Status = WorkflowStatus.Running,
                    StartedAt = DateTime.UtcNow,
                };
                dbRun.WorkflowRuns.Add(runEntity);
                await dbRun.SaveChangesAsync();
                currentRunEntityId = runEntity.Id;
                context.WorkflowRunId = runEntity.Id;

                // D3: anchors are required only when a worker is in the mix — plan feeds {PlannerOutput} into the implementation prompt, review gates merge.
                var workerSteps = StepDefinitions.Where(s => s.Enabled && s.Role == PromptRole.Worker);
                WorkflowStepDefinitionModel? reviewerDef = null;
                if (workerSteps.Any())
                {
                    RequireEnabledStep(PromptRole.Planner);   // exact existing throw message
                    reviewerDef = StepDefinitions.Where(s => s.Enabled && s.Role == PromptRole.Reviewer)
                        .OrderBy(s => s.Order).FirstOrDefault()
                        ?? throw new Exception("The workflow is missing an enabled Reviewer step.");
                }

                if (currentProject.EnableGit)
                    await _gitWorkflowService.CreateFeatureBranchAsync(context, cancellationToken);   // R1 feature branch → {{BaseCommitSha}} + Branch in context

                bool documenterRan = false;
                foreach (var stepDef in StepDefinitions.Where(s => s.Enabled).OrderBy(s => s.Order))
                {
                    if (stepDef.Role == PromptRole.Worker)          // composite — owns the first enabled Reviewer. Failures stay fatal: a cap-exhausted rejection must fail the issue, no merge.
                        await RunWorkerCompositeAsync(context, stepDef, reviewerDef!, cancellationToken);
                    else if (reviewerDef != null && stepDef.Id == reviewerDef.Id)   // already ran inside the composite's loop
                        continue;
                    else if (stepDef.Role == PromptRole.Documenter && !currentProject.EnableDocumentation)
                        _logger.Log(context, WorkflowStage.None, "Documentation disabled for this project — skipping documentation step.", WorkflowEventType.Log);
                    else                                            // R2 Planner / R6 Documenter / custom: one-shot turn + OutputVariable
                        if (await ExecuteStepAsync(context, stepDef, cancellationToken) && stepDef.Role == PromptRole.Documenter)
                            documenterRan = true;
                }

                if (currentProject.EnableDocumentation && !documenterRan)   // no doc output → nothing to commit before merge
                    _logger.Log(context, WorkflowStage.None, "Documentation enabled but no documentation was produced — skipping the documentation commit.", WorkflowEventType.Log);

                if (currentProject.EnableGit && documenterRan)    // R7 — commit the doc changes before merge so main receives them too
                    await _gitWorkflowService.CommitChangesAsync(
                        context, $"Documentation updates for issue '{issue.Title}'", cancellationToken);

                if (currentProject.EnableGit)                    // R8 — merge back to main after docs are committed
                    await _gitWorkflowService.MergeToMainAsync(context, cancellationToken);

                isSuccess = true;
                summary = $"Successfully completed {issue.Title}";
                _progressService.Report(
                    context,
                    summary,
                    WorkflowStage.Completed,
                    WorkflowEventType.Finished
                );
            }
            catch (OperationCanceledException) { wasCancelled = true; }
            catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    isSuccess = false;
                    summary = $"Failed to complete {issue.Title}: {ex.Message}";
                    _logger.Log(
                        context!,
                        WorkflowStage.Failed, // Fixed from Failure
                        summary,
                        WorkflowEventType.Error,
                        false,
                        ex.Message
                    );

                    // Re-throw so that callers (like unit tests) can detect the failure via exception 
                    // and avoid silent failures in production/tests where exceptions are expected.
                    throw;
                }
            finally
            {
                if (currentRunEntityId.HasValue && context != null)
                {
                    using var dbFinal = await _dbFactory.CreateDbContextAsync();
                    var finalRun = await dbFinal.WorkflowRuns.FindAsync(currentRunEntityId.Value);
                    if (finalRun != null)
                    {
                        finalRun.Status = isSuccess
                            ? WorkflowStatus.Completed
                            : WorkflowStatus.Failed;
                        finalRun.FinishedAt = DateTime.UtcNow;
                        finalRun.Summary = summary;
                        // Run totals: every send's UsageReported event already folded into the context at the Report choke point.
                        finalRun.InputTokens = context.InputTokens;
                        finalRun.OutputTokens = context.OutputTokens;

                        // Save events from context to database (Phase 4: Observability)
                        foreach (var historyEvent in context.History)
                        {
                            dbFinal.WorkflowEvents.Add(historyEvent.ToEntity());
                        }

                        await dbFinal.SaveChangesAsync();
                    }
                }

                // Reflect the outcome on the issue itself so the UI can split completed vs active.
                if (context != null)
                {
                    var finalStatus = wasCancelled ? WorkflowStatus.Cancelled : isSuccess ? WorkflowStatus.Completed : WorkflowStatus.Failed;
                    try
                    {
                        await _issueService.UpdateIssueStatusAsync(currentProject.Id, issue.RemoteIssueId, finalStatus);
                    }
                    catch
                    {
                        // Best-effort: a status write must not mask the real outcome of the run.
                    }
                }
            }
        }
        _progressService.Report(
            new WorkflowContext { Project = currentProject, Reporter = progress },
            "All issues completed.",
            WorkflowStage.Completed,
            WorkflowEventType.WorkflowFinished
        );
    }

    // One-shot step: condition gate (D5) → prompt build → agent run. ContinueOnFailure swallows non-cancellation failures so the walk continues; cancellation still stops the issue.
    private async Task<bool> ExecuteStepAsync(WorkflowContext context, WorkflowStepDefinitionModel stepDef, CancellationToken cancellationToken)
    {
        // Condition field gate for one-shot steps only (D5); worker/reviewer composite ignores both fields by design.
        if (!string.IsNullOrWhiteSpace(stepDef.Condition))
        {
            var name = UnwrapConditionName(stepDef.Condition);   // exactly one variable name after stripping outer braces; null → literal text, no gate.
            string upstreamValue = "";
            bool primaryMet;
            if (name is not null)
            {
                var values = await BuildSubstitutionValuesAsync(context);
                upstreamValue = values.GetValueOrDefault(name, "");
                primaryMet = !string.IsNullOrWhiteSpace(upstreamValue);
            }
            else
            {
                _logger.Log(context, WorkflowStage.None, $"Step \"{stepDef.Name}\" condition isn't a single variable name — running without the gate.", WorkflowEventType.Log);
                primaryMet = true;
            }

            if (!primaryMet)
            {
                _logger.Log(context, WorkflowStage.None, $"Step \"{stepDef.Name}\" skipped — {name} has no output yet.", WorkflowEventType.Log);
                return false;
            }

            // Fork gate: case-sensitive substring of the named step's raw response. Empty field = off; with no variable name above there is nothing to check against.
            if (name is not null && !string.IsNullOrWhiteSpace(stepDef.RequiredString) && !upstreamValue.Contains(stepDef.RequiredString, StringComparison.Ordinal))
            {
                _logger.Log(context, WorkflowStage.None, $"Step \"{stepDef.Name}\" skipped — required text not found in {name}'s output.", WorkflowEventType.Log);
                return false;
            }
        }

        var fullPrompt = await BuildPromptAsync(context, stepDef);
        var maxRetries = Math.Max(0, context.Project?.RetryCount ?? 0);   // project-level cap for one-shot process failures; worker retries live on the step definition
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await ExecuteAgentStepAsync(context, stepDef, fullPrompt, cancellationToken, attemptNumber: attempt);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;   // cancellation is always fatal — never retry a cancelled run
            }
            catch (Exception ex) when (attempt < maxRetries)
            {
                _logger.Log(context, WorkflowStage.None, $"Agent step \"{stepDef.Name}\" failed ({ex.Message}) — retrying, attempt {attempt + 2} of {maxRetries + 1}.", WorkflowEventType.Error);
            }
            catch (Exception ex) when (stepDef.ContinueOnFailure)
            {
                _logger.Log(context, WorkflowStage.None, $"Agent step \"{stepDef.Name}\" failed but ContinueOnFailure is set — continuing: {ex.Message}", WorkflowEventType.Error);
                return false;
            }
        }
    }

    // Worker/reviewer retry cycle as one composite (D2/D7): the worker step owns the first enabled Reviewer in Order. Its Condition is not evaluated — a skipped worker would leave nothing to review/merge — and its failures stay fatal: cap-exhausted rejection fails the issue, no merge.
    private async Task RunWorkerCompositeAsync(WorkflowContext context, WorkflowStepDefinitionModel workerDef, WorkflowStepDefinitionModel reviewerDef, CancellationToken cancellationToken)
    {
        var workerBasePrompt = await BuildPromptAsync(context, workerDef);   // original prompt of this run (R3)

        int maxRetries = Math.Max(0, workerDef.RetryCount);

        // One instance across the whole issue so session + every step share it and its Progress event. Runtimes with persistent sessions keep the Worker process open between attempts; others fall back to one-shot re-spawn per attempt (same cap/report behavior).
        var agentRuntime = _agentRuntime ?? new PiProcessService();
        context.AgentRuntime = agentRuntime;

        if (agentRuntime is IPersistentAgentRuntime persistentSession)   // R3/R5 on a live session: process stays open, reviewer reports fed back as turns.
            await RunPersistentWorkerCycleAsync(context, workerDef, reviewerDef, maxRetries, workerBasePrompt, cancellationToken);
        else    // one-shot re-spawn per attempt for runtimes without sessions (R5.1 legacy path).
            await RunOneShotWorkerCycleAsync(context, workerDef, reviewerDef, maxRetries, workerBasePrompt, cancellationToken);
    }

    // Project doom-loop settings as detector configuration (Phase 18): legacy projects without a saved row fall back to the defaults (enabled), mirroring the settings UI's fallback.
    private static (bool Enabled, DoomLoopOptions Options) ResolveDoomSettings(ProjectModel project)
    {
        var s = project.DoomLoopSettings;
        return (s?.Enabled ?? true, s?.ToOptions() ?? new DoomLoopOptions());
    }
    // R3/R5 on one open pi session: the process survives between attempts, and rework rounds receive the Reviewer's report as a turn (the original prompt stays in session history). The reviewer still runs fresh per pass through the one-shot path, which closes after each run.
    private async Task RunPersistentWorkerCycleAsync(
        WorkflowContext context,
        WorkflowStepDefinitionModel workerDef,
        WorkflowStepDefinitionModel reviewerDef,
        int maxRetries, string workerBasePrompt, CancellationToken cancellationToken)
    {
        var persistent = _agentRuntime is IPersistentAgentRuntime r ? r : new PiProcessService();   // dispatch already chose this branch; resolve here so the signature stays honest.

        // Doom-loop protection for this worker step (tickets #14/#15/#16): one detector per step execution, fed by every progress event on the EXISTING pipeline (no second reader). On Critical the watchdog aborts the in-flight turn in-place and recovers in the SAME session up to the intervention budget, then fails exhausted. Only milestone events reach the UI — per-score updates stay out of the log stream.
        var (doomEnabled, doomOptions) = ResolveDoomSettings(context.Project);
        int maxInterventions = Math.Max(0, context.Project.DoomLoopSettings?.MaximumAutomaticInterventions ?? 2);   // 0 = detect-and-report only, no recovery.
        var doomDetector = new DoomLoopDetector(doomOptions);
        var recoveryBuilder = new DoomLoopRecoveryPromptBuilder();
        int interventionsUsed = 0;
        TaskCompletionSource<DoomLoopAnalysis> criticalTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        EventHandler<AgentProgressEventModel> progressHandler = (sender, e) =>
        {
            _progressService.Report(context, e);
            if (!doomEnabled) return;   // detection fully off — events still stream to the UI, nothing is scored.
            var analysis = doomDetector.Update(e);   // fold this event into the per-step detector — same pipeline the UI streams from.
            if (analysis.State == DoomLoopState.Critical)
                criticalTcs.TrySetResult(analysis);   // signal the watchdog for the in-flight turn (idempotent; only the first Critical matters).
        };

        // Raw stream capture engages only for a real pi process — an injected fake runtime carries no frames, so nothing persists from it. (ponytail: concrete-type check keeps IPersistentAgentRuntime stable.)
        var rawTurnsRuntime = persistent as PiProcessService;

        var sessionRequest = BuildExecutionRequest(context, workerDef, "");   // first turn's request shape — the model comes from here so both paths share one resolution site.
        var session = await persistent.OpenSession(sessionRequest, cancellationToken);
        try
        {
            string? reviewResponse = null;    // last reviewer verdict -> next turn's message (R5).

            for (int attempt = 0;; attempt++)
            {
                var turnMessage = reviewResponse is null ? workerBasePrompt : BuildReworkTurn(reviewResponse);   // first round: original prompt. Rework rounds carry just the report — prior context lives in session.
                _progressService.Report(
                    context, $"Worker run {attempt + 1}", WorkflowStage.Coding,
                    attempt == 0 ? WorkflowEventType.Started : WorkflowEventType.Log);

                var turnCapture = new AgentStreamCapture();   // fresh per-turn buffer — windows can't leak into each other by construction.
                EventHandler<AgentStreamFrameModel>? rawTurnHandler = null;
                if (rawTurnsRuntime is not null)
                {
                    rawTurnHandler = (_, f) => turnCapture.Record(f.FrameType, f.RawLine);
                    rawTurnsRuntime.RawFrames += rawTurnHandler;
                }

                persistent.Progress += progressHandler;   // session events only during this turn's window — same per-step scope as the one-shot path.

                // Hoisted-init: a throwing/cancelled turn still gets persisted below with whatever frames arrived (null = none).
                AgentExecutionResultModel? result = null;
                if (_control != null) _control.SetActiveSession(context.Project.Id, session);   // steering target for this turn's window only.
                try
                {
                    // Guarded turn: run the prompt, but abort in-place if the detector trips Critical mid-turn. Recovery prompts loop back through the SAME guarded path in the SAME session (tickets #15/#16).
                    string currentMessage = turnMessage;
                    bool recovered = false;   // an intervention happened in this guarded sequence — "Recovery successful" is only meaningful after one.
                    while (true)
                    {
                        criticalTcs = new TaskCompletionSource<DoomLoopAnalysis>(TaskCreationOptions.RunContinuationsAsynchronously);   // fresh signal per guarded turn.
                        var turnTask = session.SendPrompt(currentMessage, cancellationToken);
                        var winner = await Task.WhenAny(turnTask, criticalTcs.Task);
                        if (winner == criticalTcs.Task && !turnTask.IsCompleted)
                            await session.AbortAsync(cancellationToken);   // stop the in-flight loop; the abort ack guarantees pi is idle before the recovery prompt goes out.
                        result = await turnTask;

                        if (!result.Aborted)
                        {
                            if (recovered && result.Success)
                                _progressService.Report(context, "Recovery successful", WorkflowStage.Coding, WorkflowEventType.Log);   // milestone: the post-intervention turn finished without re-tripping.
                            break;   // normal completion or a non-abort failure — exit the recovery loop and let the existing gates handle it.
                        }

                        if (interventionsUsed >= maxInterventions)
                        {
                            _progressService.Report(context, "Automatic recovery exhausted", WorkflowStage.Coding, WorkflowEventType.Error);   // milestone: the intervention budget is spent.
                            _progressService.Report(context, "Workflow attempt stopped", WorkflowStage.Coding, WorkflowEventType.Error);   // milestone: the attempt now fails through the existing path below.
                            throw new DoomLoopExhaustedException(doomDetector.Current);   // ticket #16: StopReason=doom-loop-exhausted, via the existing failure path.
                        }

                        var evidence = doomDetector.Current;   // capture the fired signals BEFORE resetting so the prompt carries what actually tripped the loop.
                        interventionsUsed++;
                        recovered = true;
                        _progressService.Report(context, interventionsUsed == 1
                            ? $"Possible repetitive behavior detected (score {evidence.Score})"
                            : $"Possible repetitive behavior detected again (score {evidence.Score})", WorkflowStage.Coding, WorkflowEventType.Error);   // milestone — the full signal breakdown stays in the failure log, not the stream.
                        _progressService.Report(context, $"Attempting automatic recovery ({interventionsUsed}/{maxInterventions})", WorkflowStage.Coding, WorkflowEventType.Log);   // milestone: budget spend is visible in the UI.
                        doomDetector.Reset();   // the aborted loop's evidence is stale (we acted on it) — start fresh so a NEW loop re-trips from zero.
                        currentMessage = recoveryBuilder.Build(evidence, interventionsUsed);   // standard (1st) or stronger (2nd) redirect.
                    }
                }
                finally
                {
                    if (_control != null) _control.ClearActiveSession(context.Project.Id);   // no live turn once SendPrompt returns (success or not).

                    if (rawTurnsRuntime is not null && rawTurnHandler is not null)
                        rawTurnsRuntime.RawFrames -= rawTurnHandler;

                    persistent.Progress -= progressHandler;   // same per-step scope as the one-shot path.

                    // Persist this turn even when it failed or died mid-run — its partial frames are exactly the audit history that matters most. Best-effort inside: never mask this turn's real outcome (mirrors the run-end status-write guard).
                    if (rawTurnsRuntime is not null)
                        await SaveAgentStreamBestEffortAsync(context, workerDef, sessionRequest.Model, attempt, turnMessage, result, turnCapture.Frames);
                }
                if (!result.Success)                  // process died / pi rejected the prompt — same gate as the one-shot path; message carries branch + stderr tail.
                   throw new Exception($"Agent step \"{workerDef.Name}\" process failed. {result.RawOutput} [{string.Join(" ", result.Warnings)}]");

                RecordStepOutput(context, workerDef, result.RawOutput);   // history + WorkerOutput variable.

                if (context.Project.EnableGit)        // R4 — commit before review so {{CommitSha}} reflects this attempt's work
                    await _gitWorkflowService.CommitChangesAsync(
                        context, $"Implementation of issue '{context.Issue!.Title}'", cancellationToken);

                var reviewOutput = await ExecuteAgentStepAsync(   // R5 — fresh process per pass (closes after run)
                    context, reviewerDef, await BuildPromptAsync(context, reviewerDef), cancellationToken);

                if (string.IsNullOrWhiteSpace(reviewOutput))   // empty text is not a verdict — never auto-approve/merge on missing reviewer output (R5)
                    throw new Exception($"Agent step \"{reviewerDef.Name}\" returned no result.");

                if (!reviewOutput.Contains("REJECTED"))          // single source of truth for rejection (R5)
                    break;   // approved → documentation + merge below

                _logger.Log(
                    context,
                    WorkflowStage.None,
                    $"Reviewer rejected the implementation after worker run {attempt + 1}. Feeding report back into the open Worker session.",
                    WorkflowEventType.Error, true);
                if (attempt >= maxRetries)   // R5.1 retry cap reached → issue fails instead of documentation/merge
                    throw new Exception($"Issue was still REJECTED by the Reviewer after {maxRetries} retries.");

                reviewResponse = reviewOutput;    // fed into the live session next round — not appended to a fresh prompt text.
            }
        }
        finally
        {
            await session.DisposeAsync();   // process closes on approve / cap throw / any error — open only across attempts of one issue.
        }
    }

    // Rework turn fed into the open session after a REJECTED verdict (R5) — carries just the reviewer report, not the whole original prompt again.
    private static string BuildReworkTurn(string reviewResponse) =>
        "The Reviewer REJECTED your implementation and returned this report:\n\n" + reviewResponse + "\n\nAddress every blocking issue in that report, re-verify against the original instructions already in context, then output your final status and summary again per OUTPUT CONTRACT.";

    // One-shot fallback: same cap/report behavior as the session path, but each attempt re-spawns a fresh process (prompt carries prior verdicts appended).
    private async Task RunOneShotWorkerCycleAsync(
        WorkflowContext context,
        WorkflowStepDefinitionModel workerDef,
        WorkflowStepDefinitionModel reviewerDef,
        int maxRetries, string workerBasePrompt, CancellationToken cancellationToken)
    {
        string? reviewFeedback = null;    // reviewer response appended to the worker's retry prompts (R5.1)

        for (int attempt = 0;; attempt++)
        {
            var workerPrompt = reviewFeedback is null ? workerBasePrompt : $"{workerBasePrompt}\n\n{reviewFeedback}";   // R5.1 original prompt + reviewer response appended
            _progressService.Report(
                context, $"Worker run {attempt + 1}", WorkflowStage.Coding,
                attempt == 0 ? WorkflowEventType.Started : WorkflowEventType.Log);

            await ExecuteAgentStepAsync(context, workerDef, workerPrompt, cancellationToken, attemptNumber: attempt);   // R3 / retry with reviewer response appended (R5.1) — stream rows keep their round index.

            if (context.Project.EnableGit)
                await _gitWorkflowService.CommitChangesAsync(    // R4 → {{BaseCommitSha}} + CommitSha in context for the review below
                    context, $"Implementation of issue '{context.Issue!.Title}'", cancellationToken);

            var reviewOutput = await ExecuteAgentStepAsync(   // R5 — prompt carries this round's {{BaseCommitSha}}/{{CommitSha}}
                context, reviewerDef, await BuildPromptAsync(context, reviewerDef), cancellationToken);

            if (string.IsNullOrWhiteSpace(reviewOutput))   // empty text is not a verdict — never auto-approve/merge on missing reviewer output (R5)
                throw new Exception($"Agent step \"{reviewerDef.Name}\" returned no result.");

            if (!reviewOutput.Contains("REJECTED"))          // single source of truth for rejection (R5)
                break;   // approved → documentation + merge below

            _logger.Log(
                context,
                WorkflowStage.None,
                $"Reviewer rejected the implementation after worker run {attempt + 1}. Re-running Worker with reviewer response.",
                WorkflowEventType.Error, true);
            if (attempt >= maxRetries)   // R5.1 retry cap reached → issue fails instead of documentation/merge
                throw new Exception($"Issue was still REJECTED by the Reviewer after {maxRetries} retries.");

            reviewFeedback = reviewOutput;
        }
    }

    // One shared request shape so one-shot steps and session turns can't drift apart (model/working-dir resolution + null-model guard included).
    private AgentExecutionRequestModel BuildExecutionRequest(WorkflowContext context, WorkflowStepDefinitionModel stepDef, string fullPrompt)
    {
        var agentType = stepDef.Role switch
        {
            PromptRole.Planner => AgentType.Planner,
            PromptRole.Worker => AgentType.Worker,
            PromptRole.Reviewer => AgentType.Reviewer,
            PromptRole.Documenter => AgentType.Documentation,
            _ => AgentType.Planner // Default fallback
        };

        var request = new AgentExecutionRequestModel
        {
            FullPrompt = fullPrompt,
            IssueModel = context.Issue,
            AgentType = agentType,
            Model = string.IsNullOrEmpty(stepDef.ModelName) ? context.Project.DefaultModelName : stepDef.ModelName,
            WorkingDirectory = context.Project?.ProjectFolder ?? "" // Ensure the process runs in the project folder
        };

        if (string.IsNullOrEmpty(request.Model))
            throw new Exception("No model specified for agent!");

        return request;
    }

    // Plain-text output recording shared by one-shot steps and session turns: history entry + OutputVariable update.
    private void RecordStepOutput(WorkflowContext context, WorkflowStepDefinitionModel stepDef, string rawOutput)
    {
        context.RecordHistory(
            WorkflowStage.None,
            $"Agent Step: {stepDef.Name}",
            WorkflowEventType.Log,
            true,
            rawOutput
        );

        if (!string.IsNullOrEmpty(stepDef.OutputVariable))
        {
            context.Set(stepDef.OutputVariable, rawOutput);
            _logger.Log(
                context,
                WorkflowStage.None,
                $"Variable \"{stepDef.OutputVariable}\" updated.",
                WorkflowEventType.Log,
                true,
                rawOutput
            );
        }
    }

    /// <summary>Persists one prompt send — header + every raw frame in wire order. Short-lived context, single save.</summary>
    private async Task SaveAgentStreamBestEffortAsync(
        WorkflowContext context,
        WorkflowStepDefinitionModel stepDef,
        string modelName,
        int attemptNumber,
        string promptText,
        AgentExecutionResultModel? result,
        IReadOnlyList<(string FrameType, string RawLine)> frames)
    {
        try
        {
            using var db = await _dbFactory.CreateDbContextAsync();

            // Crash-replay value: the stderr tail that would otherwise live only inside an exception message. NULL for clean sends / no-result turns.
            string? stdErrTail = result is null || result.Warnings.Count == 0 ? null : string.Join(Environment.NewLine, result.Warnings);

            var stream = new AgentStreamEntity
            {
                Id = Guid.NewGuid(),
                ProjectId = context.Project.Id,
                WorkflowRunId = context.WorkflowRunId,
                StepDefinitionId = stepDef.Id,
                PromptText = promptText,
                ModelName = modelName,
                AttemptNumber = attemptNumber,
                Success = result?.Success ?? false,   // no result at all (cancel/throw before the send returned) records as not-successful.
                StdErrTail = stdErrTail,
            };

            int sequenceNo = 0;   // dense from 0 — wire order is authoritative for what arrived and in what order.
            foreach (var frame in frames)
                db.AgentStreamFrames.Add(new AgentStreamFrameEntity
                {
                    Id = Guid.NewGuid(),
                    AgentStreamId = stream.Id,
                    SequenceNo = sequenceNo++,
                    FrameType = frame.FrameType,
                    PayloadJson = frame.RawLine,
                });

            db.AgentStreams.Add(stream);
            await db.SaveChangesAsync();
        }
        catch   // Best-effort by design: stream persistence must never mask the real outcome of a step (mirrors the run-end status-write guard).
        {
        }
    }


    private WorkflowStepDefinitionModel RequireEnabledStep(PromptRole role) =>
        StepDefinitions.FirstOrDefault(s => s.Enabled && s.Role == role)
            ?? throw new Exception($"The workflow is missing an enabled {role} step.");
}