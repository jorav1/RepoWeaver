namespace RepoWeaver.Models;

/// <summary>
/// Represents a span of text containing a variable name.
/// </summary>
public sealed record VariableSpan(int StartOffset, int EndOffset, string Name);
