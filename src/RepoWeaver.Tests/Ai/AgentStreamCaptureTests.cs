using Xunit;
using RepoWeaver.Services;

namespace RepoWeaver.Tests;

/// <summary>Per-send capture buffer: wire order and byte fidelity before anything is persisted.</summary>
public class AgentStreamCaptureTests
{
    [Fact]
    public void Keeps_Wire_Order_And_Byte_Payloads()
    {
        var capture = new AgentStreamCapture();

        // A chatty turn is thousands of frames (thinking_delta per chunk) — test at replay scale.
        const int n = 5000;
        for (int i = 0; i < n; i++)
            capture.Record($"type-{i}", $"line {i}: {{\"toolName\":\"x\"}}");

        Assert.Equal(n, capture.Frames.Count);

        // Dense from zero in wire order — the exact index math persistence relies on.
        for (int i = 0; i < n; i++)
        {
            var frame = capture.Frames[i];   // element access by name: (string FrameType, string RawLine)
            Assert.Equal($"type-{i}", frame.FrameType);
            Assert.Equal($"line {i}: {{\"toolName\":\"x\"}}", frame.RawLine);
        }
    }

    [Fact]
    public void Fresh_Capture_Holds_Only_Its_Own_Window()
    {
        var first = new AgentStreamCapture();
        first.Record("a", "1");

        // The per-send construction rule is what keeps windows from leaking into each other — a second capture never sees the first's frames.
        var second = new AgentStreamCapture();
        Assert.Empty(second.Frames);

        second.Record("b", "2");
        Assert.Single(second.Frames);
    }
}
