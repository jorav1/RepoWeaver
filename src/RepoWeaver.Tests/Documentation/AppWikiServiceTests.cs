using System.Linq;
using System.Threading.Tasks;
using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests.Documentation;

public class AppWikiServiceTests
{
    private readonly AppWikiService _service = new();

    [Fact]
    public void PageCount_IsPositive()
    {
        Assert.True(_service.PageCount > 0);
    }

    [Fact]
    public async Task GetTree_HasFoldersAndRootPages()
    {
        var tree = await _service.GetTreeAsync();

        Assert.NotEmpty(tree.Folders);
        Assert.Contains("Architecture", tree.Folders.Select(f => f.Name));
        Assert.Contains("index.md", tree.RootPages.Select(p => p.Path));
    }

    [Fact]
    public async Task GetPage_KnownPage_StripsFrontMatter()
    {
        var page = await _service.GetPageAsync("index.md");

        Assert.NotNull(page);
        Assert.Equal("index", page!.Title);
        Assert.False(page.Content.TrimStart().StartsWith("---"));
        Assert.False(string.IsNullOrWhiteSpace(page.Content));
    }

    [Fact]
    public async Task GetPage_UnknownPath_ReturnsNull()
    {
        Assert.Null(await _service.GetPageAsync("does/not/exist.md"));
        Assert.Null(await _service.GetPageAsync(""));
    }

    [Fact]
    public void Search_EmptyOrMissingQuery_ReturnsEmpty()
    {
        Assert.Empty(_service.Search(""));
        Assert.Empty(_service.Search("   "));
    }

    [Fact]
    public void Search_CommonTerm_ReturnsResults()
    {
        Assert.NotEmpty(_service.Search("Workflow"));
    }

    [Fact]
    public void Search_NonexistentTerm_ReturnsEmpty()
    {
        Assert.Empty(_service.Search("zzz-nonexistent-term-xyz"));
    }
}