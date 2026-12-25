using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Core.Insights;

/// <summary>
/// Pure rules over retained system memory history (ADR 0002). An insight is reported only while its
/// condition holds for every reading of one continuous run that ends at the newest reading and lasts
/// at least the sustained duration. A single reading never produces an insight. Continuity is
/// <see cref="HistoryContinuity"/>, the same rule the charts use. Missing or inconsistent readings
/// end a run; they are never treated as zero. No clock, state, timers, process data or side effects.
/// </summary>
public static class MemoryInsightEvaluator
{
    public const string HighCommitTitle = "Commit has stayed near its limit";
    public const string HighCommitExplanation =
        "Commit utilization (used / current limit) stayed at or above the threshold in every reading of this period. " +
        "Commit is memory Windows has promised to back with RAM or pagefiles. Near the limit, new allocations can fail " +
        "unless Windows can grow a pagefile.";
    public const string HighCommitUncertainty =
        "Based only on this session's readings. The limit can rise when Windows grows a pagefile, which can end this " +
        "by itself. It does not show which app is responsible and is not a leak diagnosis.";
    public const string HighCommitMetric = "Commit utilization";
    public const string HighCommitSource = "GetPerformanceInfo (CommitTotal / CommitLimit)";

    public const string LowAvailableTitle = "Available memory has stayed low";
    public const string LowAvailableExplanation =
        "Available RAM (free memory plus standby cache) stayed at or below the threshold share of total RAM in every " +
        "reading of this period. With little available, Windows pages out or compresses more memory, which can slow " +
        "apps that need it back.";
    public const string LowAvailableUncertainty =
        "Based only on this session's readings. Low available memory alone does not prove a slowdown. It does not " +
        "show which app is responsible and is not a leak diagnosis.";
    public const string LowAvailableMetric = "Available";
    public const string LowAvailableSource = "GlobalMemoryStatusEx (ullAvailPhys / ullTotalPhys)";

    public const string NormalCacheTitle = "Small Free value is normal cache use";
    public const string NormalCacheExplanation =
        "Free memory stayed small while standby cache held a large share of RAM in every reading of this period. " +
        "Windows keeps recently used file and program data in standby and hands that RAM to apps immediately when " +
        "they need it. Standby counts as available, so this is normal use, not a shortage.";
    public const string NormalCacheUncertainty =
        "Based only on this session's readings. It describes how RAM is used, not how fast apps run, and does not " +
        "show which files are cached. High commit and low available memory are reported separately.";
    public const string NormalCacheMetric = "Standby (cache)";
    public const string NormalCacheSource =
        "PDH \\Memory page lists (Standby Cache Core/Normal Priority/Reserve Bytes, Free & Zero Page List Bytes) / " +
        "GlobalMemoryStatusEx (ullTotalPhys)";

    /// <summary>Evaluates history in sampling order (oldest first), as returned by <see cref="MemoryHistory.GetPoints"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A threshold is outside its documented range.</exception>
    public static IReadOnlyList<MemoryInsight> Evaluate(
        IReadOnlyList<MemoryHistoryPoint> points, MemoryInsightThresholds? thresholds = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        var rules = thresholds ?? MemoryInsightThresholds.Default;
        Validate(rules);

        var result = new List<MemoryInsight>(3);
        var highCommit = rules.HighCommitPercent;
        if (FindRun(points, CommitPercent, percent => percent >= highCommit, highCommit, rules) is { } commit)
        {
            result.Add(new MemoryInsight(MemoryInsightKind.SustainedHighCommit, HighCommitTitle,
                HighCommitExplanation, HighCommitUncertainty, HighCommitMetric, HighCommitSource, commit));
        }

        var lowAvailable = rules.LowAvailablePercent;
        if (FindRun(points, AvailablePercent, percent => percent <= lowAvailable, lowAvailable, rules) is { } available)
        {
            result.Add(new MemoryInsight(MemoryInsightKind.SustainedLowAvailable, LowAvailableTitle,
                LowAvailableExplanation, LowAvailableUncertainty, LowAvailableMetric, LowAvailableSource, available));
        }

        // Two-part rule: a reading counts only while Free is small, and then its standby share must be large.
        var freeCeiling = rules.CacheFreePercent;
        var standbyFloor = rules.CacheStandbyPercent;
        double? StandbyWhileFreeSmall(MemoryHistoryPoint point) =>
            CacheShares(point) is { } shares && shares.Free <= freeCeiling ? shares.Standby : null;
        if (FindRun(points, StandbyWhileFreeSmall, percent => percent >= standbyFloor, standbyFloor, rules) is { } cache)
        {
            // The run is contiguous and ends at the newest reading, so it is the last ReadingCount points.
            var free = points.Skip(points.Count - cache.ReadingCount)
                .Select(point => CacheShares(point)!.Value.Free).ToArray();
            result.Add(new MemoryInsight(MemoryInsightKind.NormalCacheUse, NormalCacheTitle, NormalCacheExplanation,
                NormalCacheUncertainty, NormalCacheMetric, NormalCacheSource, cache with
                {
                    CompanionThresholdPercent = freeCeiling,
                    CompanionLatestPercent = free[^1],
                    CompanionHighestPercent = free.Max(),
                }));
        }

        return result;
    }

    private static void Validate(MemoryInsightThresholds rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ValidatePercent(rules.HighCommitPercent, nameof(rules.HighCommitPercent));
        ValidatePercent(rules.LowAvailablePercent, nameof(rules.LowAvailablePercent));
        ValidatePercent(rules.CacheStandbyPercent, nameof(rules.CacheStandbyPercent));
        ValidatePercent(rules.CacheFreePercent, nameof(rules.CacheFreePercent));
        if (rules.SustainedDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(rules.SustainedDuration), "Sustained duration must be positive.");
        }

        if (rules.MinimumReadings < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(rules.MinimumReadings),
                "An insight needs at least two readings; one reading never proves a trend.");
        }
    }

    private static void ValidatePercent(double value, string name)
    {
        if (!double.IsFinite(value) || value <= 0 || value > 100)
        {
            throw new ArgumentOutOfRangeException(name, "Threshold percent must be greater than 0 and at most 100.");
        }
    }

    // Same validity rules as the commit chart: missing values, zero limit or used above limit are unusable.
    private static double? CommitPercent(MemoryHistoryPoint point) =>
        point is { CommitUsedBytes: { } used, CommitLimitBytes: { } limit } && limit != 0 && used <= limit
            ? used * 100.0 / limit
            : null;

    // Available is total - in use, exactly as retained in history (in use = total - ullAvailPhys).
    private static double? AvailablePercent(MemoryHistoryPoint point) =>
        point is { InUseBytes: { } inUse, TotalPhysicalBytes: { } total } && total != 0 && inUse <= total
            ? (total - inUse) * 100.0 / total
            : null;

    // Page lists (PDH) are read just after total (GlobalMemoryStatusEx). Parts larger than total are inconsistent.
    private static (double Standby, double Free)? CacheShares(MemoryHistoryPoint point) =>
        point is { StandbyBytes: { } standby, FreeBytes: { } free, TotalPhysicalBytes: { } total } &&
        total != 0 && (double)standby + free <= total
            ? (standby * 100.0 / total, free * 100.0 / total)
            : null;

    private static MemoryInsightEvidence? FindRun(
        IReadOnlyList<MemoryHistoryPoint> points,
        Func<MemoryHistoryPoint, double?> percentOf,
        Func<double, bool> meets,
        double threshold,
        MemoryInsightThresholds rules)
    {
        if (points.Count == 0)
        {
            return null;
        }

        var last = points.Count - 1;
        if (percentOf(points[last]) is not { } latest || !meets(latest))
        {
            return null;
        }

        var first = last;
        double lowest = latest, highest = latest;
        while (first > 0 &&
               !HistoryContinuity.StartsSegment(points[first - 1].Timestamp, points[first]) &&
               percentOf(points[first - 1]) is { } earlier && meets(earlier))
        {
            first--;
            lowest = Math.Min(lowest, earlier);
            highest = Math.Max(highest, earlier);
        }

        var count = last - first + 1;
        var duration = points[last].Timestamp - points[first].Timestamp;
        if (count < rules.MinimumReadings || duration < rules.SustainedDuration)
        {
            return null;
        }

        return new MemoryInsightEvidence(points[first].Timestamp, points[last].Timestamp, count, threshold,
            rules.SustainedDuration, lowest, highest, latest);
    }
}
