using System.Globalization;
using VoidMemoryControl.Core.Formatting;
using VoidMemoryControl.Core.Insights;
using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Core.Presentation;

/// <summary>Why the insights panel shows what it shows. Declaration order is evaluation priority after Waiting.</summary>
public enum InsightPanelState
{
    /// <summary>No reading yet.</summary>
    Waiting,
    /// <summary>At least one insight holds; listed in <see cref="InsightPanelReadout.Items"/>.</summary>
    Active,
    /// <summary>The newest reading has neither physical nor commit values.</summary>
    Unavailable,
    /// <summary>The current continuous run is shorter than the sustained duration or minimum count.</summary>
    Collecting,
    /// <summary>Enough continuous readings, and no rule holds.</summary>
    Quiet,
}

/// <summary>Display strings for one insight. Numbers are formatted for the reader's culture.</summary>
public sealed record InsightItemReadout(
    MemoryInsightKind Kind,
    string Title,
    string Evidence,
    string Explanation,
    string Uncertainty,
    string SourceTooltip)
{
    /// <summary>True for reassurance notes (normal cache use), false for cautions. Changes only the accent colour.</summary>
    public bool IsNote { get; init; }
}

/// <summary>Status line plus current insights. Items is empty unless the state is Active.</summary>
public sealed record InsightPanelReadout(InsightPanelState State, string Status, IReadOnlyList<InsightItemReadout> Items)
{
    public static InsightPanelReadout Waiting { get; } = new(InsightPanelState.Waiting, InsightPanel.WaitingStatus, []);
}

/// <summary>
/// Pure projection from retained history to the insights panel (ADR 0002, ARCHITECTURE §4g).
/// Evaluates the same history copy the charts draw. No clock, timers, state or process data.
/// </summary>
public static class InsightPanel
{
    public const string WaitingStatus = "Waiting for the first reading.";
    public const string UnavailableStatus =
        "The latest reading is unavailable, so no insight is shown. Insights resume after valid readings.";

    /// <param name="processGrowth">Result of <see cref="ProcessGrowthEvaluator.Evaluate"/> for the newest capture, if any.</param>
    public static InsightPanelReadout From(IReadOnlyList<MemoryHistoryPoint> points,
        MemoryInsightThresholds? thresholds = null, TimeZoneInfo? zone = null, IFormatProvider? provider = null,
        IReadOnlyList<ProcessGrowth>? processGrowth = null, ProcessGrowthThresholds? growthThresholds = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        var rules = thresholds ?? MemoryInsightThresholds.Default;
        var growthRules = growthThresholds ?? ProcessGrowthThresholds.Default;
        zone ??= TimeZoneInfo.Local;
        provider ??= CultureInfo.CurrentCulture;

        // Evaluate first: it also validates the thresholds, even for empty history.
        var insights = MemoryInsightEvaluator.Evaluate(points, rules);
        ProcessGrowthEvaluator.Validate(growthRules);
        if (points.Count == 0)
        {
            return InsightPanelReadout.Waiting;
        }

        var found = insights.Select(insight => Item(insight, zone, provider)).ToList();
        if (processGrowth is { Count: > 0 }) found.Add(GrowthItem(processGrowth, growthRules, zone, provider));
        if (found.Count > 0)
        {
            var items = found.OrderBy(item => item.Kind).ToArray();
            var status = items.Length == 1
                ? "1 insight from this session's readings. It describes what was measured, not a fault."
                : $"{items.Length.ToString(provider)} insights from this session's readings. They describe what was measured, not a fault.";
            return new InsightPanelReadout(InsightPanelState.Active, status, items);
        }

        var newest = points[^1];
        if (newest.InUseBytes is null && newest.CommitUsedBytes is null)
        {
            return new InsightPanelReadout(InsightPanelState.Unavailable, UnavailableStatus, []);
        }

        var first = LatestSegmentStart(points);
        var run = newest.Timestamp - points[first].Timestamp;
        if (run < rules.SustainedDuration || points.Count - first < rules.MinimumReadings)
        {
            return new InsightPanelReadout(InsightPanelState.Collecting,
                $"Collecting readings. Insights need {FormatDuration(rules.SustainedDuration, provider)} of continuous " +
                $"readings; the current run has {FormatDuration(run, provider)}. Pauses and interval changes start a new run.",
                []);
        }

        return new InsightPanelReadout(InsightPanelState.Quiet,
            $"No insight right now. One appears when commit stays at or above {Percent(rules.HighCommitPercent, provider)} " +
            $"of its limit, or available memory stays at or below {Percent(rules.LowAvailablePercent, provider)} of total RAM, " +
            $"for {FormatDuration(rules.SustainedDuration, provider)}. A cache note appears when Free stays at or below " +
            $"{Percent(rules.CacheFreePercent, provider)} of RAM while Standby holds at least {Percent(rules.CacheStandbyPercent, provider)}. " +
            $"A process caution appears when one process's private bytes rise by at least {ByteFormatter.Format(growthRules.MinimumRiseBytes, provider)} " +
            $"and {Percent(growthRules.MinimumRisePercent, provider)} over {FormatDuration(growthRules.SustainedDuration, provider)}.",
            []);
    }

    private static InsightItemReadout GrowthItem(IReadOnlyList<ProcessGrowth> growth, ProcessGrowthThresholds rules,
        TimeZoneInfo zone, IFormatProvider provider)
    {
        var lines = new List<string>
        {
            $"Private bytes up at least {ByteFormatter.Format(rules.MinimumRiseBytes, provider)} and " +
            $"{Percent(rules.MinimumRisePercent, provider)} over {FormatDuration(rules.SustainedDuration, provider)} or more, " +
            $"latest within {Percent(rules.NearHighestPercent, provider)} of the highest:",
        };
        foreach (var process in growth.Take(rules.MaximumListed))
        {
            var since = TimeZoneInfo.ConvertTime(process.FirstReading, zone).ToString("HH:mm:ss", provider);
            var share = process.FirstBytes == 0 ? string.Empty
                : ", +" + (process.RiseBytes * 100.0 / process.FirstBytes).ToString("0", provider) + " %";
            lines.Add($"• {process.ExecutableName ?? "Name unavailable"} (PID {process.ProcessId.ToString(provider)}): " +
                $"{ByteFormatter.Format(process.FirstBytes, provider)} → {ByteFormatter.Format(process.LatestBytes, provider)} " +
                $"(+{ByteFormatter.Format(process.RiseBytes, provider)}{share}) over {FormatDuration(process.Duration, provider)} " +
                $"({process.ReadingCount.ToString(provider)} readings since {since}); highest {ByteFormatter.Format(process.HighestBytes, provider)}.");
        }

        var more = growth.Count - rules.MaximumListed;
        if (more > 0)
            lines.Add(more == 1 ? "1 more process is not listed." : $"{more.ToString(provider)} more processes are not listed.");

        var tooltip = "Shown in the process table's Private bytes column and the selected process's trend. " +
            $"Source: {ProcessGrowthEvaluator.Source}. Per-process numbers are not additive to system totals. " +
            "Thresholds are VMC heuristics, not Windows limits.";
        return new InsightItemReadout(MemoryInsightKind.RapidProcessGrowth, ProcessGrowthEvaluator.Title,
            string.Join(Environment.NewLine, lines), ProcessGrowthEvaluator.Explanation, ProcessGrowthEvaluator.Uncertainty, tooltip);
    }

    /// <summary>Whole seconds, minutes or hours, for example "45 s", "2 min 5 s", "1 h 3 min". Truncates.</summary>
    public static string FormatDuration(TimeSpan duration, IFormatProvider? provider = null)
    {
        provider ??= CultureInfo.CurrentCulture;
        var seconds = Math.Max(0L, (long)Math.Floor(duration.TotalSeconds));
        string N(long value) => value.ToString(provider);
        if (seconds < 60) return $"{N(seconds)} s";
        if (seconds < 3600) return seconds % 60 == 0 ? $"{N(seconds / 60)} min" : $"{N(seconds / 60)} min {N(seconds % 60)} s";
        var minutes = seconds / 60;
        return minutes % 60 == 0 ? $"{N(minutes / 60)} h" : $"{N(minutes / 60)} h {N(minutes % 60)} min";
    }

    private static InsightItemReadout Item(MemoryInsight insight, TimeZoneInfo zone, IFormatProvider provider)
    {
        var evidence = insight.Evidence;
        var since = TimeZoneInfo.ConvertTime(evidence.FirstReading, zone).ToString("HH:mm:ss", provider);
        var run = $"for {FormatDuration(evidence.Duration, provider)} " +
            $"({evidence.ReadingCount.ToString(provider)} readings since {since}).";
        var range = $"{OneDecimal(evidence.LatestPercent, provider)}, lowest {OneDecimal(evidence.LowestPercent, provider)}, " +
            $"highest {OneDecimal(evidence.HighestPercent, provider)}";
        var (evidenceText, shownIn) = insight.Kind switch
        {
            MemoryInsightKind.SustainedHighCommit => (
                $"At or above {Percent(evidence.ThresholdPercent, provider)} {run} Latest {range}.",
                "Shown in the Commit utilization card and chart."),
            MemoryInsightKind.SustainedLowAvailable => (
                $"At or below {Percent(evidence.ThresholdPercent, provider)} {run} Latest {range}.",
                "Shown in the Available card; the In use chart shows the rest of total RAM."),
            _ => (
                $"Standby at or above {Percent(evidence.ThresholdPercent, provider)} of RAM and Free at or below " +
                $"{Percent(evidence.CompanionThresholdPercent ?? 0, provider)} {run} Standby latest {range}; " +
                $"Free latest {OneDecimal(evidence.CompanionLatestPercent ?? 0, provider)}, " +
                $"highest {OneDecimal(evidence.CompanionHighestPercent ?? 0, provider)}.",
                "Shown in the Standby (cache) and Free cards."),
        };
        var tooltip = $"{shownIn} Source: {insight.Source}. Each reading uses its own denominator. " +
            "Thresholds are VMC heuristics, not Windows limits.";
        return new InsightItemReadout(insight.Kind, insight.Title, evidenceText, insight.Explanation,
            insight.Uncertainty, tooltip) { IsNote = insight.Kind == MemoryInsightKind.NormalCacheUse };
    }

    private static string Percent(double value, IFormatProvider provider) => value.ToString("0.##", provider) + " %";

    private static string OneDecimal(double value, IFormatProvider provider) => value.ToString("0.0", provider) + " %";

    // Time continuity only (values are not checked): the run the next insight could grow from.
    private static int LatestSegmentStart(IReadOnlyList<MemoryHistoryPoint> points)
    {
        var first = points.Count - 1;
        while (first > 0 && !HistoryContinuity.StartsSegment(points[first - 1].Timestamp, points[first]))
        {
            first--;
        }

        return first;
    }
}
