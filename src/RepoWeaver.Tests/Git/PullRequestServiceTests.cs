using System.Net;
using Moq;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests.Git;

public class PullRequestServiceTests
{
    /// <summary>Replays queued responses in order and records every request for assertion.</summary>
    private sealed class QueuedHandler : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new();

        public List<HttpRequestMessage> Requests { get; } = new();

        public void Enqueue(HttpStatusCode code, string json) =>
            _responses.Enqueue(new HttpResponseMessage(code) { Content = new StringContent(json) });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(_responses.Dequeue());
        }
    }

    private static (PullRequestService Service, Mock<IRepositoryService> Git, QueuedHandler Handler) NewService(RepositoryProvider provider)
    {
        var handler = new QueuedHandler();
        var factory = new Mock<IHttpClientFactory>();
        factory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(new HttpClient(handler));
        var git = new Mock<IRepositoryService>();
        return (new PullRequestService(factory.Object, git.Object), git, handler);
    }

    private static ProjectModel NewProject(RepositoryProvider provider) => new()
    {
        Name = "P",
        RepositorySettings = new RepositorySettingsModel
        {
            Enabled = true,
            AutoPullRequest = true,
            Provider = provider,
            Owner = "org",
            RepositoryName = "repo",
            RepositoryUrl = "https://gitea.example.com/org/repo.git",
            DefaultBranch = "main",
            AccessToken = "tok",
        },
    };

    [Fact]
    public async Task NoCompletedIssues_NoPushNoHttp()
    {
        var (service, git, handler) = NewService(RepositoryProvider.Gitea);

        var outcome = await service.FinalizeBatchAsync(NewProject(RepositoryProvider.Gitea), "ai/batch-1", Array.Empty<IssueModel>(), CancellationToken.None);

        Assert.False(outcome.Created);
        Assert.False(outcome.Updated);
        git.Verify(g => g.PushAsync(It.IsAny<string>(), It.IsAny<ProjectModel>()), Times.Never);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Gitea_NoOpenPr_CreatesWithIssueListAndClosesLines()
    {
        var (service, git, handler) = NewService(RepositoryProvider.Gitea);
        handler.Enqueue(HttpStatusCode.OK, "[]");   // no open PR for this head branch yet
        handler.Enqueue(HttpStatusCode.Created, "{\"number\": 9, \"html_url\": \"https://gitea.example.com/org/repo/pulls/9\"}");

        var outcome = await service.FinalizeBatchAsync(NewProject(RepositoryProvider.Gitea), "ai/batch-1",
            new[]
            {
                new IssueModel { Title = "Fix login", RemoteIssueId = "42" },
                new IssueModel { Title = "Add logout", RemoteIssueId = "43" },
            }, CancellationToken.None);

        Assert.True(outcome.Created);
        Assert.Equal("https://gitea.example.com/org/repo/pulls/9", outcome.Url);
        git.Verify(g => g.PushAsync("ai/batch-1", It.IsAny<ProjectModel>()), Times.Once);   // branch pushed before the PR references it

        var get = handler.Requests[0];
        Assert.Equal("GET", get.Method.Method);
        Assert.Contains("/api/v1/repos/org/repo/pulls?head=ai%2Fbatch-1&state=open", get.RequestUri!.ToString());
        Assert.Equal("Bearer tok", $"{get.Headers.Authorization!.Scheme} {get.Headers.Authorization.Parameter}");

        var post = handler.Requests[1];
        Assert.Equal("POST", post.Method.Method);
        Assert.EndsWith("/api/v1/repos/org/repo/pulls", post.RequestUri!.ToString());
        var body = await post.Content.ReadAsStringAsync();
        Assert.Contains("\"base\":\"main\"", body);
        Assert.Contains("\"head\":\"ai/batch-1\"", body);
        Assert.Contains("Closes #42", body);   // every issue listed, auto-closed on merge
        Assert.Contains("Closes #43", body);
    }

    [Fact]
    public async Task Gitea_OpenPrExists_UpdatesInsteadOfCreating()
    {
        var (service, _, handler) = NewService(RepositoryProvider.Gitea);
        handler.Enqueue(HttpStatusCode.OK, "[{\"number\": 7, \"html_url\": \"https://gitea.example.com/org/repo/pulls/7\"}]");
        handler.Enqueue(HttpStatusCode.OK, "{}");

        var outcome = await service.FinalizeBatchAsync(NewProject(RepositoryProvider.Gitea), "ai/batch-1",
            new[] { new IssueModel { Title = "Fix login", RemoteIssueId = "42" } }, CancellationToken.None);

        Assert.True(outcome.Updated);
        Assert.False(outcome.Created);
        Assert.Equal("https://gitea.example.com/org/repo/pulls/7", outcome.Url);
        Assert.Equal("PATCH", handler.Requests[1].Method.Method);   // refresh the existing PR's issue list — no duplicate
        Assert.EndsWith("/api/v1/repos/org/repo/pulls/7", handler.Requests[1].RequestUri!.ToString());
    }

    [Fact]
    public async Task UnsupportedProvider_ThrowsWithHint()
    {
        var (service, _, _) = NewService(RepositoryProvider.Bitbucket);

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            service.FinalizeBatchAsync(NewProject(RepositoryProvider.Bitbucket), "ai/batch-1",
                new[] { new IssueModel { Title = "x" } }, CancellationToken.None));
    }
}
