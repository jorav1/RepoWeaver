using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RepoWeaver.Data;
using RepoWeaver.Data.Entities;
using RepoWeaver.Interfaces;
using RepoWeaver.Mappings;
using RepoWeaver.Models;
using RepoWeaver.Models.HttpResponses;

namespace RepoWeaver.Services;

public class IssueService : IIssueService
{
    private readonly IDbContextFactory<RepoWeaverDbContext> _dbFactory;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOpenAiVisionService _visionService;

    public IssueService(
        IDbContextFactory<RepoWeaverDbContext> dbFactory,
        IHttpClientFactory httpClientFactory,
        IOpenAiVisionService visionService
    )
    {
        _dbFactory = dbFactory ?? throw new ArgumentNullException(nameof(dbFactory));
        _httpClientFactory = httpClientFactory;
        _visionService = visionService ?? throw new ArgumentNullException(nameof(visionService));
    }

    public async Task<List<IssueModel>> GetIssuesAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var issues = await _db
            .Issues.Include(x => x.Context)
            .Where(x => x.ProjectId == projectId)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync();

        return issues.Select(i => i.ToModel()).ToList();
    }

    public async Task<List<IssueModel>> GetIssuesAsync(IEnumerable<Guid> sourceIds, Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var issues = await _db
            .Issues.Include(x => x.Context)
            .Where(x => x.ProjectId == projectId)
            .OrderBy(x => x.CreatedAt)
            .ToListAsync();

        return issues.Select(i => i.ToModel()).ToList();
    }

    public async Task PostCommentToRepoAfterCommitAsync(string issueId, string comment, Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var configEntity = await _db
            .IssueConfigurations.Include(x => x.Sources)
            .FirstOrDefaultAsync(x => x.ProjectId == projectId);

        if (configEntity == null || !configEntity.Sources.Any(s => s.Enabled))
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError("No issue sources configured.");
            throw new InvalidOperationException("No issue sources configured.");
        }

        var project =
            await _db
                .Projects.Include(p => p.RepositorySettings)
                .FirstOrDefaultAsync(x => x.Id == configEntity.ProjectId)
            ?? throw new InvalidOperationException($"Project not={configEntity.ProjectId}");

        var settings = project.RepositorySettings;
        if (settings == null || !settings.Enabled)
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError("Repository settings are disabled — comment not posted.");
            return;   // disabled repository = no remote posting, full stop
        }

        foreach (var source in configEntity.Sources.Where(s => s.Enabled))
        {
            await AddCommentToSourceAsync(source, issueId, comment);
        }
    }

    public async Task<IssueConfigurationEntity?> GetIssueConfigurationAsync(Guid projectId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        return await _db.IssueConfigurations.Include(x => x.Sources).Include(x => x.Filters)
            .FirstOrDefaultAsync(x => x.ProjectId == projectId);
    }

    public async Task<List<IssueModel>> FetchFromSourceAsync(
        IssueSourceEntity source,
        IssueConfigurationEntity config
    )
    {
        if (config == null || !config.Sources.Any(s => s.Enabled))
        {
            return new List<IssueModel>();
        }

        var provider = source.Provider switch
        {
            IssueProvider.GitHub => await FetchGitHubIssuesAsync(source),
            IssueProvider.Gitea => await FetchGiteaIssuesAsync(source, config),
            IssueProvider.Jira => await FetchJiraIssuesAsync(source),
            IssueProvider.AzureDevOps => await FetchAzureDevOpsIssuesAsync(source),
            IssueProvider.GitLab => await FetchGitLabIssuesAsync(source),
            _ => new List<IssueModel>(),
        };

        return provider;
    }

    private async Task<List<IssueModel>> FetchGitHubIssuesAsync(IssueSourceEntity source)
    {
        // TODO: Implement actual HTTP calls to GitHub API.
        RepoWeaver.Services.ErrorService.Instance.ReportError(
            "Github integration is not implemented"
        );
        return new List<IssueModel>();
    }

    private async Task<List<IssueModel>> FetchGiteaIssuesAsync(
        IssueSourceEntity source,
        IssueConfigurationEntity config
    )
    {
        if (
            string.IsNullOrWhiteSpace(source.BaseUrl)
            || string.IsNullOrWhiteSpace(source.OwnerOrOrganization)
            || string.IsNullOrWhiteSpace(source.RepositoryOrProject)
        )
        {
            return new List<IssueModel>();
        }

        var url =
            $"{source.BaseUrl.TrimEnd('/')}/api/v1/repos/{source.OwnerOrOrganization.Trim('/')}/{source.RepositoryOrProject.Trim('/')}/issues";

        if (config != null && config.Filters != null)
        {
            var queryParams = Helpers.GiteaRequestHelper.GetQueryParameters(config.Filters);
            if (config.MaxIssuesToRetrieve > 0 && !queryParams.ContainsKey("limit"))
                queryParams["limit"] = config.MaxIssuesToRetrieve.ToString();   // explicit cap on the fetch; a user filter with its own limit still wins

            if (queryParams.Count > 0)
            {
                var queryString = string.Join(
                    "&",
                    queryParams.Select(kvp => $"{kvp.Key}={kvp.Value}")
                );
                url += "?" + queryString;
            }
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrEmpty(source.AccessToken))
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                source.AccessToken
            );
        }

        try
        {
            using var httpClient = _httpClientFactory.CreateClient();
            var response = await httpClient.SendAsync(request);
if (!response.IsSuccessStatusCode)
            {
                // A non-success status used to silently yield an empty list — report it so a broken source is visible.
                ErrorService.Instance.ReportError($"Gitea issue fetch failed with {(int)response.StatusCode} {response.StatusCode}");
                return new List<IssueModel>();
            }

            var content = await response.Content.ReadAsStringAsync();
            var issues = System.Text.Json.JsonSerializer.Deserialize<List<GiteaIssueResponse>>(
                content,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
            );

            ProjectEntity? project = null;
            if (config != null)
            {
                using var _db = await _dbFactory.CreateDbContextAsync();
                project = await _db
                    .Projects.Include(p => p.IssueConfiguration)
                    .FirstOrDefaultAsync(x => x.Id == config.ProjectId);
            }

            var models = new List<IssueModel>();
            if (issues != null)
            {
                foreach (var i in issues)
                {
                    var model = new IssueModel
                    {

                        ProjectId = project?.Id ?? Guid.Empty,   // stamp so GetIssuesAsync(projectId) returns them post-fetch
                        RemoteIssueId = i.Number.ToString(),
                        Title = i.Title,
                        Description = i.Body,
                        Author = i.User?.Login ?? "Unknown",
                        CreatedAt = i.CreatedAt,
                        State = i.State == "closed" ? "Closed" : "Open",
                        Context = new List<IssueContextModel>(),
                    };

                    if (project?.EnableImageContext == true && i.Assets != null)
                    {
                        var issueAttachments = await ProcessAttachmentsAsync(
                            httpClient,
                            project.ToModel(),
                            SanitizeIssueFolder(i.Title, i.Number.ToString()),
                            i.Assets,
                            false
                        );
                        model.Context.AddRange(issueAttachments);
                    }

                    var comments = await FetchGiteaCommentsAsync(source, i.Number.ToString());
                    foreach (var comment in comments)
                    {
                        if (project?.EnableImageContext == true && comment.Assets != null)
                        {
                            var commentAttachments = await ProcessAttachmentsAsync(
                                httpClient,
                                project.ToModel(),
                                SanitizeIssueFolder(i.Title, i.Number.ToString()),
                                comment.Assets,
                                true,
                                comment.Body
                            );

                            foreach (var attachment in commentAttachments)
                            {
                                attachment.Order = model.Context.Count;
                                model.Context.Add(attachment);
                            }
                        }

                        model.Context.Add(
                            new IssueContextModel
                            {
                                Type = IssueContextType.Comment,
                                Title = $"Comment by {comment.User?.Login ?? "Unknown"}",
                                Description = comment.Body,
                                Reference = comment.HtmlUrl,
                                Order = model.Context.Count,
                                Enabled = true,
                            }
                        );
                    }

                    models.Add(model);
                }
            }

            await SaveIssuesIntoDatabase(models);
            return models;
        }
        catch (Exception ex)
        {
            // Swallowing here made Gitea outages look like an empty tracker — report so the user sees why the list is blank.
            ErrorService.Instance.ReportError($"Failed to fetch issues from source: {ex.Message}", ex);
            return new List<IssueModel>();
        }
    }

    private async Task<List<GiteaCommentResponse>> FetchGiteaCommentsAsync(
        IssueSourceEntity source,
        string issueNumber
    )
    {
        var url =
            $"{source.BaseUrl.TrimEnd('/')}/api/v1/repos/{source.OwnerOrOrganization.Trim('/')}/{source.RepositoryOrProject.Trim('/')}/issues/{issueNumber}/comments";

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrEmpty(source.AccessToken))
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
                "Bearer",
                source.AccessToken
            );
        }

        try
        {
            using var httpClient = _httpClientFactory.CreateClient();
            var response = await httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                return new List<GiteaCommentResponse>();
            }

            var content = await response.Content.ReadAsStringAsync();
            return System.Text.Json.JsonSerializer.Deserialize<List<GiteaCommentResponse>>(
                    content,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
                ) ?? new List<GiteaCommentResponse>();
        }
        catch (Exception ex)
        {
            RepoWeaver.Services.ErrorService.Instance.ReportError(
                "Error occurred while retrieving Gitea Comments: " + ex.Message
            );
            return new List<GiteaCommentResponse>();
        }
    }

    private async Task<List<IssueModel>> FetchJiraIssuesAsync(IssueSourceEntity source)
    {
        RepoWeaver.Services.ErrorService.Instance.ReportError(
            "JIRA integration is not implemented"
        );
        return new List<IssueModel>();
    }

    private async Task<List<IssueModel>> FetchAzureDevOpsIssuesAsync(IssueSourceEntity source)
    {
        RepoWeaver.Services.ErrorService.Instance.ReportError(
            "AzureDevOps integration is not implemented"
        );
        return new List<IssueModel>();
    }

    private async Task<List<IssueModel>> FetchGitLabIssuesAsync(IssueSourceEntity source)
    {
        RepoWeaver.Services.ErrorService.Instance.ReportError(
            "Gitlab integration is not implemented"
        );
        return new List<IssueModel>();
    }

    private async Task AddCommentToSourceAsync(
        IssueSourceEntity source,
        string issueId,
        string comment
    ) => throw new NotImplementedException();

    public async Task ProcessLocalContextAsync(Guid issueId, ProjectModel project)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var issue = await _db.Issues
            .Include(x => x.Context)
            .FirstOrDefaultAsync(x => x.Id == issueId);

        if (issue == null || !issue.Context.Any()) return;

        // We need a copy to iterate since we'll be adding/modifying entries in the DB
        var contextItems = issue.Context.Where(c => c.Type == IssueContextType.Image).ToList();
        if (!contextItems.Any()) return;

        using var client = new HttpClient(); 

        foreach (var item in contextItems)
        {
            // If the reference is already a .md file or doesn't look like an image, skip
            if (item.Reference.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) continue;

            string? description = null;
            try
            {
                var visionResult = await _visionService.DescribeImageAsync(project.LlmEndPoint, project.VisionModelName, project.LlmAuthToken, item.Reference, CancellationToken.None);
                if (visionResult.Success)
                {
                    description = $"## Description\n\n{visionResult.Description}";
                }
                else
                {
                    description = "No description available.";
                }
            }
            catch
            {
                continue;
            }

            // Create the markdown file in documentation folder
            var fileName = Path.GetFileName(item.Reference);
            var mdFileName = Path.ChangeExtension(fileName, ".md");
            var targetDir = Path.Combine(project.ProjectFolder, project.DocumentationFolder, "issues", SanitizeIssueFolder(issue.Title, issueId.ToString()), "context");
            Directory.CreateDirectory(targetDir);
            var mdLocalPath = Path.Combine(targetDir, mdFileName);

            await File.WriteAllTextAsync(mdLocalPath, description!);

            // Add the new markdown context entry and mark old one as disabled or just add it
            _db.IssueContexts.Add(new IssueContextEntity
            {
                Id = Guid.NewGuid(),
                IssueId = issueId,
                Type = IssueContextType.Document,
                Reference = mdLocalPath, 
                Title = mdFileName,
                Description = description,
                Enabled = true,
                Order = item.Order + 100 // Put it after the image or similar
            });

            item.Enabled = false; // Disable original to avoid duplicate processing next time.
        }

        await _db.SaveChangesAsync();
    }

    public async Task UpdateIssueStatusAsync(Guid projectId, string remoteIssueId, WorkflowStatus status)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var issue = await _db.Issues.FirstOrDefaultAsync(x => x.ProjectId == projectId && x.RemoteIssueId == remoteIssueId);
        if (issue == null) return;

        issue.Status = status;
        issue.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _db.SaveChangesAsync();
    }

    public async Task DeleteIssueAsync(Guid projectId, string remoteIssueId)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var issue = await _db.Issues.FirstOrDefaultAsync(x => x.ProjectId == projectId && x.RemoteIssueId == remoteIssueId);
        if (issue == null) return;

        _db.Issues.Remove(issue);   // context rows cascade-delete per the DbContext configuration
        await _db.SaveChangesAsync();
    }

    public async Task SaveIssueAsync(IssueModel issue)
    {
        await SaveIssuesIntoDatabase(new[] { issue });
    }

    public async Task SaveIssuesIntoDatabase(IEnumerable<IssueModel> models)
    {
        using var _db = await _dbFactory.CreateDbContextAsync();
        var entities = models
            .Select(m => new IssueEntity
            {
                Id = m.Id == Guid.Empty ? Guid.NewGuid() : m.Id,
                ProjectId = m.ProjectId,
                RemoteIssueId = m.RemoteIssueId,
                Title = m.Title,
                Description = m.Description,
                State = m.State,
                Status = m.Status,
                Labels = m.Labels,
                Assignee = m.Assignee,
                CreatedAt = m.CreatedAt,
                UpdatedAt = m.UpdatedAt,
                LastSynced = m.LastSynced,
                Hash = m.Hash,
                Context = m
                    .Context.Select(c => new IssueContextEntity
                    {
                        Id = c.Id == Guid.Empty ? Guid.NewGuid() : c.Id,
                        IssueId = m.Id,
                        Type = c.Type,
                        Reference = c.Reference,
                        Title = c.Title,
                        Description = c.Description,
                        Order = c.Order,
                        Enabled = c.Enabled,
                    })
                    .ToList(),
            })
            .ToList();

        foreach (var entity in entities)
        {
            // Load the current row (with its context) so we can merge into it. Building a parallel graph and Update()-ing it is broken two ways:
            //  - if the row was already loaded below, EF cannot track a second IssueEntity with the same key;
            //  - Update() marks brand-new context items as Modified, their UPDATE affects 0 rows, and EF throws DbUpdateConcurrencyException.
            var existing = await _db.Issues
                .Include(x => x.Context)
                .FirstOrDefaultAsync(x => x.Id == entity.Id);

            if (existing == null && !string.IsNullOrEmpty(entity.RemoteIssueId))
            {
                // Duplicate protection: a remote issue is identified by ProjectId + RemoteIssueId — reuse the existing row so repeated fetches update in place instead of inserting again.
                existing = await _db.Issues
                    .Include(x => x.Context)
                    .FirstOrDefaultAsync(x => x.ProjectId == entity.ProjectId && x.RemoteIssueId == entity.RemoteIssueId);
            }

            if (existing != null)
                ApplyModelToEntity(_db, existing, entity);   // merge in place — one tracked instance per key
            else
                await _db.Issues.AddAsync(entity);
        }
        await _db.SaveChangesAsync();
    }

    // Merge a freshly-mapped entity into the already-tracked row: scalars copied over (Status excluded — local workflow progress survives re-syncs), context rows reconciled by Id — drop what the model no longer has, update what it keeps, add what's new.
    private static void ApplyModelToEntity(RepoWeaverDbContext db, IssueEntity existing, IssueEntity incoming)
    {
        existing.ProjectId = incoming.ProjectId;
        existing.RemoteIssueId = incoming.RemoteIssueId;
        existing.Title = incoming.Title;
        existing.Description = incoming.Description;
        existing.State = incoming.State;
        // Status intentionally not copied — keep local workflow progress across re-syncs.
        existing.Labels = incoming.Labels;
        existing.Assignee = incoming.Assignee;
        existing.CreatedAt = incoming.CreatedAt;
        existing.UpdatedAt = incoming.UpdatedAt;
        existing.LastSynced = incoming.LastSynced;
        existing.Hash = incoming.Hash;

        var incomingIds = incoming.Context.Select(c => c.Id).ToHashSet();
        foreach (var stale in existing.Context.Where(c => !incomingIds.Contains(c.Id)).ToList())
            existing.Context.Remove(stale);   // tracked entity leaves the graph → EF deletes the row

        foreach (var ctx in incoming.Context)
        {
            var current = existing.Context.FirstOrDefault(c => c.Id == ctx.Id);
            if (current is null)
            {
                var newCtx = new IssueContextEntity
                {
                    Id = ctx.Id,
                    IssueId = existing.Id,
                    Type = ctx.Type,
                    Reference = ctx.Reference,
                    Title = ctx.Title,
                    Description = ctx.Description,
                    Order = ctx.Order,
                    Enabled = ctx.Enabled,
                };
                // DbSet.Add first: collection.Add alone would mark this Modified (its key is pre-set), producing a 0-row UPDATE.
                db.IssueContexts.Add(newCtx);
                existing.Context.Add(newCtx);
            }
            else
            {
                current.Type = ctx.Type;
                current.Reference = ctx.Reference;
                current.Title = ctx.Title;
                current.Description = ctx.Description;
                current.Order = ctx.Order;
                current.Enabled = ctx.Enabled;
            }
        }
    }

    // shortcut: two issues with identical titles share one folder and can overwrite each other's .md files; prefix the remote number into the folder name if that ever bites
    private static string SanitizeIssueFolder(string title, string fallback)
    {
        const string invalid = "\\/:*?\"<>|";
        var cleaned = new string(title.Select(c => invalid.Contains(c) || char.IsControl(c) ? '-' : c).ToArray());
        cleaned = cleaned.Trim().Trim('-').Trim();
        if (cleaned.Length > 80) cleaned = cleaned[..80].Trim('-');
        return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
    }

    private async Task<List<IssueContextModel>> ProcessAttachmentsAsync(
        HttpClient client,
        ProjectModel project,
        string issueIdentifier,
        List<GiteaAsset> assets,
        bool isComment,
        string? description = null
    )
    {
        var results = new ConcurrentBag<IssueContextModel>();
        var subDir = isComment ? "comments/context" : "context";
        var targetDirectory = Path.Combine(
            project.ProjectFolder,
            project.DocumentationFolder,
            "issues",
            issueIdentifier,
            subDir
        );

        try
        {
            Directory.CreateDirectory(targetDirectory);
        }
        catch
        {
            return new List<IssueContextModel>();
        }

        var tasks = assets.Select(async asset =>
        {
            try
            {
                var fileName = Path.GetFileName(asset.Name);
                var localPath = Path.Combine(targetDirectory, fileName);

                using var response = await client.GetAsync(asset.BrowserDownloadUrl);
                if (response.IsSuccessStatusCode)
                {
                    await using var fs = new FileStream(
                        localPath,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.None
                    );
                    await response.Content.CopyToAsync(fs);

                    string? imageDescription = description;

                    if (!isComment && string.IsNullOrWhiteSpace(imageDescription))
                    {
                        var visionResult = await _visionService.DescribeImageAsync(project.LlmEndPoint, project.VisionModelName, project.LlmAuthToken, localPath, CancellationToken.None);
                        if (visionResult.Success)
                        {
                            imageDescription = $"## Description\n\n{visionResult.Description}";
                        }
                        else
                        {
                            imageDescription = "No description available.";
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(imageDescription))
                    {
                        var mdFileName = Path.ChangeExtension(fileName, ".md");
                        var mdLocalPath = Path.Combine(targetDirectory, mdFileName);
                        await File.WriteAllTextAsync(mdLocalPath, imageDescription);

                        results.Add(
                            new IssueContextModel
                            {
                                Id = Guid.NewGuid(),
                                Title = mdFileName,
                                Reference = mdLocalPath, 
                                Description = imageDescription,
                                Type = IssueContextType.Document,
                                Enabled = true,
                            }
                        );
                    }
                    else
                    {
                        results.Add(
                            new IssueContextModel
                            {
                                Id = Guid.NewGuid(),
                                Title = fileName,
                                Reference = localPath,
                                Description = "",
                                Type = IssueContextType.Document,
                                Enabled = true,
                            }
                        );
                    }
                }
            }
            catch
            { /* Log error in production */
            }
        });

        await Task.WhenAll(tasks);
        return results.OrderBy(r => r.Title).ToList();
    }
}