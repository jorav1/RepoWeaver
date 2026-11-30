using RepoWeaver.Models;
using RepoWeaver.Services.Hover;
using Xunit;
namespace RepoWeaver.Tests;
public class VariableSpanCacheTests
{
    [Fact]
    public void Cache_ShouldFindCorrectVariable_WhenOffsetsOverlap()
    {
        var cache = new VariableSpanCache();

        cache.Replace(
        [
            new VariableSpan(0, 10, "var1"),
            new VariableSpan(15, 25, "var2")
        ]);

        Assert.Equal("var1", cache.FindByOffset(0)?.Name);
        Assert.Equal("var1", cache.FindByOffset(5)?.Name);
        Assert.Equal("var1", cache.FindByOffset(9)?.Name);

        Assert.Null(cache.FindByOffset(10));

        Assert.Equal("var2", cache.FindByOffset(15)?.Name);
        Assert.Equal("var2", cache.FindByOffset(20)?.Name);
        Assert.Equal("var2", cache.FindByOffset(24)?.Name);

        Assert.Null(cache.FindByOffset(25));
    }

    [Fact]
    public void Cache_ShouldReturnNull_WhenEmpty()
    {
        var cache = new VariableSpanCache();

        cache.Replace([]);

        Assert.Null(cache.FindByOffset(0));
        Assert.Null(cache.FindByOffset(100));
    }

    [Fact]
    public void Cache_ShouldReplacePreviousContents()
    {
        var cache = new VariableSpanCache();

        cache.Replace(
        [
            new VariableSpan(0, 5, "old")
        ]);

        Assert.Equal("old", cache.FindByOffset(2)?.Name);

        cache.Replace(
        [
            new VariableSpan(10, 20, "new")
        ]);

        Assert.Null(cache.FindByOffset(2));
        Assert.Equal("new", cache.FindByOffset(15)?.Name);
    }

    [Fact]
    public void Cache_ShouldHandleMultipleAdjacentVariables()
    {
        var cache = new VariableSpanCache();

        cache.Replace(
        [
            new VariableSpan(0, 5, "A"),
            new VariableSpan(5, 10, "B"),
            new VariableSpan(10, 15, "C")
        ]);

        Assert.Equal("A", cache.FindByOffset(2)?.Name);
        Assert.Equal("B", cache.FindByOffset(7)?.Name);
        Assert.Equal("C", cache.FindByOffset(12)?.Name);
    }

    [Fact]
    public void Cache_ShouldReturnNull_WhenOffsetOutsideAllVariables()
    {
        var cache = new VariableSpanCache();

        cache.Replace(
        [
            new VariableSpan(20, 30, "var")
        ]);

        Assert.Null(cache.FindByOffset(0));
        Assert.Null(cache.FindByOffset(19));
        Assert.Null(cache.FindByOffset(30));
        Assert.Null(cache.FindByOffset(100));
    }
/*
    [Fact]
    public void Cache_ShouldBeIdempotent()
    {
        var cache = new VariableSpanCache();

        var spans =
        {
            new VariableSpan(0, 5, "test")
        };

        cache.Replace(spans);
        cache.Replace(spans);
        cache.Replace(spans);

        Assert.Equal("test", cache.FindByOffset(2)?.Name);
    }*/
}
