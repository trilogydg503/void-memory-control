using System.Globalization;
using VoidMemoryControl.Core.Formatting;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Core.Presentation;

/// <summary>
/// Private-bytes trend for one process identity. <see cref="Vertices"/> are auto-scaled to that
/// process's own range (<see cref="ScaleLow"/>..<see cref="ScaleHigh"/>), so the labels must be shown.
/// </summary>
public sealed record ProcessTrendReadout(
    bool IsShown,
    string Summary,
    IReadOnlyList<TimelineVertex> Vertices,
    string ScaleLow,
    string ScaleHigh)
{
    /// <summary>No process selected.</summary>
    public static ProcessTrendReadout None { get; } = new(false, string.Empty, [], string.Empty, string.Empty);
}

/// <summary>Pure projection of a <see cref="ProcessHistory"/> line (ADR 0002 step 4). No clock or state.</summary>
public static class ProcessTrend
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    public const string NoIdentitySummary =
        "No trend: this process's creation time could not be read, so its readings cannot be tied to one process.";

    public const string Caption =
        "Auto-scaled to this process's own range, so small changes can look large. Growth alone does not mean a leak.";

    public static ProcessTrendReadout NoIdentity { get; } = new(true, NoIdentitySummary, [], string.Empty, string.Empty);

    public static ProcessTrendReadout From(IReadOnlyList<ProcessHistoryPoint> points, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        provider ??= CultureInfo.CurrentCulture;
        if (points.Count == 0)
            return new(true, "Collecting readings for this process. The first appears at the next inventory refresh.",
                [], string.Empty, string.Empty);

        var vertices = Project(points, out var low, out var high);
        var scaleLow = low is { } min ? ByteFormatter.Format(min, provider) : string.Empty;
        var scaleHigh = high is { } max ? ByteFormatter.Format(max, provider) : string.Empty;
        return new(true, Summarize(points, provider), vertices, scaleLow, scaleHigh);
    }

    private static string Summarize(IReadOnlyList<ProcessHistoryPoint> points, IFormatProvider provider)
    {
        if (points[^1].PrivateBytes is null)
            return "Private bytes are unavailable in the latest reading (for example, access was denied), so no trend is stated.";

        // The latest continuous run: same rule as the chart, values present throughout.
        var first = points.Count - 1;
        while (first > 0 && points[first - 1].PrivateBytes is not null &&
               !ProcessHistory.StartsSegment(points[first - 1].Timestamp, points[first]))
            first--;

        var count = points.Count - first;
        if (count < 2)
            return "Collecting readings for this process: 1 so far. A trend needs two or more readings in a row, about 5 s apart.";

        ulong lowest = ulong.MaxValue, highest = 0;
        for (var index = first; index < points.Count; index++)
        {
            var value = points[index].PrivateBytes!.Value;
            lowest = Math.Min(lowest, value);
            highest = Math.Max(highest, value);
        }

        var start = points[first].PrivateBytes!.Value;
        var latest = points[^1].PrivateBytes!.Value;
        var change = latest >= start
            ? "+" + ByteFormatter.Format(latest - start, provider)
            : "−" + ByteFormatter.Format(start - latest, provider);
        var duration = InsightPanel.FormatDuration(points[^1].Timestamp - points[first].Timestamp, provider);
        return $"Private bytes over {duration} ({count.ToString(provider)} readings): " +
            $"{ByteFormatter.Format(start, provider)} → {ByteFormatter.Format(latest, provider)} ({change}). " +
            $"Lowest {ByteFormatter.Format(lowest, provider)}, highest {ByteFormatter.Format(highest, provider)}.";
    }

    // X: time within the window, newest at the right edge. Y: 0.05..0.95 of this process's own range.
    private static TimelineVertex[] Project(IReadOnlyList<ProcessHistoryPoint> points, out ulong? low, out ulong? high)
    {
        var end = points[^1].Timestamp;
        var visible = new List<(ProcessHistoryPoint Point, bool Starts)>(points.Count);
        DateTimeOffset? previous = null;
        foreach (var point in points)
        {
            var age = end - point.Timestamp;
            if (age < TimeSpan.Zero || age > Window || point.PrivateBytes is null)
            {
                previous = null;
                continue;
            }

            visible.Add((point, ProcessHistory.StartsSegment(previous, point)));
            previous = point.Timestamp;
        }

        if (visible.Count == 0)
        {
            low = high = null;
            return [];
        }

        low = visible.Min(entry => entry.Point.PrivateBytes!.Value);
        high = visible.Max(entry => entry.Point.PrivateBytes!.Value);
        var range = (double)(high.Value - low.Value);
        var floor = low.Value;
        return visible.Select(entry =>
        {
            var age = end - entry.Point.Timestamp;
            var share = range == 0 ? 0.5 : (entry.Point.PrivateBytes!.Value - floor) / range;
            return new TimelineVertex(1 - age.TotalSeconds / Window.TotalSeconds, 0.95 - share * 0.9, entry.Starts);
        }).ToArray();
    }
}
