using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using RepoWeaver.Data;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

/// <summary>
/// Opens the session's pull request on the configured provider. Gitea and GitHub share one REST dialect;
/// other providers (GitLab, Bitbucket, Azure DevOps) get a case in FinalizeBatchAsync when needed.
/// </summary>
public sealed class PullRequestService : IPullRequestService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IRepositoryService _gitService;

    public PullRequestService(IHttpClientFactory httpClientFactory, IRepositoryService gitService)
    {
        _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
        _gitService = gitService ?? throw new ArgumentNullException(nameof(gitService));
    }

    public async Task<PullRequestOutcome> FinalizeBatchAsync(
        ProjectModel project, string batchBranch, IReadOnlyList<IssueModel> completedIssues, CancellationToken ct)
    {
        if (completedIssues.Count == 0)
            return new PullRequestOutcome();   // nothing completed → nothing to push or open

        var settings = project.RepositorySettings
            ?? throw new InvalidOperationException("No repository settings configured.");
        if (string.IsNullOrWhiteSpace(settings.Owner) || string.IsNullOrWhiteSpace(settings.RepositoryName))
            throw new InvalidOperationException("Pull requests need the repository owner and name configured.");

        await _gitService.PushAsync(batchBranch, project);   // the PR references this branch — it must exist on origin first

        var (title, body) = BuildTitleAndBody(completedIssues);

        switch (settings.Provider)
        {
            case RepositoryProvider.Gitea:
                return await CreateOrUpdateGiteaOrGitHubAsync(settings, DeriveGiteaBase(settings), "/api/v1", batchBranch, title, body, completedIssues.Count, ct);
            case RepositoryProvider.GitHub:
                return await CreateOrUpdateGiteaOrGitHubAsync(settings, "https://github.com", "", batchBranch, title, body, completedIssues.Count, ct);
            default:
                throw new NotSupportedException($"Pull requests are not supported for provider '{settings.Provider}' — add a case in PullRequestService.");
        }
    }

    // Gitea and GitHub speak the same dialect: POST /repos/{owner}/{repo}/pulls with {base, head, title, body}.
    private async Task<PullRequestOutcome> CreateOrUpdateGiteaOrGitHubAsync(
        RepositorySettingsModel settings, string apiBase, string prefix, string headBranch, string title, string body, int completedCount, CancellationToken ct)
    {
        using var client = _httpClientFactory.CreateClient();
        ApplyAuth(client.DefaultRequestHeaders, settings);

        var repoPath = $"/repos/{settings.Owner.Trim('/')}/{settings.RepositoryName.Trim('/')}";
        var openResponse = await client.GetAsync($"{apiBase}{prefix}{repoPath}/pulls?head={Uri.EscapeDataString(headBranch)}&state=open", ct);
        openResponse.EnsureSuccessStatusCode();
        var existing = (await JsonSerializer.DeserializeAsync<List<PullRequestResponse>>(await openResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct))?.FirstOrDefault();

        if (existing != null)
        {   // an open PR already carries this branch (a prior partial run) — refresh its issue list instead of opening a duplicate
            var update = new HttpRequestMessage(HttpMethod.Patch, $"{apiBase}{prefix}{repoPath}/pulls/{existing.Number}")
            { Content = new StringContent(JsonSerializer.Serialize(new { title, body }), Encoding.UTF8, "application/json") };
            ApplyAuth(update.Headers, settings);
            var updated = await client.SendAsync(update, ct);
            updated.EnsureSuccessStatusCode();
            return new PullRequestOutcome { Updated = true, Url = existing.HtmlUrl, CompletedIssueCount = completedCount };
        }

        var create = new HttpRequestMessage(HttpMethod.Post, $"{apiBase}{prefix}{repoPath}/pulls")
        { Content = new StringContent(JsonSerializer.Serialize(new { @base = settings.DefaultBranch, head = headBranch, title, body }), Encoding.UTF8, "application/json") };
        ApplyAuth(create.Headers, settings);
        var created = await client.SendAsync(create, ct);
        created.EnsureSuccessStatusCode();
        var pr = await JsonSerializer.DeserializeAsync<PullRequestResponse>(await created.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return new PullRequestOutcome { Created = true, Url = pr?.HtmlUrl, CompletedIssueCount = completedCount };
    }

    // Token wins over basic, anonymous when neither is set — same precedence as the git credential provider.
    private static void ApplyAuth(HttpRequestHeaders headers, RepositorySettingsModel settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.AccessToken))
            headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.AccessToken);
        else if (!string.IsNullOrWhiteSpace(settings.Username) && !string.IsNullOrWhiteSpace(settings.Password))
            headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{settings.Username}:{settings.Password}")));
    }

    // shortcut: the API base is derived from the clone URL — add an explicit base-URL setting if a Gitea instance serves its API on a different host than its git remote.
    private static string DeriveGiteaBase(RepositorySettingsModel settings)
    {
        var url = settings.RepositoryUrl.Trim();
        if (url.StartsWith("git@", StringComparison.Ordinal))   // git@host:owner/repo.git → https://host
            return "https://" + url[4..url.IndexOf(':')];
        var uri = new Uri(url);
        return $"{uri.Scheme}://{uri.Authority}";
    }

    // Every PR lists the issues it carries; the "Closes #N" lines auto-close them on merge (Gitea/GitHub).
    private static (string Title, string Body) BuildTitleAndBody(IReadOnlyList<IssueModel> completedIssues)
    {
        var lines = completedIssues.Select(i => string.IsNullOrWhiteSpace(i.RemoteIssueId)
            ? $"- {i.Title}"
            : $"- {i.Title} — Closes #{i.RemoteIssueId}");
        var body = "Created by RepoWeaver.\n\nIssues in this pull request:\n" + string.Join("\n", lines);
        var title = completedIssues.Count == 1
            ? completedIssues[0].Title
            : $"{completedIssues[0].Title} (+{completedIssues.Count - 1} more)";
        return (title, body);
    }
}
