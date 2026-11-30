using System;

namespace RepoWeaver.Data.Entities;

/// <summary>One raw JSONL line pi emitted on stdout during one prompt send, stored byte-identical in wire order.</summary>
public class AgentStreamFrameEntity
{
    public Guid Id { get; set; } = Guid.Empty;

    /// <summary>The stream (send) this frame belongs to; deleting the header deletes its frames with it.</summary>
    public Guid AgentStreamId { get; set; }

    public AgentStreamEntity AgentStream { get; set; } = null!;

    /// <summary>Dense 0-based wire-order index within the stream (no gaps).</summary>
    public int SequenceNo { get; set; }

    /// <summary>Short label of what this line is — response/agent_end/message_update.* / tool name, or "raw" for non-JSON lines.</summary>
    public string FrameType { get; set; } = "";

    /// <summary>The raw JSONL line exactly as pi wrote it. Unbounded: replay fidelity is the point of this table.</summary>
    public string PayloadJson { get; set; } = "";
}
