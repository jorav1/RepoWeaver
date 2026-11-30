using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using Moq;
using RepoWeaver.SyntaxHighlighting;
using Xunit;

namespace RepoWeaver.Tests;

public class MarkdownTokenizerTests
{
    private readonly Mock<MarkdownTheme> _mockTheme;
    private readonly IBrush _dummyBrush;

    public MarkdownTokenizerTests()
    {
        _mockTheme = new Mock<MarkdownTheme>();
        _dummyBrush = new Mock<IBrush>().Object;

        // Setup default returns for the mock theme
        _mockTheme.Setup(t => t.Heading).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.Bold).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.Italic).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.Code).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.Variable).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.PromptSection).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.InlineCode).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.InlineCodeBackground).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.CodeFence).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.JsonCode).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.Quote).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.List).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.Link).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.Url).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.Rule).Returns(_dummyBrush);
        _mockTheme.Setup(t => t.VariableBackground).Returns(_dummyBrush);
    }

    [Fact]
    public void Tokenize_ShouldIdentifyHeading()
    {
        // Arrange
        var text = "# Heading";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Single(spans);
        Assert.Equal(MarkdownToken.Heading, spans[0].Priority);
    }

    [Fact]
    public void Tokenize_ShouldIdentifyVariableAndExtractName()
    {
        // Arrange
        var text = "Hello {{my_variable}} world";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        var variableSpan = spans.FirstOrDefault(s => s.Priority == MarkdownToken.Variable);
        Assert.NotNull(variableSpan);
        Assert.Equal("my_variable", variableSpan?.Name);
    }

    [Fact]
    public void Tokenize_ShouldIdentifyBold()
    {
        // Arrange
        var text = "**bold text**";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Contains(spans, s => s.Priority == MarkdownToken.Bold);
    }

    [Fact]
    public void Tokenize_ShouldHandleEmptyString()
    {
        // Arrange
        var text = "";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Empty(spans);
    }

    [Fact]
    public void Tokenize_ShouldHandleNullString()
    {
        // Arrange
        string text = null!;

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Empty(spans);
    }

    [Fact]
    public void Tokenize_ShouldRespectCodeFence()
    {
        // Arrange
        var text = "not a variable {{var}}";
        // In code fence, everything is InlineCode (priority 8)

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, true);

        // Assert
        Assert.All(spans, s => Assert.Equal(MarkdownToken.InlineCode, s.Priority));
    }

    [Fact]
    public void Tokenize_ShouldIdentifyPromptSection()
    {
        // Arrange
        var text = "PROMPT";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Single(spans);
        Assert.Equal(MarkdownToken.PromptSection, spans[0].Priority);
    }

    [Fact]
    public void Tokenize_ShouldIdentifyHorizontalRule()
    {
        // Arrange
        var text = "---";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Single(spans);
        Assert.Equal(MarkdownToken.Rule, spans[0].Priority);
    }

    [Fact]
    public void Tokenize_ShouldIdentifyBlockquote()
    {
        // Arrange
        var text = "> Quote";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Contains(spans, s => s.Priority == MarkdownToken.Quote);
    }

    [Fact]
    public void Tokenize_ShouldIdentifyList()
    {
        // Arrange
        var text = "- List item";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Contains(spans, s => s.Priority == MarkdownToken.List);
    }

    [Fact]
    public void Tokenize_ShouldIdentifyItalic()
    {
        // Arrange
        var text = "_italic_";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Contains(spans, s => s.Priority == MarkdownToken.Italic);
    }

    [Fact]
    public void Tokenize_ShouldIdentifyLink()
    {
        // Arrange
        var text = "[text](url)";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Contains(spans, s => s.Priority == MarkdownToken.Link);
    }

    [Fact]
    public void Tokenize_ShouldIdentifyInlineCode()
    {
        // Arrange
        var text = "`code`";

        // Act
        var spans = MarkdownTokenizer.Tokenize(text, _mockTheme.Object, false);

        // Assert
        Assert.Contains(spans, s => s.Priority == MarkdownToken.InlineCode);
    }
}
