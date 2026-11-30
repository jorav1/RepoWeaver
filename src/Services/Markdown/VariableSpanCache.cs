using System;
using System.Collections.Generic;
using System.Linq;
using RepoWeaver.Models;

namespace RepoWeaver.Services.Hover;

public sealed class VariableSpanCache
{
    private List<VariableSpan> _spans = new();
    private readonly object _lock = new();

    public void Replace(IEnumerable<VariableSpan> spans)
    {
        var sortedSpans = spans.OrderBy(s => s.StartOffset).ToList();
        lock (_lock)
        {
            _spans = sortedSpans;
        }
    }

    public VariableSpan? FindByOffset(int offset)
    {
        lock (_lock)
        {
            // Spans are sorted by StartOffset and never overlap (a brace-delimited token
            // owns its range). Last match = largest start ≤ offset, so a hypothetical
            // overlapping pair still resolves deterministically.
            return _spans.FindLast(s => s.StartOffset <= offset && offset < s.EndOffset);
        }
    }

}
