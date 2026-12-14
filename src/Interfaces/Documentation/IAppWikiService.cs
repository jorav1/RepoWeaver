using System.Collections.Generic;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Interfaces;

/// <summary>Read-only access to the app wiki bundled into the assembly as embedded resources.
/// Backs the "Wiki" navigation section so shipped builds can browse documentation without a repo checkout.</summary>
public interface IAppWikiService
{
    /// <summary>Number of bundled pages.</summary>
    int PageCount { get; }

    /// <summary>Builds the folder/page navigation tree (folders alphabetical, pages by title).</summary>
    Task<WikiTreeModel> GetTreeAsync();

    /// <summary>Returns a page by its vault-relative path (e.g. <c>Services/Overview.md</c>), or null.</summary>
    Task<WikiPageModel?> GetPageAsync(string relativePath);

    /// <summary>Resolves an Obsidian-style wiki link to a vault-relative page path, or null when unresolvable.
    /// Accepts the raw <c>[[…]]</c> form or the inner text; handles <c>|alias</c> and <c>#anchor</c> suffixes.</summary>
    string? ResolveLink(string rawLink, string? fromPagePath = null);

    /// <summary>Case-insensitive title-then-body search across all bundled pages.</summary>
    IReadOnlyList<WikiPageModel> Search(string query);
}