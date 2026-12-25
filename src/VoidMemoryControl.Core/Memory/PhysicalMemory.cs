namespace VoidMemoryControl.Core.Memory;

/// <summary>
/// System physical RAM, as reported by <c>GlobalMemoryStatusEx</c>. All sizes in bytes.
/// </summary>
public sealed record PhysicalMemory
{
    public PhysicalMemory(ulong totalBytes, ulong availableBytes, uint loadPercent)
    {
        if (totalBytes == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalBytes), "Total physical memory must be non-zero.");
        }

        if (availableBytes > totalBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(availableBytes), "Available physical memory exceeds total.");
        }

        if (loadPercent > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(loadPercent), "Memory load must be 0-100.");
        }

        TotalBytes = totalBytes;
        AvailableBytes = availableBytes;
        LoadPercent = loadPercent;
    }

    /// <summary>Physical RAM usable by the OS (<c>ullTotalPhys</c>). Excludes hardware-reserved memory.</summary>
    public ulong TotalBytes { get; }

    /// <summary>
    /// RAM that can be handed out without paging (<c>ullAvailPhys</c>): free + zeroed + standby.
    /// Standby is cache, so "available" is not the same as "unused".
    /// </summary>
    public ulong AvailableBytes { get; }

    /// <summary>Derived: total minus available.</summary>
    public ulong InUseBytes => TotalBytes - AvailableBytes;

    /// <summary>OS-reported approximate load (<c>dwMemoryLoad</c>). Shown as reported, never recomputed.</summary>
    public uint LoadPercent { get; }
}
