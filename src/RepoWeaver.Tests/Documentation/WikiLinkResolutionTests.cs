using RepoWeaver.Services;
using Xunit;

namespace RepoWeaver.Tests.Documentation;

/// <summary>Resolution rules for <c>[[wiki links]]</c>: strip alias/anchor, exact vault path first, then unique
/// basename (preferring the linking page's folder), and never throw on unresolvable targets.</summary>
public class WikiLinkResolutionTests
{
    private readonly AppWikiService _service = new();

    [Fact]
    public void ResolveLink_ExactPath_Resolves()
    {
        Assert.Equal("index.md", _service.ResolveLink("[[index]]"));
    }

    [Fact]
    public void ResolveLink_Alias_IsStripped()
    {
        Assert.Equal("index.md", _service.ResolveLink("[[index|Home]]"));
    }

    [Fact]
    public void ResolveLink_Anchor_IsStripped()
    {
        Assert.Equal("index.md", _service.ResolveLink("[[index#Some Heading]]"));
    }

    [Fact]
    public void ResolveLink_UniqueBasename_Resolves()
    {
        Assert.Equal("Database/DbContext.md", _service.ResolveLink("[[DbContext]]"));
    }

    [Fact]
    public void ResolveLink_BasenamePrefersSameFolder()
    {
        // "Overview" exists under both Architecture/ and Services/; a link from an Architecture page wins.
        var resolved = _service.ResolveLink("[[Overview]]", "Architecture/Components Index.md");
        Assert.Equal("Architecture/Overview.md", resolved);
    }

    [Fact]
    public void ResolveLink_Unresolvable_ReturnsNull()
    {
        Assert.Null(_service.ResolveLink("[[...]]"));                 // literal placeholder in prose
        Assert.Null(_service.ResolveLink("[[Zzz No Such Page]]"));
        Assert.Null(_service.ResolveLink(""));
        Assert.Null(_service.ResolveLink(null));
    }
}