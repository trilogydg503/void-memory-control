"""Patch 0050: show the rapid process growth caution in the Insights panel (ADR 0002 step 4c; no BUG).

- MemoryInsightKind.RapidProcessGrowth, ordered after the system cautions and before the cache note.
- InsightPanel.From takes the evaluated ProcessGrowth list (new Core/Insights/ProcessGrowth.cs) and
  lists at most MaximumListed processes in one amber item, largest rise first, plus "N more".
  The Quiet status also states the growth rule.
- ProcessTableViewModel evaluates growth after each new capture (UI thread, same history copy as
  the trend). MainViewModel merges it on each memory reading and when Growth changes.
- InsightPanelTests: the exact Quiet status now includes the growth sentence.
Read-only: nothing is closed, trimmed or changed. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
KIND = ROOT / "src/VoidMemoryControl.Core/Insights/MemoryInsight.cs"
PANEL = ROOT / "src/VoidMemoryControl.Core/Presentation/InsightPanel.cs"
TABLE = ROOT / "src/VoidMemoryControl.App/ViewModels/ProcessTableViewModel.cs"
MAIN = ROOT / "src/VoidMemoryControl.App/ViewModels/MainViewModel.cs"
PANEL_TESTS = ROOT / "tests/VoidMemoryControl.Tests/InsightPanelTests.cs"

EDITS = [
    (KIND,
     r"""    SustainedLowAvailable,

    /// <summary>A reassurance note, not a caution: Free is small because standby cache holds much of RAM.</summary>
""",
     r"""    SustainedLowAvailable,

    /// <summary>A caution about processes, not system memory: private bytes rose quickly (ADR 0002 step 4c).</summary>
    RapidProcessGrowth,

    /// <summary>A reassurance note, not a caution: Free is small because standby cache holds much of RAM.</summary>
"""),
    (PANEL,
     r"""using System.Globalization;
using VoidMemoryControl.Core.Insights;
""",
     r"""using System.Globalization;
using VoidMemoryControl.Core.Formatting;
using VoidMemoryControl.Core.Insights;
"""),
    (PANEL,
     r"""    public static InsightPanelReadout From(IReadOnlyList<MemoryHistoryPoint> points,
        MemoryInsightThresholds? thresholds = null, TimeZoneInfo? zone = null, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(points);
        var rules = thresholds ?? MemoryInsightThresholds.Default;
        zone ??= TimeZoneInfo.Local;
        provider ??= CultureInfo.CurrentCulture;

        // Evaluate first: it also validates the thresholds, even for empty history.
        var insights = MemoryInsightEvaluator.Evaluate(points, rules);
        if (points.Count == 0)
        {
            return InsightPanelReadout.Waiting;
        }

        if (insights.Count > 0)
        {
            var items = insights.Select(insight => Item(insight, zone, provider)).ToArray();
""",
     r"""    /// <param name="processGrowth">Result of <see cref="ProcessGrowthEvaluator.Evaluate"/> for the newest capture, if any.</param>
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
"""),
    (PANEL,
     r"""            $"{Percent(rules.CacheFreePercent, provider)} of RAM while Standby holds at least {Percent(rules.CacheStandbyPercent, provider)}.",
            []);
    }
""",
     r"""            $"{Percent(rules.CacheFreePercent, provider)} of RAM while Standby holds at least {Percent(rules.CacheStandbyPercent, provider)}. " +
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
"""),
    (TABLE,
     r"""using VoidMemoryControl.App.Commands;
using VoidMemoryControl.Core.Presentation;
""",
     r"""using VoidMemoryControl.App.Commands;
using VoidMemoryControl.Core.Insights;
using VoidMemoryControl.Core.Presentation;
"""),
    (TABLE,
     r"""    /// <summary>Identities retained in the bounded per-process history.</summary>
    public int TrackedProcesses => _history.TrackedCount;
""",
     r"""    /// <summary>Identities retained in the bounded per-process history.</summary>
    public int TrackedProcesses => _history.TrackedCount;

    /// <summary>Processes whose private bytes rose quickly, evaluated after each new capture (ADR 0002 step 4c).</summary>
    public IReadOnlyList<ProcessGrowth> Growth { get; private set; } = [];
"""),
    (TABLE,
     r"""            _snapshot = snapshot;
            _history.Add(snapshot);
            Rebuild();
""",
     r"""            _snapshot = snapshot;
            _history.Add(snapshot);
            Growth = ProcessGrowthEvaluator.Evaluate(snapshot, _history.GetPoints);
            Changed(nameof(Growth));
            Rebuild();
"""),
    (MAIN,
     r"""        RefreshMemoryCommand = new RelayCommand(RequestMemoryRefresh,
            () => _refreshMemory is not null && !_paused && !_refreshPending);
    }
""",
     r"""        RefreshMemoryCommand = new RelayCommand(RequestMemoryRefresh,
            () => _refreshMemory is not null && !_paused && !_refreshPending);
        Processes.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProcessTableViewModel.Growth)) UpdateInsights();
        };
    }
"""),
    (MAIN,
     r"""        HistoryPoints = _history.GetPoints();
        OnPropertyChanged(nameof(HistoryPoints));
        Insights = InsightPanel.From(HistoryPoints);
        OnPropertyChanged(nameof(Insights));
    }
""",
     r"""        HistoryPoints = _history.GetPoints();
        OnPropertyChanged(nameof(HistoryPoints));
        UpdateInsights();
    }

    // System rules over the chart history, plus the latest process growth result.
    private void UpdateInsights()
    {
        Insights = InsightPanel.From(HistoryPoints, processGrowth: Processes.Growth);
        OnPropertyChanged(nameof(Insights));
    }
"""),
    (PANEL_TESTS,
     r"""            "10 % of RAM while Standby holds at least 25 %.", panel.Status);
""",
     r"""            "10 % of RAM while Standby holds at least 25 %. A process caution appears when one process's private bytes " +
            "rise by at least 512.0 MiB and 50 % over 3 min.", panel.Status);
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
