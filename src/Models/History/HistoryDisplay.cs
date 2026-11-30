using System;

namespace RepoWeaver.Models;

/// <summary>
/// Shared display formatting for history runs/steps. The models are plain POCOs, so format
/// helpers live here instead of per-instance logic. Timestamps in the DB are UTC.
/// </summary>
internal static class HistoryDisplay
{
    public static string FormatLocal(DateTime utc) =>
        utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    public static string FormatSpan(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m"
        : t.TotalMinutes >= 1 ? $"{t.Minutes:0}m {t.Seconds:00}s"
        : $"{t.TotalSeconds:0}s";

    public static string FormatOffset(TimeSpan t) => "+" + FormatSpan(t);
}
