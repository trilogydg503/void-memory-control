using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Core.Insights;

/// <summary>
/// One process identity whose private bytes rose quickly over one continuous run of this session's
/// 5-second captures, ending at the newest capture (ADR 0002 step 4c). Evidence only: growth is not
/// a leak diagnosis, and it never authorizes an action.
/// </summary>
public sealed record ProcessGrowth(
    uint ProcessId,
    string? ExecutableName,
    DateTimeOffset FirstReading,
    DateTimeOffset LatestReading,
    int ReadingCount,
    ulong FirstBytes,
    ulong LatestBytes,
    ulong LowestBytes,
    ulong HighestBytes)
{
    /// <summary>Latest minus first. The rule only reports runs where latest is above first.</summary>
    public ulong RiseBytes => LatestBytes - FirstBytes;

    /// <summary>Time from the first to the latest reading of the run.</summary>
    public TimeSpan Duration => LatestReading - FirstReading;
}

/// <summary>
/// Heuristic thresholds for the rapid-growth caution (ADR 0002 step 4c). VMC defaults, not limits
/// defined by Windows; provisional until the operator reviews the panel.
/// </summary>
public sealed record ProcessGrowthThresholds
{
    public static ProcessGrowthThresholds Default { get; } = new();

    /// <summary>Minimum rise of private bytes from the first to the latest reading of the run.</summary>
    public ulong MinimumRiseBytes { get; init; } = 512UL * 1024 * 1024;

    /// <summary>Minimum rise relative to the first reading, in percent (latest ≥ first × (1 + p/100)).</summary>
    public double MinimumRisePercent { get; init; } = 50;

    /// <summary>Minimum time from the first to the latest reading of the run.</summary>
    public TimeSpan SustainedDuration { get; init; } = TimeSpan.FromMinutes(3);

    /// <summary>Minimum readings in the run. At least two: one reading never shows growth.</summary>
    public int MinimumReadings { get; init; } = 3;

    /// <summary>The latest reading must be within this share (percent) of the run's highest, so a spike that fell back does not count.</summary>
    public double NearHighestPercent { get; init; } = 10;

    /// <summary>At most this many processes are listed, largest rise first.</summary>
    public int MaximumListed { get; init; } = 3;
}

/// <summary>
/// Pure rule over the bounded per-process history (ADR 0002 step 4c). A process is reported only
/// while its private bytes rose by at least the minimum amount and share over one continuous run
/// that ends at the newest capture, lasts the sustained duration, and is still near its highest.
/// Continuity is <see cref="ProcessHistory.StartsSegment"/>, the same rule as the trend chart.
/// Missing values end a run and are never read as zero. No clock, state, timers or Win32.
/// </summary>
public static class ProcessGrowthEvaluator
{
    public const string Title = "A process's private bytes rose quickly";
    public const string Explanation =
        "Each listed process's private bytes, memory committed to that process alone, rose by at least the threshold " +
        "amount and share over a continuous run of readings, and are still near their highest. Apps often grow on " +
        "purpose: caches, open documents, browser tabs and games loading data all do this.";
    public const string Uncertainty =
        "Based only on this session's 5-second process readings. Growth alone is not a leak and does not mean the app " +
        "is misbehaving. VMC takes no action on any process. Select a process in the table to see its trend.";
    public const string Metric = "Private bytes";
    public const string Source = "GetProcessMemoryInfo (PrivateUsage), per PID + creation time, every 5 s";

    /// <summary>
    /// Evaluates every identity in <paramref name="latest"/> against its retained readings (oldest first,
    /// as returned by <see cref="ProcessHistory.GetPoints"/>). Returns all qualifying processes, largest
    /// rise first, then by PID. Presentation lists at most <see cref="ProcessGrowthThresholds.MaximumListed"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A threshold is outside its documented range.</exception>
    public static IReadOnlyList<ProcessGrowth> Evaluate(
        ProcessInventorySnapshot latest,
        Func<ProcessIdentity, IReadOnlyList<ProcessHistoryPoint>> pointsOf,
        ProcessGrowthThresholds? thresholds = null)
    {
        ArgumentNullException.ThrowIfNull(latest);
        ArgumentNullException.ThrowIfNull(pointsOf);
        var rules = thresholds ?? ProcessGrowthThresholds.Default;
        Validate(rules);

        var result = new List<ProcessGrowth>();
        var seen = new HashSet<ProcessIdentity>();
        foreach (var reading in latest.Processes)
        {
            if (reading.Identity is not { } identity || !seen.Add(identity)) continue;
            if (FindGrowth(pointsOf(identity), latest.Timestamp, rules) is not { } run) continue;
            result.Add(run with { ProcessId = identity.ProcessId, ExecutableName = reading.ExecutableName });
        }

        return result.OrderByDescending(growth => growth.RiseBytes).ThenBy(growth => growth.ProcessId).ToArray();
    }

    /// <summary>Checks threshold ranges; also used by presentation, which formats them.</summary>
    public static void Validate(ProcessGrowthThresholds rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.MinimumRiseBytes == 0)
            throw new ArgumentOutOfRangeException(nameof(rules.MinimumRiseBytes), "The minimum rise must be positive.");
        if (!double.IsFinite(rules.MinimumRisePercent) || rules.MinimumRisePercent <= 0)
            throw new ArgumentOutOfRangeException(nameof(rules.MinimumRisePercent), "The minimum rise share must be a positive percent.");
        if (rules.SustainedDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(rules.SustainedDuration), "Sustained duration must be positive.");
        if (rules.MinimumReadings < 2)
            throw new ArgumentOutOfRangeException(nameof(rules.MinimumReadings),
                "Growth needs at least two readings; one reading never shows a trend.");
        if (!double.IsFinite(rules.NearHighestPercent) || rules.NearHighestPercent < 0 || rules.NearHighestPercent >= 100)
            throw new ArgumentOutOfRangeException(nameof(rules.NearHighestPercent), "Near-highest share must be at least 0 and below 100 percent.");
        if (rules.MaximumListed < 1)
            throw new ArgumentOutOfRangeException(nameof(rules.MaximumListed), "At least one process must be listable.");
    }

    private static ProcessGrowth? FindGrowth(
        IReadOnlyList<ProcessHistoryPoint> points, DateTimeOffset newestCapture, ProcessGrowthThresholds rules)
    {
        // The run must end at the newest capture: a process missing from it is not "still growing".
        if (points.Count == 0 || points[^1].Timestamp != newestCapture || points[^1].PrivateBytes is not { } latest)
            return null;

        var last = points.Count - 1;
        var first = last;
        ulong lowest = latest, highest = latest;
        while (first > 0 &&
               !ProcessHistory.StartsSegment(points[first - 1].Timestamp, points[first]) &&
               points[first - 1].PrivateBytes is { } earlier)
        {
            first--;
            lowest = Math.Min(lowest, earlier);
            highest = Math.Max(highest, earlier);
        }

        var count = last - first + 1;
        var duration = points[last].Timestamp - points[first].Timestamp;
        var start = points[first].PrivateBytes!.Value;
        if (count < rules.MinimumReadings || duration < rules.SustainedDuration || latest <= start) return null;
        if (latest - start < rules.MinimumRiseBytes) return null;
        if ((double)latest < start * (1 + rules.MinimumRisePercent / 100)) return null;
        if ((double)latest < highest * (1 - rules.NearHighestPercent / 100)) return null;

        return new ProcessGrowth(0, null, points[first].Timestamp, points[last].Timestamp, count,
            start, latest, lowest, highest);
    }
}
