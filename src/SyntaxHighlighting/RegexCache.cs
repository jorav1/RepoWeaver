using System.Text.RegularExpressions;

namespace RepoWeaver.SyntaxHighlighting;

public static class RegexCache
{
    public static readonly Regex Headings = new(@"^#{1,6}\s.*", RegexOptions.Compiled);
    public static readonly Regex Lists = new(@"^(\s*)([-*+]|\d+\.)\s+", RegexOptions.Compiled);
    public static readonly Regex Blockquotes = new(@"^(\s*)>\s?", RegexOptions.Compiled);
    public static readonly Regex Variables = new(@"\{\{([A-Za-z0-9_]+)\}\}", RegexOptions.Compiled);
    public static readonly Regex Links = new(@"\[([^\]]+)\]\(([^)]+)\)", RegexOptions.Compiled);
    public static readonly Regex InlineCode = new(@"`([^`]+)`", RegexOptions.Compiled);
    public static readonly Regex Bold = new(@"\*\*([^*]+)\*\*", RegexOptions.Compiled);
    public static readonly Regex Italic = new(@"(\*|_)([^*_]+)(\*|_)", RegexOptions.Compiled);
    public static readonly Regex HorizontalRules = new(
        @"^(\s*)(---|\*\*\*|___)\s*$",
        RegexOptions.Compiled
    );
    public static readonly Regex CodeFence = new(@"^```[a-z]*", RegexOptions.Compiled);
}
