"""Patch 0044: "normal cached use" insight (ADR 0002 increment 3b; no BUG).

History points now keep standby and free bytes (null when the page-list source failed).
MemoryInsightEvaluator adds NormalCacheUse: every reading of the continuous run ending at the
newest reading has Free <= CacheFreePercent (10) and Standby >= CacheStandbyPercent (25) of
total RAM, for the usual sustained duration and minimum readings. Evidence carries the Free
values as companion numbers. The panel formats it, marks it IsNote, and MainWindow gives notes
a teal accent instead of the amber caution accent. The quiet status mentions the cache note,
so the existing quiet-status test expectation is updated. Provisional thresholds.
Uses the shared runner from patch 0002 (all anchors validated before any write).
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
POINT = ROOT / "src/VoidMemoryControl.Core/Memory/MemoryHistoryPoint.cs"
HISTORY = ROOT / "src/VoidMemoryControl.Core/Memory/MemoryHistory.cs"
MODEL = ROOT / "src/VoidMemoryControl.Core/Insights/MemoryInsight.cs"
RULES = ROOT / "src/VoidMemoryControl.Core/Insights/MemoryInsightEvaluator.cs"
PANEL = ROOT / "src/VoidMemoryControl.Core/Presentation/InsightPanel.cs"
XAML = ROOT / "src/VoidMemoryControl.App/MainWindow.xaml"
PANEL_TESTS = ROOT / "tests/VoidMemoryControl.Tests/InsightPanelTests.cs"

EDITS = [
    # --- History -------------------------------------------------------------------------------
    (POINT,
     r"""    TimeSpan? SamplingInterval = null,
    bool BreakBefore = false);
""",
     r"""    TimeSpan? SamplingInterval = null,
    bool BreakBefore = false,
    ulong? StandbyBytes = null,
    ulong? FreeBytes = null);
"""),
    (HISTORY,
     r"""            samplingInterval,
            breakBefore);
""",
     r"""            samplingInterval,
            breakBefore,
            snapshot.PageLists?.StandbyBytes,
            snapshot.PageLists?.FreeBytes);
"""),

    # --- Model ---------------------------------------------------------------------------------
    (MODEL,
     r"""    SustainedLowAvailable,
}
""",
     r"""    SustainedLowAvailable,

    /// <summary>A reassurance note, not a caution: Free is small because standby cache holds much of RAM.</summary>
    NormalCacheUse,
}
"""),
    (MODEL,
     r"""    public TimeSpan Duration => LatestReading - FirstReading;
}
""",
     r"""    public TimeSpan Duration => LatestReading - FirstReading;

    /// <summary>Second condition of a two-part rule (normal cache use: Free share of RAM); null otherwise.</summary>
    public double? CompanionThresholdPercent { get; init; }

    /// <summary>Companion value of the newest reading.</summary>
    public double? CompanionLatestPercent { get; init; }

    /// <summary>Highest companion value in the run: the reading closest to its "at or below" threshold.</summary>
    public double? CompanionHighestPercent { get; init; }
}
"""),
    (MODEL,
     r"""    public double LowAvailablePercent { get; init; } = 10;
""",
     r"""    public double LowAvailablePercent { get; init; } = 10;

    /// <summary>Standby / total physical RAM, in percent, at or above which cache counts as large (normal cache use).</summary>
    public double CacheStandbyPercent { get; init; } = 25;

    /// <summary>Free / total physical RAM, in percent, at or below which Free counts as small (normal cache use).</summary>
    public double CacheFreePercent { get; init; } = 10;
"""),

    # --- Rules ---------------------------------------------------------------------------------
    (RULES,
     r"""    public const string LowAvailableSource = "GlobalMemoryStatusEx (ullAvailPhys / ullTotalPhys)";
""",
     r"""    public const string LowAvailableSource = "GlobalMemoryStatusEx (ullAvailPhys / ullTotalPhys)";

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
"""),
    (RULES,
     r"""        var result = new List<MemoryInsight>(2);
""",
     r"""        var result = new List<MemoryInsight>(3);
"""),
    (RULES,
     r"""                LowAvailableExplanation, LowAvailableUncertainty, LowAvailableMetric, LowAvailableSource, available));
        }

        return result;
""",
     r"""                LowAvailableExplanation, LowAvailableUncertainty, LowAvailableMetric, LowAvailableSource, available));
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
"""),
    (RULES,
     r"""        ValidatePercent(rules.LowAvailablePercent, nameof(rules.LowAvailablePercent));
""",
     r"""        ValidatePercent(rules.LowAvailablePercent, nameof(rules.LowAvailablePercent));
        ValidatePercent(rules.CacheStandbyPercent, nameof(rules.CacheStandbyPercent));
        ValidatePercent(rules.CacheFreePercent, nameof(rules.CacheFreePercent));
"""),
    (RULES,
     r"""            ? (total - inUse) * 100.0 / total
            : null;
""",
     r"""            ? (total - inUse) * 100.0 / total
            : null;

    // Page lists (PDH) are read just after total (GlobalMemoryStatusEx). Parts larger than total are inconsistent.
    private static (double Standby, double Free)? CacheShares(MemoryHistoryPoint point) =>
        point is { StandbyBytes: { } standby, FreeBytes: { } free, TotalPhysicalBytes: { } total } &&
        total != 0 && (double)standby + free <= total
            ? (standby * 100.0 / total, free * 100.0 / total)
            : null;
"""),

    # --- Panel ---------------------------------------------------------------------------------
    (PANEL,
     r"""    string Uncertainty,
    string SourceTooltip);
""",
     r"""    string Uncertainty,
    string SourceTooltip)
{
    /// <summary>True for reassurance notes (normal cache use), false for cautions. Changes only the accent colour.</summary>
    public bool IsNote { get; init; }
}
"""),
    (PANEL,
     r"""            $"for {FormatDuration(rules.SustainedDuration, provider)}.",
            []);
""",
     r"""            $"for {FormatDuration(rules.SustainedDuration, provider)}. A cache note appears when Free stays at or below " +
            $"{Percent(rules.CacheFreePercent, provider)} of RAM while Standby holds at least {Percent(rules.CacheStandbyPercent, provider)}.",
            []);
"""),
    (PANEL,
     r"""        var evidence = insight.Evidence;
        var comparison = insight.Kind == MemoryInsightKind.SustainedHighCommit ? "At or above" : "At or below";
        var since = TimeZoneInfo.ConvertTime(evidence.FirstReading, zone).ToString("HH:mm:ss", provider);
        var evidenceText =
            $"{comparison} {Percent(evidence.ThresholdPercent, provider)} for {FormatDuration(evidence.Duration, provider)} " +
            $"({evidence.ReadingCount.ToString(provider)} readings since {since}). " +
            $"Latest {OneDecimal(evidence.LatestPercent, provider)}, lowest {OneDecimal(evidence.LowestPercent, provider)}, " +
            $"highest {OneDecimal(evidence.HighestPercent, provider)}.";
        var shownIn = insight.Kind == MemoryInsightKind.SustainedHighCommit
            ? "Shown in the Commit utilization card and chart."
            : "Shown in the Available card; the In use chart shows the rest of total RAM.";
        var tooltip = $"{shownIn} Source: {insight.Source}. Each reading uses its own denominator. " +
            "The threshold is a VMC heuristic, not a Windows limit.";
        return new InsightItemReadout(insight.Kind, insight.Title, evidenceText, insight.Explanation,
            insight.Uncertainty, tooltip);
""",
     r"""        var evidence = insight.Evidence;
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
"""),

    # --- Accent colour -------------------------------------------------------------------------
    (XAML,
     r"""                                <Border BorderBrush="#E0A040" BorderThickness="3,0,0,0" Padding="10,4" Margin="0,8,0,0"
                                        Background="Transparent" ToolTip="{Binding SourceTooltip}">
""",
     r"""                                <Border BorderThickness="3,0,0,0" Padding="10,4" Margin="0,8,0,0"
                                        Background="Transparent" ToolTip="{Binding SourceTooltip}">
                                    <Border.Style>
                                        <Style TargetType="Border">
                                            <Setter Property="BorderBrush" Value="#E0A040" />
                                            <Style.Triggers>
                                                <DataTrigger Binding="{Binding IsNote}" Value="True">
                                                    <Setter Property="BorderBrush" Value="#4FB0C6" />
                                                </DataTrigger>
                                            </Style.Triggers>
                                        </Style>
                                    </Border.Style>
"""),

    # --- Existing test: quiet status now names the cache note ----------------------------------
    (PANEL_TESTS,
     r"""            "memory stays at or below 10 % of total RAM, for 1 min.", panel.Status);
""",
     r"""            "memory stays at or below 10 % of total RAM, for 1 min. A cache note appears when Free stays at or below " +
            "10 % of RAM while Standby holds at least 25 %.", panel.Status);
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
