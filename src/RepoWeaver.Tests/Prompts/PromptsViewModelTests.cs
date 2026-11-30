using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Moq;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;
using RepoWeaver.ViewModels;
using Xunit;

namespace RepoWeaver.Tests;

public class PromptsViewModelTests
{
    private static MarkdownEditorViewModel BuildEditorVm() => new(
        Mock.Of<IPromptVariableService>(), Mock.Of<IPromptService>(), Mock.Of<IPromptParserService>());

    // Bug #2: selecting a step must load the template content fresh from DB, not trust the in-memory
    // step model (a snapshot that goes stale after Save). Without GetTemplateContentAsync this fails.
    [Fact]
    public async Task SelectStep_LoadsCurrentDbContent_NotStaleModelValue()
    {
        var templateId = Guid.NewGuid();
        var step = new WorkflowStepDefinitionModel { PromptTemplateId = templateId, PromptContent = "STALE" };

        var prompts = new Mock<IPromptService>();
        prompts.Setup(p => p.GetTemplateContentAsync(templateId)).Returns(Task.FromResult((string?)"FRESH"));

        var editor = BuildEditorVm();
        var vm = new PromptsViewModel(Mock.Of<IProjectSessionService>(), prompts.Object, editor);

        vm.SelectStepCommand.Execute(step);

        Assert.Equal("FRESH", editor.Text);
        Assert.True(editor.IsTemplateMode);
    }

    // Bug #1: changing the selected workflow must reload that workflow's steps (same refresh path as
    // WorkflowSetupViewModel). Without OnSelectedWorkflowChanged, switching workflows leaves Steps stale.
    [Fact]
    public async Task SelectingAnotherWorkflow_ReloadsStepsForIt()
    {
        var stepA = new Models.WorkflowStepDefinitionModel { Name = "a" };
        var stepB = new Models.WorkflowStepDefinitionModel { Name = "b" };
        var workflowA = new WorkflowDefinitionModel { Name = "A" };
        var workflowB = new WorkflowDefinitionModel { Name = "B" };

        var prompts = new Mock<IPromptService>();
        prompts.Setup(p => p.GetStepsForWorkflowAsync(workflowA.Id))
            .Returns(Task.FromResult(new List<Models.WorkflowStepDefinitionModel> { stepA }));
        prompts.Setup(p => p.GetStepsForWorkflowAsync(workflowB.Id))
            .Returns(Task.FromResult(new List<Models.WorkflowStepDefinitionModel> { stepB }));

        var editor = BuildEditorVm();
        var vm = new PromptsViewModel(Mock.Of<IProjectSessionService>(), prompts.Object, editor);
        vm.Workflows = new ObservableCollection<WorkflowDefinitionModel> { workflowA, workflowB };

        await SelectUntilAsync(vm, async () =>
        {
            vm.SelectedWorkflow = workflowA;   // setter fires OnSelectedWorkflowChanged -> LoadStepsAsync.
            return vm.Steps.Count == 1 && ReferenceEquals(vm.Steps[0], stepA);
        });

        Assert.True(ReferenceEquals(vm.SelectedStep, null));   // stale selection from a previous workflow is dropped on switch.

        await SelectUntilAsync(vm, async () =>
        {
            vm.SelectedWorkflow = workflowB;
            return vm.Steps.Count == 1 && ReferenceEquals(vm.Steps[0], stepB);
        });
    }

    private static async Task SelectUntilAsync(PromptsViewModel vm, Func<Task<bool>> act)
    {
        var deadline = System.Environment.TickCount + 5000;
        while (true)
        {
            if (await act()) return;
            if (System.Environment.TickCount > deadline)
                throw new TimeoutException("expected state did not arrive");
            await Task.Delay(10);
        }
    }
}
