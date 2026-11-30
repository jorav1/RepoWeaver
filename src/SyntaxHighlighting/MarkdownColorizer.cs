using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using RepoWeaver.Models;
using RepoWeaver.SyntaxHighlighting;

namespace RepoWeaver.SyntaxHighlighting;

public class MarkdownColorizer : DocumentColorizingTransformer
{
    private readonly MarkdownTheme _theme;
    // ponytail: fence state is a mutable toggle advanced in ColorizeLine order — partial
    // repaints that cross a code-fence boundary can color stale until the next full pass.
    // Upgrade if it ever bites: memoize in/out by line offset + reset on Document.Changing.
    private bool _isInCodeFence;

    public MarkdownColorizer(MarkdownTheme theme)
    {
        _theme = theme;
    }

    protected override void ColorizeLine(DocumentLine line)
    {
        var text = CurrentContext.Document.GetText(line);
        var startOffset = line.Offset;

        UpdateCodeFenceState(text);

        var spans = MarkdownTokenizer.Tokenize(text, _theme, _isInCodeFence);

        var sortedSpans = spans.OrderBy(s => s.Priority).ToList();

        foreach (var span in sortedSpans)
        {
            ApplySpan(startOffset + span.Start, span.Length, span.Foreground, span.Background);
        }
    }

    private void UpdateCodeFenceState(string text)
    {
        if (RegexCache.CodeFence.IsMatch(text))
        {
            _isInCodeFence = !_isInCodeFence;
        }
    }

    private void ApplySpan(int start, int length, IBrush foreground, IBrush? background)
    {
        ChangeLinePart(
            start,
            start + length,
            element =>
            {
                if (foreground != null)
                    element.TextRunProperties.SetForegroundBrush(foreground);
                if (background != null)
                    element.TextRunProperties.SetBackgroundBrush(background);
            }
        );
    }
}
