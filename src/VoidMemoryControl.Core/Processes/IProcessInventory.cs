namespace VoidMemoryControl.Core.Processes;

/// <summary>Read-only, point-in-time process inventory. Never changes process state.</summary>
public interface IProcessInventory
{
    /// <summary>
    /// Call on a background worker. Cancellation is checked between native queries.
    /// Expected source failures are returned as issues; cancellation propagates.
    /// </summary>
    ProcessInventorySnapshot Capture(CancellationToken cancellationToken = default);
}
