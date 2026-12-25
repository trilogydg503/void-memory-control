namespace VoidMemoryControl.Core.Insights;

/// <summary>What an insight describes. Declaration order is the display order.</summary>
public enum MemoryInsightKind
{
    SustainedHighCommit,
    SustainedLowAvailable,

    /// <summary>A caution about processes, not system memory: private bytes rose quickly (ADR 0002 step 4c).</summary>
    RapidProcessGrowth,

    /// <summary>A reassurance note, not a caution: Free is small because standby cache holds much of RAM.</summary>
    NormalCacheUse,
}

/// <summary>
/// An evidence-based observation about this session's recent system memory readings. It is not a
/// health score, a diagnosis or advice to close anything. The text is fixed per kind; the numbers
/// live in <see cref="Evidence"/> so presentation can format them for the reader's culture.
/// <see cref="Metric"/> names the card/chart that shows the same readings.
/// </summary>
public sealed record MemoryInsight(
    MemoryInsightKind Kind,
    string Title,
    string Explanation,
    string Uncertainty,
    string Metric,
    string Source,
    MemoryInsightEvidence Evidence);

/// <summary>
/// The readings behind an insight: one continuous run that ends at the newest reading, in which
/// every reading met the threshold. Percentages are per reading, each against that reading's own
/// denominator (commit limit or total RAM).
/// </summary>
public sealed record MemoryInsightEvidence(
    DateTimeOffset FirstReading,
    DateTimeOffset LatestReading,
    int ReadingCount,
    double ThresholdPercent,
    TimeSpan RequiredDuration,
    double LowestPercent,
    double HighestPercent,
    double LatestPercent)
{
    /// <summary>Time from the first to the latest reading of the run.</summary>
    public TimeSpan Duration => LatestReading - FirstReading;

    /// <summary>Second condition of a two-part rule (normal cache use: Free share of RAM); null otherwise.</summary>
    public double? CompanionThresholdPercent { get; init; }

    /// <summary>Companion value of the newest reading.</summary>
    public double? CompanionLatestPercent { get; init; }

    /// <summary>Highest companion value in the run: the reading closest to its "at or below" threshold.</summary>
    public double? CompanionHighestPercent { get; init; }
}

/// <summary>
/// Heuristic thresholds (ADR 0002). They are VMC defaults, not limits defined by Windows, and are
/// provisional until the operator reviews the insights UI.
/// </summary>
public sealed record MemoryInsightThresholds
{
    public static MemoryInsightThresholds Default { get; } = new();

    /// <summary>Commit used / current limit, in percent, at or above which a reading counts as high.</summary>
    public double HighCommitPercent { get; init; } = 90;

    /// <summary>Available / total physical RAM, in percent, at or below which a reading counts as low.</summary>
    public double LowAvailablePercent { get; init; } = 10;

    /// <summary>Standby / total physical RAM, in percent, at or above which cache counts as large (normal cache use).</summary>
    public double CacheStandbyPercent { get; init; } = 25;

    /// <summary>Free / total physical RAM, in percent, at or below which Free counts as small (normal cache use).</summary>
    public double CacheFreePercent { get; init; } = 10;

    /// <summary>Minimum time from the first to the latest reading of a qualifying run.</summary>
    public TimeSpan SustainedDuration { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Minimum readings in a qualifying run. At least two: one reading never yields an insight.</summary>
    public int MinimumReadings { get; init; } = 3;
}
