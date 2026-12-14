using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using RepoWeaver.Interfaces;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

/// <summary>Read-only wiki over the markdown pages bundled into this assembly as embedded resources
/// (logical names <c>Wiki/&lt;path&gt;.md</c>; see RepoWeaver.csproj). Pages are loaded once, lazily.</summary>
public sealed class AppWikiService : IAppWikiService
{
    private const string ResourcePrefix = "Wiki/";

    // Canonical vault-relative path -> page. OrdinalIgnoreCase so [[links]] resolve regardless of casing.
    private readonly Lazy<Dictionary<string, WikiPageModel>> _pages;

    public AppWikiService()
    {
        _pages = new Lazy<Dictionary<string, WikiPageModel>>(LoadPages);
    }

    public int PageCount => _pages.Value.Count;

    private static Dictionary<string, WikiPageModel> LoadPages()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var pages = new Dictionary<string, WikiPageModel>(StringComparer.OrdinalIgnoreCase);

        foreach (var resourceName in assembly.GetManifestResourceNames())
        {
            if (!resourceName.StartsWith(ResourcePrefix, StringComparison.Ordinal) ||
                !resourceName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                continue;

            var relativePath = resourceName[ResourcePrefix.Length..];   // e.g. "Architecture/Overview.md"
            string content;
            using (var stream = assembly.GetManifestResourceStream(resourceName)!)
            using (var reader = new StreamReader(stream))
                content = reader.ReadToEnd();

            var folder = GetFolder(relativePath);
            pages[relativePath] = new WikiPageModel
            {
                Path = relativePath,
                Title = Path.GetFileNameWithoutExtension(relativePath),
                Folder = folder,
                Content = StripFrontMatter(content),
            };
        }

        return pages;
    }

    /// <summary>Vault-relative folder for a page path ("" for root-level pages). Uses '/' separators.</summary>
    private static string GetFolder(string relativePath)
    {
        var idx = relativePath.LastIndexOf('/');
        return idx < 0 ? "" : relativePath[..idx];
    }

    /// <summary>Removes a leading YAML frontmatter block (<c>--- … ---</c>). Returns the input unchanged when
    /// there is no opening fence or no closing fence.</summary>
    internal static string StripFrontMatter(string content)
    {
        var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        if (lines.Length == 0 || lines[0].Trim() != "---")
            return content;

        for (var i = 1; i < lines.Length; i++)
        {
            if (lines[i].Trim() == "---")
                return string.Join(Environment.NewLine, lines.Skip(i + 1));
        }

        return content;   // unterminated fence — treat the whole text as body
    }

    public Task<WikiTreeModel> GetTreeAsync()
    {
        var model = new WikiTreeModel();
        var folders = new Dictionary<string, WikiFolderModel>(StringComparer.OrdinalIgnoreCase);

        foreach (var page in _pages.Value.Values.OrderBy(p => p.Path, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(page.Folder))
            {
                model.RootPages.Add(page);
                continue;
            }

            if (!folders.TryGetValue(page.Folder, out var folder))
            {
                folder = new WikiFolderModel
                {
                    Name = Path.GetFileName(page.Folder),
                    RelativePath = page.Folder,
                };
                folders[page.Folder] = folder;
                model.Folders.Add(folder);
            }

            folder.Pages.Add(page);
        }

        // Deterministic, alphabetical ordering (dictionary/enumeration order is not guaranteed).
        foreach (var folder in model.Folders.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase))
        {
            var ordered = folder.Pages.OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList();
            folder.Pages.Clear();
            foreach (var page in ordered) folder.Pages.Add(page);
        }

        foreach (var page in model.RootPages.OrderBy(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList())
        {
            model.RootPages.Remove(page);
            model.RootPages.Add(page);
        }

        return Task.FromResult(model);
    }

    public Task<WikiPageModel?> GetPageAsync(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || !_pages.Value.TryGetValue(relativePath, out var page))
            return Task.FromResult<WikiPageModel?>(null);
        return Task.FromResult<WikiPageModel?>(page);
    }

    public string? ResolveLink(string rawLink, string? fromPagePath = null)
    {
        if (string.IsNullOrWhiteSpace(rawLink))
            return null;

        var link = rawLink.Trim();
        if (link.StartsWith("[[", StringComparison.Ordinal)) link = link[2..];
        if (link.EndsWith("]]", StringComparison.Ordinal)) link = link[..^2];

        // Drop |alias and #anchor suffixes; the anchor is irrelevant to page resolution in this read-only viewer.
        var pipe = link.IndexOf('|');
        if (pipe >= 0) link = link[..pipe];
        var hash = link.IndexOf('#');
        if (hash >= 0) link = link[..hash];

        link = link.Trim();
        if (link.Length == 0)
            return null;

        var pages = _pages.Value;

        // 1. Exact vault-relative path (with or without the .md extension), case-insensitive.
        if (pages.ContainsKey(link))
            return pages[link].Path;
        if (!link.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && pages.ContainsKey(link + ".md"))
            return pages[link + ".md"].Path;

        // 2. Unique basename match; prefer the page in the linking page's own folder, else alphabetical first.
        var baseName = Path.GetFileNameWithoutExtension(link);
        var candidates = pages.Values
            .Where(p => string.Equals(Path.GetFileNameWithoutExtension(p.Path), baseName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (candidates.Count == 1)
            return candidates[0].Path;

        if (candidates.Count > 1)
        {
            var fromFolder = string.IsNullOrEmpty(fromPagePath) ? "" : GetFolder(fromPagePath);
            var sameFolder = candidates
                .Where(p => string.Equals(p.Folder, fromFolder, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.Path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            return sameFolder?.Path
                   ?? candidates.OrderBy(p => p.Path, StringComparer.OrdinalIgnoreCase).First().Path;
        }

        return null;   // unresolvable (e.g. the literal [[...]] placeholder) — never throws
    }

    public IReadOnlyList<WikiPageModel> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return Array.Empty<WikiPageModel>();

        var q = query.Trim();
        return _pages.Value.Values
            .Where(p => p.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        p.Content.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Title.Contains(q, StringComparison.OrdinalIgnoreCase))   // title hits first
            .ThenBy(p => p.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}