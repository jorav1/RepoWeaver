using Avalonia.Media;

namespace RepoWeaver.SyntaxHighlighting;

/// <summary>
/// Represents a span of text with specific formatting.
/// </summary>
public record MarkdownSpan(
    int Start,
    int Length,
    IBrush Foreground,
    IBrush? Background,
    int Priority,
    string? Name = null
)
{
    public int End => Start + Length;
}
