namespace VoidMemoryControl.Core.Memory;

/// <summary>
/// Compact values retained for a timeline. Null means unavailable, never zero.
/// No issue messages or process information are retained in history.
/// </summary>
public readonly record struct MemoryHistoryPoint(
    DateTimeOffset Timestamp,
    ulong? InUseBytes,
    ulong? TotalPhysicalBytes,
    ulong? CommitUsedBytes,
    ulong? CommitLimitBytes,
    TimeSpan? SamplingInterval = null,
    bool BreakBefore = false,
    ulong? StandbyBytes = null,
    ulong? FreeBytes = null);
