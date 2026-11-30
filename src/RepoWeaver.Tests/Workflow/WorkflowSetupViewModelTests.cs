using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.ViewModels;
using Xunit;

namespace RepoWeaver.Tests;

public class WorkflowSetupViewModelTests
{
    private static (WorkflowSetupViewModel vm, Mock<IPromptService> prompts) BuildVm()
    {
        var prompts = new Mock<IPromptService>(MockBehavior.Loose);
        prompts.Setup(p => p.SaveStepAsync(It.IsAny<WorkflowStepDefinitionModel>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        prompts.Setup(p => p.SaveWorkflowAsync(It.IsAny<WorkflowDefinitionModel>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var vm = new WorkflowSetupViewModel(Mock.Of<IProjectSessionService>(), prompts.Object);
        return (vm, prompts);
    }

    private static WorkflowStepDefinitionModel Step(string name) => new() { Name = name };

    // Disable → re-enable must restore the original slot, not append at the end.
    [Fact]
    public async Task ToggleStepEnabled_ReEnable_RestoresOriginalPosition()
    {
        var (vm, _) = BuildVm();
        var a = Step("A"); a.Order = 1;
        var b = Step("B"); b.Order = 2;
        var c = Step("C"); c.Order = 3;
        vm.ActiveSteps.Add(a); vm.ActiveSteps.Add(b); vm.ActiveSteps.Add(c);
        vm.SelectedStep = b;

        await vm.ToggleStepEnabledCommand.ExecuteAsync(null);   // disable B
        Assert.Single(vm.DisabledSteps, s => ReferenceEquals(s, b));
        Assert.Equal(2, vm.ActiveSteps.Count);

        await vm.ToggleStepEnabledCommand.ExecuteAsync(null);   // re-enable B
        Assert.Equal(new[] { a, b, c }, vm.ActiveSteps.Select(s => (object)s).ToArray());
        Assert.Equal(new[] { 1, 2, 3 }, vm.ActiveSteps.Select(s => s.Order).ToArray());
    }

    // Moving must not drop the selection.
    [Fact]
    public void MoveStepUp_PreservesSelection_AndSwaps()
    {
        var (vm, _) = BuildVm();
        var a = Step("A"); var b = Step("B"); var c = Step("C");
        vm.ActiveSteps.Add(a); vm.ActiveSteps.Add(b); vm.ActiveSteps.Add(c);
        vm.SelectedStep = b;

        vm.MoveStepUpCommand.Execute(null);

        Assert.True(ReferenceEquals(vm.SelectedStep, b));
        Assert.Equal(new[] { b, a, c }, vm.ActiveSteps.Select(s => (object)s).ToArray());
    }

    // Save Workflow must persist the renumbered orders of every step.
    [Fact]
    public async Task SaveWorkflow_PersistsRenumberedOrdersForAllSteps()
    {
        var saved = new List<(WorkflowStepDefinitionModel step, int order)>();
        var prompts = new Mock<IPromptService>(MockBehavior.Loose);
        prompts.Setup(p => p.SaveStepAsync(It.IsAny<WorkflowStepDefinitionModel>(), It.IsAny<CancellationToken>()))
            .Callback<WorkflowStepDefinitionModel, CancellationToken>((s, _) => saved.Add((s, s.Order)))
            .Returns(Task.CompletedTask);
        prompts.Setup(p => p.SaveWorkflowAsync(It.IsAny<WorkflowDefinitionModel>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        var vm = new WorkflowSetupViewModel(Mock.Of<IProjectSessionService>(), prompts.Object);

        var a = Step("A"); a.Order = 1;
        var b = Step("B"); b.Order = 2;
        vm.ActiveSteps.Add(a); vm.ActiveSteps.Add(b);
        vm.Steps.Add(a); vm.Steps.Add(b);          // Save Workflow iterates Steps.
        vm.SelectedWorkflow = new WorkflowDefinitionModel { Name = "W" };

        vm.SelectedStep = b;
        vm.MoveStepUpCommand.Execute(null);      // [B(1), A(2)]
        await vm.SaveWorkflowCommand.ExecuteAsync(null);

        Assert.Contains((b, 1), saved);
        Assert.Contains((a, 2), saved);
    }

    // "Save Step" must copy the editor's condition text onto the step model (the service then writes it to the entity).
    [Fact]
    public async Task SaveStep_DerivesConditionFromSelectedRequiredStep()
    {
        var prompts = new Mock<IPromptService>(MockBehavior.Loose);
        WorkflowStepDefinitionModel? savedStep = null;
        prompts.Setup(p => p.SaveStepAsync(It.IsAny<WorkflowStepDefinitionModel>(), It.IsAny<CancellationToken>()))
            .Callback<WorkflowStepDefinitionModel, CancellationToken>((s, _) => savedStep = s)
            .Returns(Task.CompletedTask);
        var vm = new WorkflowSetupViewModel(Mock.Of<IProjectSessionService>(), prompts.Object);

        vm.ActiveSteps.Add(Step("Planner"));   // dropdown candidate — auto-registered as PlannerOutput.
        var b = Step("B");                    // a gate persisted earlier...
        b.Condition = "{PlannerOutput}";
        vm.SelectedStep = b;                 // ...resolves to its step's row automatically on load.

        Assert.Equal("Planner", vm.SelectedRequiredStepName);
        vm.StepRequiredString = "MARKER-TEXT";

        await vm.SaveStepCommand.ExecuteAsync(null);   // save rewrites it as '<Name>Output' with brackets.

        Assert.Equal("{PlannerOutput}", savedStep!.Condition);
        Assert.Equal("MARKER-TEXT", savedStep.RequiredString);

        vm.SelectedRequiredStepName = "";                // blank row -> always run, cleared on save.
        await vm.SaveStepCommand.ExecuteAsync(null);
        Assert.Null(savedStep.Condition);
    }
}
