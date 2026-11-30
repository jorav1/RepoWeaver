using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using AvaloniaEdit;
using RepoWeaver.SyntaxHighlighting;
using Xunit;

namespace RepoWeaver.Tests;

public class MarkdownHighlighterTests
{
    [AvaloniaFact]
    public void ColorizeOnly_Attach_WiresTransformer()
    {
        var editor = new TextEditor();
        editor.Text = "# Heading";
        var parent = new Panel();
        parent.Children.Add(editor);
        editor.Measure(new Size(1000, 1000));
        editor.Arrange(new Rect(0, 0, 1000, 1000));
        editor.UpdateLayout();

        var highlighter = new MarkdownHighlighter();
        highlighter.Attach(editor);

        Assert.True(
            editor.TextArea.TextView.LineTransformers.Cast<object>().Any(t => t is MarkdownColorizer),
            "colorize-only attach must wire the markdown colorizer");

        highlighter.Dispose();
    }
}
