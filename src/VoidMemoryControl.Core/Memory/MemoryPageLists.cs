namespace VoidMemoryControl.Core.Memory;

/// <summary>
/// System page-list sizes from the Windows <c>\Memory</c> performance counters. All sizes in bytes.
/// Read moments after <see cref="PhysicalMemory"/>, so standby + free can differ slightly from
/// available. Standby is cache that Windows reuses on demand; it is useful, not wasted.
/// </summary>
public sealed record MemoryPageLists
{
    public MemoryPageLists(ulong standbyBytes, ulong modifiedBytes, ulong freeBytes)
    {
        // Validates once so CachedBytes can never wrap.
        _ = checked(standbyBytes + modifiedBytes);
        StandbyBytes = standbyBytes;
        ModifiedBytes = modifiedBytes;
        FreeBytes = freeBytes;
    }

    /// <summary>Standby Cache Core + Normal Priority + Reserve Bytes. Counted as available.</summary>
    public ulong StandbyBytes { get; }

    /// <summary>Modified Page List Bytes: changed pages waiting to be written before reuse. Not available.</summary>
    public ulong ModifiedBytes { get; }

    /// <summary>Free &amp; Zero Page List Bytes: pages holding no data. Counted as available.</summary>
    public ulong FreeBytes { get; }

    /// <summary>Derived: standby + modified, the value Task Manager labels "Cached".</summary>
    public ulong CachedBytes => StandbyBytes + ModifiedBytes;
}
