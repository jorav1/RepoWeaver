namespace RepoWeaver.Models;

/// <summary>One raw pi frame as it arrived on stdout — the byte-identical line plus a short type label for storage.</summary>
public class AgentStreamFrameModel(string frameType, string rawLine)
{
    public string FrameType { get; } = frameType;

    /// <summary>The JSONL line exactly as pi wrote it (no re-parsing, no re-serialization).</summary>
    public string RawLine { get; } = rawLine;
}
