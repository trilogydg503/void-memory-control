namespace VoidMemoryControl.Core.Memory;

/// <summary>
/// Fixed-capacity, in-memory ring buffer for the most recent memory readings.
/// Use from one owning thread; this type does not synchronize access.
/// </summary>
public sealed class MemoryHistory
{
    // Five minutes at the default 1 s sampling interval. Capacity counts samples, not elapsed time.
    public const int DefaultCapacity = 300;
    public const int MaximumCapacity = 3600;

    private readonly MemoryHistoryPoint[] _points;
    private int _next;

    public MemoryHistory(int capacity = DefaultCapacity)
    {
        if (capacity < 1 || capacity > MaximumCapacity)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity),
                $"History capacity must be between 1 and {MaximumCapacity} samples.");
        }

        _points = new MemoryHistoryPoint[capacity];
    }

    public int Capacity => _points.Length;
    public int Count { get; private set; }

    /// <summary>
    /// Retains only timeline values, overwriting the oldest point when full.
    /// Failed readings are retained as gaps. Timestamps are preserved even if the clock changes.
    /// </summary>
    public void Add(MemorySnapshot snapshot, TimeSpan? samplingInterval = null, bool breakBefore = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (samplingInterval is { } interval)
            ArgumentOutOfRangeException.ThrowIfLessThan(interval, PeriodicSampler.MinimumInterval);

        _points[_next] = new MemoryHistoryPoint(
            snapshot.Timestamp,
            snapshot.Physical?.InUseBytes,
            snapshot.Physical?.TotalBytes,
            snapshot.Commit?.UsedBytes,
            snapshot.Commit?.LimitBytes,
            samplingInterval,
            breakBefore,
            snapshot.PageLists?.StandbyBytes,
            snapshot.PageLists?.FreeBytes);

        _next = (_next + 1) % Capacity;
        Count = Math.Min(Count + 1, Capacity);
    }

    /// <summary>
    /// Returns an independent copy in sampling order (oldest retained to newest).
    /// Callers should replace their previous copy rather than retaining every copy.
    /// </summary>
    public MemoryHistoryPoint[] GetPoints()
    {
        var result = new MemoryHistoryPoint[Count];
        var oldest = Count == Capacity ? _next : 0;
        for (var index = 0; index < Count; index++)
        {
            result[index] = _points[(oldest + index) % Capacity];
        }

        return result;
    }
}
