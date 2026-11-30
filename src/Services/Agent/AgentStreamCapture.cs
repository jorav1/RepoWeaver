using System.Collections.Generic;

namespace RepoWeaver.Services;

/// <summary>Collects one prompt send's raw pi frames in wire order. One fresh instance per send — windows can't leak into each other.</summary>
public sealed class AgentStreamCapture
{
    private readonly List<(string FrameType, string RawLine)> _frames = new();   // single reader: the session pump delivers lines sequentially on its own task.

    public void Record(string frameType, string rawLine) => _frames.Add((frameType, rawLine));

    /// <summary>The frames in arrival order; index i is wire position i (dense from 0).</summary>
    public IReadOnlyList<(string FrameType, string RawLine)> Frames => _frames;
}
