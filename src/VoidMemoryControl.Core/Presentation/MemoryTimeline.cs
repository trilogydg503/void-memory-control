using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Core.Presentation;

/// <summary>A normalized plot position (0..1) with explicit line breaks.</summary>
public readonly record struct TimelineVertex(double X, double Y, bool StartsSegment);

/// <summary>Pure chart projection; missing readings and sampling pauses never become interpolated data.</summary>
public static class MemoryTimeline
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Projects physical use against total RAM (bottom=0%, top=100%).
    /// The newest sample anchors the right edge; only the preceding five minutes are shown.
    /// </summary>
    public static TimelineVertex[] Project(IReadOnlyList<MemoryHistoryPoint> points) =>
        Project(points, static point => (point.InUseBytes, point.TotalPhysicalBytes));

    /// <summary>
    /// Projects commit used against each sample's own commit limit (bottom=0%, top=100%).
    /// Uses the same time window and segment rules as the physical timeline.
    /// </summary>
    public static TimelineVertex[] ProjectCommit(IReadOnlyList<MemoryHistoryPoint> points) =>
        Project(points, static point => (point.CommitUsedBytes, point.CommitLimitBytes));

    // Missing or inconsistent sources break the line; HistoryContinuity decides time breaks (shared with insights).
    private static TimelineVertex[] Project(IReadOnlyList<MemoryHistoryPoint> points,
        Func<MemoryHistoryPoint, (ulong? Used, ulong? Limit)> selectBytes)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
        {
            return [];
        }

        var end = points[^1].Timestamp;
        var result = new List<TimelineVertex>(points.Count);
        DateTimeOffset? previous = null;

        foreach (var point in points)
        {
            var age = end - point.Timestamp;
            var (usedBytes, limitBytes) = selectBytes(point);
            if (age < TimeSpan.Zero || age > Window ||
                usedBytes is not { } used || limitBytes is not { } limit ||
                limit == 0 || used > limit)
            {
                previous = null;
                continue;
            }

            var startsSegment = HistoryContinuity.StartsSegment(previous, point);
            result.Add(new TimelineVertex(
                1 - age.TotalSeconds / Window.TotalSeconds,
                1 - (double)used / limit,
                startsSegment));
            previous = point.Timestamp;
        }

        return result.ToArray();
    }
}
