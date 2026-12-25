namespace VoidMemoryControl.Core.Processes;

/// <summary>
/// A capture timestamp and process readings, not an atomic OS snapshot.
/// Collection-level issues mean the list may be partial or unavailable. An empty list with
/// issues must never be presented as proof that no processes exist.
/// </summary>
public sealed record ProcessInventorySnapshot(
    DateTimeOffset Timestamp,
    IReadOnlyList<ProcessReading> Processes,
    IReadOnlyList<string> Issues);

/// <summary>
/// Values read through one process handle. Null means unavailable, never zero.
/// Working sets include shared pages and are not additive to physical RAM use.
/// Private bytes are private committed memory, not private resident/working-set bytes.
/// Executable paths are sensitive: keep local and do not put them in routine logs.
/// </summary>
public sealed record ProcessReading(
    uint ProcessId,
    string? ExecutableName,
    ulong? WorkingSetBytes,
    ulong? PrivateBytes,
    DateTimeOffset? CreationTime,
    string? ExecutablePath,
    IReadOnlyList<string> Issues)
{
    /// <summary>
    /// PID alone is not identity. This observed identity is not authorization for an action,
    /// and any future action would require fresh validation and independent protection checks.
    /// </summary>
    public ProcessIdentity? Identity => CreationTime is { } created ? new(ProcessId, created) : null;
}

public readonly record struct ProcessIdentity(uint ProcessId, DateTimeOffset CreationTime);
