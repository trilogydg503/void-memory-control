namespace VoidMemoryControl.Core.Processes;

/// <summary>One retained process reading. Null means unavailable, never zero.</summary>
public readonly record struct ProcessHistoryPoint(DateTimeOffset Timestamp, ulong? WorkingSetBytes, ulong? PrivateBytes);

/// <summary>
/// Bounded, session-only memory history per process identity (PID + creation time), fed from
/// inventory snapshots (ADR 0002 step 4). Keeps no names, paths or issues. A reading without a
/// creation time is never tracked, so a reused PID cannot continue another process's line.
/// Use from one owning thread; this type does not synchronize access.
/// </summary>
public sealed class ProcessHistory
{
    /// <summary>Five minutes at the 5 s inventory cadence.</summary>
    public const int DefaultReadingsPerProcess = 60;
    public const int DefaultMaximumProcesses = 1024;

    /// <summary>A gap longer than this (2.5 × the 5 s refresh interval) breaks a process's line.</summary>
    public static readonly TimeSpan MaximumGap = ProcessRefreshService.RefreshInterval * 2.5;

    private readonly Dictionary<ProcessIdentity, Ring> _processes = [];
    private readonly int _readingsPerProcess;
    private readonly int _maximumProcesses;
    private DateTimeOffset? _lastCapture;

    public ProcessHistory(int readingsPerProcess = DefaultReadingsPerProcess, int maximumProcesses = DefaultMaximumProcesses)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(readingsPerProcess, 2);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(readingsPerProcess, 720);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumProcesses, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumProcesses, 8192);
        _readingsPerProcess = readingsPerProcess;
        _maximumProcesses = maximumProcesses;
    }

    public int ReadingsPerProcess => _readingsPerProcess;
    public int MaximumProcesses => _maximumProcesses;

    /// <summary>Identities currently retained.</summary>
    public int TrackedCount => _processes.Count;

    /// <summary>
    /// Appends one capture. The same capture applied twice is ignored. After a complete capture
    /// (no collection-level issues), identities absent from it are dropped as exited; a partial
    /// capture drops nothing. Over the identity cap, the least recently seen are dropped first.
    /// </summary>
    public void Add(ProcessInventorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (_lastCapture == snapshot.Timestamp) return;
        _lastCapture = snapshot.Timestamp;

        var seen = new HashSet<ProcessIdentity>();
        foreach (var reading in snapshot.Processes)
        {
            if (reading.Identity is not { } identity || !seen.Add(identity)) continue;
            if (!_processes.TryGetValue(identity, out var ring))
            {
                ring = new Ring(_readingsPerProcess);
                _processes.Add(identity, ring);
            }

            ring.Add(new ProcessHistoryPoint(snapshot.Timestamp, reading.WorkingSetBytes, reading.PrivateBytes));
        }

        if (snapshot.Issues.Count == 0)
        {
            foreach (var exited in _processes.Keys.Where(identity => !seen.Contains(identity)).ToArray())
                _processes.Remove(exited);
        }

        if (_processes.Count > _maximumProcesses)
        {
            var excess = _processes.Count - _maximumProcesses;
            foreach (var stale in _processes.OrderBy(entry => entry.Value.LastSeen).ThenBy(entry => entry.Key.ProcessId)
                         .Take(excess).Select(entry => entry.Key).ToArray())
                _processes.Remove(stale);
        }
    }

    /// <summary>An independent copy, oldest first. Empty for an identity that is not retained.</summary>
    public ProcessHistoryPoint[] GetPoints(ProcessIdentity identity) =>
        _processes.TryGetValue(identity, out var ring) ? ring.ToArray() : [];

    /// <summary>Retained identities, for evaluation over all processes. A copy.</summary>
    public ProcessIdentity[] GetIdentities() => _processes.Keys.ToArray();

    /// <summary>True when <paramref name="point"/> starts a new line after <paramref name="previous"/>.</summary>
    public static bool StartsSegment(DateTimeOffset? previous, ProcessHistoryPoint point) =>
        previous is not { } prior || point.Timestamp <= prior || point.Timestamp - prior > MaximumGap;

    private sealed class Ring(int capacity)
    {
        private readonly ProcessHistoryPoint[] _points = new ProcessHistoryPoint[capacity];
        private int _next;
        private int _count;

        public DateTimeOffset LastSeen { get; private set; }

        public void Add(ProcessHistoryPoint point)
        {
            _points[_next] = point;
            _next = (_next + 1) % _points.Length;
            _count = Math.Min(_count + 1, _points.Length);
            LastSeen = point.Timestamp;
        }

        public ProcessHistoryPoint[] ToArray()
        {
            var result = new ProcessHistoryPoint[_count];
            var oldest = _count == _points.Length ? _next : 0;
            for (var index = 0; index < _count; index++) result[index] = _points[(oldest + index) % _points.Length];
            return result;
        }
    }
}
