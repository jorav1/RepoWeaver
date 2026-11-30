using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using AvaloniaEdit;
using RepoWeaver.Models;
using RepoWeaver.Services.Hover;

namespace RepoWeaver.SyntaxHighlighting;

/// <summary>
/// Owns one editor's markdown colorizer transformer; when attached with a cache it also
/// scans the document for variable tokens and publishes them to the shared
/// <see cref="VariableSpanCache"/> so hover hit-testing sees them. One instance per live
/// MarkdownEditorView — the old statics let a second view clobber the first's state.
/// </summary>
public sealed class MarkdownHighlighter : IDisposable
{
    // Shared bag of resource brushes (process-wide) — safe to share across views.
    private static readonly MarkdownTheme Theme = new();

    private TextEditor? _editor;
    private VariableSpanCache? _cache;
    private MarkdownColorizer? _colorizer;

    /// <summary>Full attach — colorizing plus variable-span scanning for hover.</summary>
    public void Attach(TextEditor editor, VariableSpanCache cache) => AttachCore(editor, cache);

    /// <summary>Colorize-only attach — no variable spans (e.g. Knowledge Base docs).</summary>
    public void Attach(TextEditor editor) => AttachCore(editor, null);

    private void AttachCore(TextEditor editor, VariableSpanCache? cache)
    {
        if (_editor != null || _colorizer != null)
            return; // never double-wire transformers.

        _cache = cache;
        _editor = editor;

        if (editor.Document == null)
        {
            _editor = null;
            return;
        }

        _colorizer = new MarkdownColorizer(Theme);
        editor.TextArea.TextView.LineTransformers.Add(_colorizer);
        Rescan();
    }

    /// <summary>Rescans the document and forces a repaint. No-op when detached.</summary>
    public void Rescan()
    {
        if (_editor == null)
            return;

        _editor.TextArea.InvalidateVisual();
        if (_cache != null)
            ScanVariables(_editor, _cache);
    }

    private void ScanVariables(TextEditor editor, VariableSpanCache cache)
    {
        try
        {
            var spans = new List<VariableSpan>();
            var text = editor.Document?.Text ?? string.Empty;

            var matches = RegexCache.Variables.Matches(text);
            foreach (Match match in matches)
            {
                if (match.Groups.Count >= 2 && match.Groups[1].Success)
                    spans.Add(new VariableSpan(match.Index, match.Index + match.Length, match.Groups[1].Value));
            }

            cache.Replace(spans);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"MarkdownHighlighter.ScanVariables failed: {ex.Message}");
        }
    }

    public void Dispose()
    {
        if (_editor != null && _colorizer != null)
        {
            _editor.TextArea.TextView.LineTransformers.Remove(_colorizer);
            _colorizer = null;
        }

        // The hover service may still hold this cache — empty it so a disposed view's spans can't be hit.
        _cache?.Replace(Array.Empty<VariableSpan>());

        _editor = null;
    }
}
