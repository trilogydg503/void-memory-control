namespace VoidMemoryControl.Core.Memory;

/// <summary>
/// One system memory reading. A null part means that source failed. Show it as "unavailable",
/// never as zero. <see cref="Issues"/> says why.
/// </summary>
public sealed record MemorySnapshot(
    DateTimeOffset Timestamp,
    PhysicalMemory? Physical,
    CommitCharge? Commit,
    IReadOnlyList<string> Issues)
{
    /// <summary>Optional scheduling metadata; native providers do not invent it.</summary>
    public SamplingContext? SamplingContext { get; init; }

    /// <summary>Standby/modified/free page lists. Null when that source failed or is not collected.</summary>
    public MemoryPageLists? PageLists { get; init; }

    public bool IsComplete => Physical is not null && Commit is not null;
}
