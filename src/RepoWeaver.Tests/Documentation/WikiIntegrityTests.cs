using System;
using System.IO;
using System.Linq;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests.Documentation;

/// <summary>Guards the bundled-wiki snapshot against drift (plan risk R2): the resources embedded in the
/// assembly must mirror the on-disk <c>RepoWeaverWiki</c> folder, minus the intentionally excluded internal docs.</summary>
public class WikiIntegrityTests
{
    private static string FindWikiRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "RepoWeaverWiki")))
            dir = dir.Parent;
        return dir is null
            ? throw new DirectoryNotFoundException("RepoWeaverWiki not found walking up from " + AppContext.BaseDirectory)
            : Path.Combine(dir.FullName, "RepoWeaverWiki");
    }

    private static bool IsExcluded(string fullPath, string wikiRoot)
    {
        var rel = Path.GetRelativePath(wikiRoot, fullPath).Replace('\\', '/');
        return rel.StartsWith(".obsidian/", StringComparison.OrdinalIgnoreCase) ||
               rel.Equals("documentation-rules.md", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EmbeddedWiki_MatchesDiskPageSet()
    {
        var wikiRoot = FindWikiRoot();

        var diskPaths = Directory.GetFiles(wikiRoot, "*.md", SearchOption.AllDirectories)
            .Where(f => !IsExcluded(f, wikiRoot))
            .Select(f => Path.GetRelativePath(wikiRoot, f).Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var embeddedPaths = typeof(AppWikiService).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("Wiki/", StringComparison.Ordinal) &&
                        n.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .Select(n => n["Wiki/".Length..])
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Assert.Equal(diskPaths, embeddedPaths);
    }

    [Fact]
    public void EmbeddedWiki_ExcludesInternalDocs()
    {
        var names = typeof(AppWikiService).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("Wiki/", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(names.Where(n => n.Contains(".obsidian", StringComparison.OrdinalIgnoreCase)));
        Assert.Empty(names.Where(n => n.Contains("documentation-rules", StringComparison.OrdinalIgnoreCase)));
    }
}