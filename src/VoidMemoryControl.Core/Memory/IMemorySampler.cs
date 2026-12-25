namespace VoidMemoryControl.Core.Memory;

/// <summary>Read-only source of system memory snapshots. Never modifies OS or process state.</summary>
public interface IMemorySampler
{
    /// <summary>
    /// Takes one reading. Source failures are reported in <see cref="MemorySnapshot.Issues"/>
    /// rather than thrown. May take a few milliseconds, so don't call it on the UI thread.
    /// </summary>
    MemorySnapshot Sample();
}
