using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace RepoWeaver.SyntaxHighlighting;

public class MarkdownTheme
{
    public virtual IBrush Heading { get; }
    public virtual IBrush Bold { get; }
    public virtual IBrush Italic { get; }
    public virtual IBrush Code { get; }
    public virtual IBrush Variable { get; }
    public virtual IBrush PromptSection { get; }
    public virtual IBrush InlineCode { get; }
    public virtual IBrush InlineCodeBackground { get; }
    public virtual IBrush CodeFence { get; }
    public virtual IBrush JsonCode { get; }
    public virtual IBrush Quote { get; }
    public virtual IBrush List { get; }
    public virtual IBrush Link { get; }
    public virtual IBrush Url { get; }
    public virtual IBrush Rule { get; }
    public virtual IBrush VariableBackground { get; }

    public MarkdownTheme()
        : this(Application.Current) { }

    public MarkdownTheme(IResourceHost? host)
    {
        Heading = GetResource(host, "MarkdownHeading", Brushes.Black);
        Bold = GetResource(host, "MarkdownBold", Brushes.Black);
        Italic = GetResource(host, "MarkdownItalic", Brushes.Black);
        Code = GetResource(host, "MarkdownInlineCode", Brushes.Black);
        Variable = GetResource(host, "MarkdownVariable", Brushes.Black);
        PromptSection = GetResource(host, "MarkdownPromptSection", Brushes.Black);
        InlineCode = GetResource(host, "MarkdownInlineCode", Brushes.Black);
        InlineCodeBackground = GetResource(host, "MarkdownInlineCodeBackground", Brushes.Black);
        CodeFence = GetResource(host, "MarkdownCodeFence", Brushes.Black);
        JsonCode = GetResource(host, "MarkdownJson", Brushes.Black);
        Quote = GetResource(host, "MarkdownQuote", Brushes.Black);
        List = GetResource(host, "MarkdownList", Brushes.Black);
        Link = GetResource(host, "MarkdownLink", Brushes.Black);
        Url = GetResource(host, "MarkdownUrl", Brushes.Black);
        Rule = GetResource(host, "MarkdownRule", Brushes.Black);
        VariableBackground = GetResource(host, "MarkdownVariableBackground", Brushes.Black);
    }

    private T GetResource<T>(IResourceHost? host, string key, T fallback)
    {
        var resource = host?.FindResource(key);
        if (resource is Color color)
        {
            return (T)(object)new ImmutableSolidColorBrush(color);
        }
        if (resource is T tResource)
        {
            return tResource;
        }
        return fallback;
    }
}
