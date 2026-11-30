using System.Collections.ObjectModel;
using System.Linq;
using Moq;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.ViewModels;
using Xunit;

namespace RepoWeaver.Tests;

public class IssuesViewModelTests
{
    private static IssuesViewModel CreateVm()
    {
        var session = new Mock<IProjectSessionService>();
        var issues = new Mock<IIssueService>();
        var workflow = new Mock<IWorkflowService>();
        var storage = new Mock<IStorageService>();
        return new IssuesViewModel(session.Object, issues.Object, workflow.Object, Mock.Of<IPullRequestService>(), storage.Object, Mock.Of<IWorkflowSessionTracker>(), Mock.Of<IOpenAiChatService>());
    }

    private static IssueModel NewIssue(string title) => new() { Title = title };

    [Fact]
    public void MoveIssueUp_RenumberOrders()
    {
        var vm = CreateVm();
        var a = NewIssue("A");
        var b = NewIssue("B");
        var c = NewIssue("C");
        vm.Issues = new ObservableCollection<IssueModel> { a, b, c };
        vm.SelectedIssue = b;

        vm.MoveIssueUpCommand.Execute(null);

        Assert.Equal(new[] { b, a, c }, vm.Issues.ToList());
        Assert.Equal(new[] { 1, 2, 3 }, vm.Issues.Select(i => i.Order).ToArray());
    }

    [Fact]
    public void MoveIssueDown_RenumberOrders()
    {
        var vm = CreateVm();
        var a = NewIssue("A");
        var b = NewIssue("B");
        var c = NewIssue("C");
        vm.Issues = new ObservableCollection<IssueModel> { a, b, c };
        vm.SelectedIssue = a;

        vm.MoveIssueDownCommand.Execute(null);

        Assert.Equal(new[] { b, a, c }, vm.Issues.ToList());
        Assert.Equal(new[] { 1, 2, 3 }, vm.Issues.Select(i => i.Order).ToArray());
    }

    [Fact]
    public void RemoveIssue_RenumberRemaining()
    {
        var vm = CreateVm();
        var a = NewIssue("A");
        var b = NewIssue("B");
        var c = NewIssue("C");
        vm.Issues = new ObservableCollection<IssueModel> { a, b, c };
        vm.SelectedIssue = b;

        vm.RemoveIssueCommand.Execute(null);

        Assert.Equal(new[] { a, c }, vm.Issues.ToList());
        Assert.Equal(new[] { 1, 2 }, vm.Issues.Select(i => i.Order).ToArray());
    }

    [Fact]
    public void RemoveIssue_WithParameter_RemovesClickedIssue_NotSelectedOne()
    {
        // The ✕ button passes its own issue via CommandParameter; SelectedIssue is null because
        // a Button swallows the pointer press, so the row was never selected by the click.
        var vm = CreateVm();
        var a = NewIssue("A");
        var b = NewIssue("B");
        var c = NewIssue("C");
        vm.Issues = new ObservableCollection<IssueModel> { a, b, c };
        vm.SelectedIssue = null;

        vm.RemoveIssueCommand.Execute(b);

        Assert.Equal(new[] { a, c }, vm.Issues.ToList());
        Assert.Null(vm.SelectedIssue);
    }
}
