using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Avalonia.Media;
using RepoWeaver.SyntaxHighlighting;

namespace RepoWeaver.SyntaxHighlighting;

public static class MarkdownToken
{
    public const int Rule = 1;
    public const int Link = 2;
    public const int List = 3;
    public const int Quote = 4;
    public const int Italic = 5;
    public const int Bold = 6;
    public const int Variable = 7;
    public const int InlineCode = 8;
    public const int PromptSection = 9;
    public const int CodeFence = 10;
    public const int Heading = 11;
}

public static class MarkdownTokenizer
{
    public static List<MarkdownSpan> Tokenize(string text, MarkdownTheme theme, bool isInCodeFence)
    {
        var spans = new List<MarkdownSpan>();
        if (string.IsNullOrEmpty(text))
            return spans;

        // 1. Check Line-Level / High Priority rules first (Headings, Rules, Quotes, Lists, CodeFences, PromptSections)

        // Heading
        if (RegexCache.Headings.IsMatch(text))
        {
            spans.Add(new MarkdownSpan(0, text.Length, theme.Heading, null, MarkdownToken.Heading));
            return spans; // Heading covers the whole line
        }

        // Prompt Section
        if (PromptKeywords.Keywords.Contains(text.Trim()))
        {
            spans.Add(
                new MarkdownSpan(
                    0,
                    text.Length,
                    theme.PromptSection,
                    null,
                    MarkdownToken.PromptSection
                )
            );
            return spans; // Prompt section covers the whole line
        }

        // Code Fence
        if (RegexCache.CodeFence.IsMatch(text))
        {
            spans.Add(
                new MarkdownSpan(0, text.Length, theme.CodeFence, null, MarkdownToken.CodeFence)
            );
            return spans; // Code fence covers the whole line (toggle handled by colorizer)
        }

        // Horizontal Rule
        AddMatches(spans, RegexCache.HorizontalRules, text, theme.Rule, null, MarkdownToken.Rule);

        // Blockquote
        AddMatches(spans, RegexCache.Blockquotes, text, theme.Quote, null, MarkdownToken.Quote);

        // List
        AddMatches(spans, RegexCache.Lists, text, theme.List, null, MarkdownToken.List);

        // If we are inside a code fence, the rest of the line is just Code
        if (isInCodeFence)
        {
            spans.Add(
                new MarkdownSpan(0, text.Length, theme.JsonCode, null, MarkdownToken.InlineCode)
            );
            return spans;
        }

        // Inline elements
        // We must apply them in a way that allows nesting.
        // The Tokenizer will find all of them and let the PriorityResolver handle it.

        // Link (Special case: Link has two parts: text and URL)
        AddGroupMatches(spans, RegexCache.Links, text, theme.Url, theme.Link, MarkdownToken.Link);

        // Bold
        AddMatches(spans, RegexCache.Bold, text, theme.Bold, null, MarkdownToken.Bold);

        // Italic
        AddMatches(spans, RegexCache.Italic, text, theme.Italic, null, MarkdownToken.Italic);

        // Variable
        AddMatches(
            spans,
            RegexCache.Variables,
            text,
            theme.Variable,
            theme.VariableBackground,
            MarkdownToken.Variable,
            match => match.Groups[1].Value
        );

        // Inline Code
        AddMatches(
            spans,
            RegexCache.InlineCode,
            text,
            theme.InlineCode,
            theme.InlineCodeBackground,
            MarkdownToken.InlineCode
        );

        return spans;
    }

    private static void AddMatches(
        List<MarkdownSpan> spans,
        Regex regex,
        string text,
        IBrush foreground,
        IBrush? background,
        int priority,
        Func<Match, string>? nameExtractor = null
    )
    {
        foreach (Match match in regex.Matches(text))
        {
            spans.Add(
                new MarkdownSpan(
                    match.Index,
                    match.Length,
                    foreground,
                    background,
                    priority,
                    nameExtractor?.Invoke(match)
                )
            );
        }
    }

    private static void AddGroupMatches(
        List<MarkdownSpan> spans,
        Regex regex,
        string text,
        IBrush urlBrush,
        IBrush textBrush,
        int priority
    )
    {
        foreach (Match match in regex.Matches(text))
        {
            // Assuming Group 1 is the text and Group 2 is the URL (standard for our Link regex)
            // We add URL first (lower priority/broader) then text (higher priority/narrower)
            // But wait, our priority list is Rule < Link < List...
            // If I want to nest Text inside URL, I should add URL first.
            // But the user's priority for Link is 2 and Bold is 6.
            // So if I add Link (2) then Bold (6), Bold will overwrite Link.
            // That's what we want if Bold is inside Link.

            var textMatch = match.Groups[1];
            var urlMatch = match.Groups[2];

            // The URL part is technically part of the link.
            // In markdown `[text](url)`, the whole thing is the link.
            // We want the whole match to be the 'Link' style.
            // But if we want to distinguish text and URL?
            // Let's stick to the user's requirement of "Links" being a single priority.

            // To support [**Link**](url)
            // 1. Link (priority 2)
            // 2. Bold (priority 6)

            // Add the whole link match
            spans.Add(new MarkdownSpan(match.Index, match.Length, textBrush, null, priority));

            // If we want to color the URL differently, we'd need a higher priority for it.
            // But standard markdown highlights the whole thing.
            // Let's keep it simple as per requirement.
        }
    }
}
