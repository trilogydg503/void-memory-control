namespace VoidMemoryControl.Core.Memory;

/// <summary>
/// The one rule for whether a history reading continues the previous valid reading. The timelines
/// and the insights share it, so a "sustained" run is exactly one unbroken chart segment.
/// </summary>
public static class HistoryContinuity
{
    /// <summary>A gap longer than this many configured sampling intervals breaks continuity.</summary>
    public const double MaximumGapIntervals = 2.5;

    /// <summary>
    /// True when <paramref name="point"/> starts a new segment: there is no previous valid reading,
    /// the point carries an explicit boundary (interval change, pause/resume), its time is equal to or
    /// earlier than the previous reading, or the gap exceeds <see cref="MaximumGapIntervals"/> of the
    /// point's own interval. Points without a recorded cadence use <see cref="PeriodicSampler.DefaultInterval"/>.
    /// </summary>
    public static bool StartsSegment(DateTimeOffset? previous, MemoryHistoryPoint point)
    {
        if (point.BreakBefore || previous is not { } prior)
        {
            return true;
        }

        var gap = point.Timestamp - prior;
        var interval = point.SamplingInterval ?? PeriodicSampler.DefaultInterval;
        return gap <= TimeSpan.Zero || interval <= TimeSpan.Zero ||
            gap.TotalSeconds > interval.TotalSeconds * MaximumGapIntervals;
    }
}
