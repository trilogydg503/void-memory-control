using System.ComponentModel;
using System.Globalization;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Insights;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Tests;

/// <summary>ADR 0002 step 4c: rapid per-process growth. Synthetic captures only; UTC and invariant culture.</summary>
[TestClass]
public sealed class ProcessGrowthInsightTests
{
    private const ulong MiB = 1024 * 1024;
    private static readonly DateTimeOffset Start = new(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Born = Start.AddHours(-1);
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // 37 captures 5 s apart span exactly 3 minutes.
    private const int ThreeMinutes = 37;

    // --- Rule --------------------------------------------------------------------------------

    [TestMethod]
    public void SteadyRiseOverThreeMinutes_IsReportedWithItsRun()
    {
        var growth = Evaluate(ThreeMinutes, i => 1024 + (ulong)i * 1024 / 36).Single();

        Assert.AreEqual(10u, growth.ProcessId);
        Assert.AreEqual("app10.exe", growth.ExecutableName);
        Assert.AreEqual(Start, growth.FirstReading);
        Assert.AreEqual(Start.AddMinutes(3), growth.LatestReading);
        Assert.AreEqual(ThreeMinutes, growth.ReadingCount);
        Assert.AreEqual(1024 * MiB, growth.FirstBytes);
        Assert.AreEqual(2048 * MiB, growth.LatestBytes);
        Assert.AreEqual(1024 * MiB, growth.RiseBytes);
        Assert.AreEqual(1024 * MiB, growth.LowestBytes);
        Assert.AreEqual(2048 * MiB, growth.HighestBytes);
    }

    [TestMethod]
    public void RunShorterThanThreeMinutes_IsNotReported() =>
        Assert.IsEmpty(Evaluate(ThreeMinutes - 1, i => 1024 + (ulong)i * 64));

    [TestMethod]
    [DataRow(1024UL, 1535UL, DisplayName = "Rise 511 MiB is below 512 MiB")]
    [DataRow(2048UL, 3000UL, DisplayName = "Rise 952 MiB is only 46 %")]
    [DataRow(2048UL, 2048UL, DisplayName = "Flat")]
    [DataRow(2048UL, 1024UL, DisplayName = "Falling")]
    public void TooSmallFlatOrFalling_IsNotReported(ulong fromMiB, ulong toMiB) =>
        Assert.IsEmpty(Evaluate(ThreeMinutes, i => i == ThreeMinutes - 1 ? toMiB : fromMiB));

    [TestMethod]
    public void ExactlyAtBothThresholds_IsReported() =>
        Assert.HasCount(1, Evaluate(ThreeMinutes, i => i == ThreeMinutes - 1 ? 1536UL : 1024UL));

    [TestMethod]
    public void SpikeThatFellBack_IsNotReported_UntilLatestIsNearTheHighest()
    {
        // Rose 1 → 3 GiB, now back at 2 GiB: more than 10 % below the highest.
        Assert.IsEmpty(Evaluate(ThreeMinutes, i => i == 20 ? 3072UL : i == ThreeMinutes - 1 ? 2048UL : 1024UL));
        // Within 10 % of the highest (2800 ≥ 0.9 × 3072).
        Assert.HasCount(1, Evaluate(ThreeMinutes, i => i == 20 ? 3072UL : i == ThreeMinutes - 1 ? 2800UL : 1024UL));
    }

    [TestMethod]
    public void GapLongerThanTwelvePointFiveSeconds_StartsANewRun()
    {
        // A 15 s gap after capture 10 leaves a run of 2 min 25 s at the end.
        Assert.IsEmpty(Evaluate(ThreeMinutes + 3, i => 1024 + (ulong)i * 40, secondOf: i => i * 5 + (i > 10 ? 10 : 0)));
    }

    [TestMethod]
    public void MissingValue_BreaksTheRunAndIsNeverReadAsZero()
    {
        // Unavailable at capture 5: the run restarts after it and is too short.
        Assert.IsEmpty(Evaluate(ThreeMinutes, i => i == 5 ? null : 1024 + (ulong)i * 64));
        // Unavailable now: nothing to report.
        Assert.IsEmpty(Evaluate(ThreeMinutes, i => i == ThreeMinutes - 1 ? null : 1024 + (ulong)i * 64));
    }

    [TestMethod]
    public void RunMustEndAtTheNewestCapture()
    {
        var latest = new ProcessInventorySnapshot(Start.AddMinutes(4), [Reading(10, 4096)], []);
        var stale = Enumerable.Range(0, ThreeMinutes)
            .Select(i => new ProcessHistoryPoint(Start.AddSeconds(i * 5), null, (1024 + (ulong)i * 64) * MiB)).ToArray();

        Assert.IsEmpty(ProcessGrowthEvaluator.Evaluate(latest, _ => stale));
    }

    [TestMethod]
    public void ProcessWithoutCreationTime_IsNeverEvaluated()
    {
        var history = new ProcessHistory();
        ProcessInventorySnapshot? latest = null;
        for (var i = 0; i < ThreeMinutes; i++)
        {
            latest = new ProcessInventorySnapshot(Start.AddSeconds(i * 5),
                [new ProcessReading(12, "app12.exe", null, (1024 + (ulong)i * 64) * MiB, null, null, [])], []);
            history.Add(latest);
        }

        var asked = 0;
        Assert.IsEmpty(ProcessGrowthEvaluator.Evaluate(latest!, identity => { asked++; return history.GetPoints(identity); }));
        Assert.AreEqual(0, asked);
    }

    [TestMethod]
    public void SeveralProcesses_AreOrderedByLargestRiseThenPid()
    {
        var rises = new Dictionary<uint, ulong> { [10] = 600, [20] = 900, [30] = 900, [40] = 100, [50] = 2000 };

        var growth = Evaluate(ThreeMinutes, rises.Keys.ToArray(), (i, pid) => i == ThreeMinutes - 1 ? 1000 + rises[pid] : 1000);

        CollectionAssert.AreEqual(new uint[] { 50, 20, 30, 10 }, growth.Select(g => g.ProcessId).ToArray());
    }

    [TestMethod]
    public void InvalidThresholds_AreRejected()
    {
        var latest = new ProcessInventorySnapshot(Start, [], []);
        ProcessGrowthThresholds[] invalid =
        [
            new() { MinimumRiseBytes = 0 }, new() { MinimumRisePercent = 0 }, new() { MinimumRisePercent = double.NaN },
            new() { SustainedDuration = TimeSpan.Zero }, new() { MinimumReadings = 1 }, new() { NearHighestPercent = -1 },
            new() { NearHighestPercent = 100 }, new() { MaximumListed = 0 },
        ];
        foreach (var rules in invalid)
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProcessGrowthEvaluator.Evaluate(latest, _ => [], rules), rules.ToString());
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => InsightPanel.From([], growthThresholds: rules), rules.ToString());
        }
    }

    // --- Panel -------------------------------------------------------------------------------

    [TestMethod]
    public void Panel_ShowsOneCautionWithFormattedEvidence()
    {
        var growth = Evaluate(ThreeMinutes, i => 1024 + (ulong)i * 1024 / 36);

        var panel = Panel(QuietHistory(), growth);

        Assert.AreEqual(InsightPanelState.Active, panel.State);
        Assert.AreEqual("1 insight from this session's readings. It describes what was measured, not a fault.", panel.Status);
        var item = panel.Items.Single();
        Assert.AreEqual(MemoryInsightKind.RapidProcessGrowth, item.Kind);
        Assert.IsFalse(item.IsNote, "Rapid growth is a caution (amber), not a note.");
        Assert.AreEqual(ProcessGrowthEvaluator.Title, item.Title);
        Assert.AreEqual(string.Join(Environment.NewLine,
            "Private bytes up at least 512.0 MiB and 50 % over 3 min or more, latest within 10 % of the highest:",
            "• app10.exe (PID 10): 1.0 GiB → 2.0 GiB (+1.0 GiB, +100 %) over 3 min (37 readings since 10:00:00); highest 2.0 GiB."),
            item.Evidence);
        Assert.AreEqual(ProcessGrowthEvaluator.Explanation, item.Explanation);
        Assert.AreEqual(ProcessGrowthEvaluator.Uncertainty, item.Uncertainty);
        StringAssert.StartsWith(item.SourceTooltip, "Shown in the process table's Private bytes column");
        StringAssert.Contains(item.SourceTooltip, "not additive to system totals");
    }

    [TestMethod]
    public void Panel_ListsAtMostThreeAndCountsTheRest()
    {
        uint[] pids = [10, 20, 30, 40, 50];
        var growth = Evaluate(ThreeMinutes, pids, (i, pid) => i == ThreeMinutes - 1 ? 1000 + 600 + pid : 1000);

        var lines = Panel(QuietHistory(), growth).Items.Single().Evidence.Split(Environment.NewLine);

        Assert.HasCount(5, lines);
        StringAssert.StartsWith(lines[1], "• app50.exe (PID 50)");
        StringAssert.StartsWith(lines[3], "• app30.exe (PID 30)");
        Assert.AreEqual("2 more processes are not listed.", lines[4]);
        Assert.AreEqual("1 more process is not listed.",
            Panel(QuietHistory(), growth.Take(4).ToArray()).Items.Single().Evidence.Split(Environment.NewLine)[^1]);
    }

    [TestMethod]
    public void Panel_UnavailableNameAndZeroStartAreStatedHonestly()
    {
        var growth = new[] { new ProcessGrowth(7, null, Start, Start.AddMinutes(3), 37, 0, 600 * MiB, 0, 600 * MiB) };

        var line = Panel(QuietHistory(), growth).Items.Single().Evidence.Split(Environment.NewLine)[1];

        Assert.AreEqual("• Name unavailable (PID 7): 0 B → 600.0 MiB (+600.0 MiB) over 3 min (37 readings since 10:00:00); " +
            "highest 600.0 MiB.", line);
    }

    [TestMethod]
    public void Panel_OrdersGrowthAfterSystemCautionsAndBeforeTheCacheNote()
    {
        var growth = Evaluate(ThreeMinutes, i => 1024 + (ulong)i * 1024 / 36);
        // Commit 95 % and available 5 % with standby 30 % / free 2 % in every reading for 90 s.
        var points = Enumerable.Range(0, 91).Select(s => new MemoryHistoryPoint(Start.AddSeconds(s), 950, 1000, 950, 1000,
            StandbyBytes: 300, FreeBytes: 20)).ToArray();

        var kinds = Panel(points, growth).Items.Select(item => item.Kind).ToArray();

        CollectionAssert.AreEqual(new[]
        {
            MemoryInsightKind.SustainedHighCommit, MemoryInsightKind.SustainedLowAvailable,
            MemoryInsightKind.RapidProcessGrowth, MemoryInsightKind.NormalCacheUse,
        }, kinds);
    }

    [TestMethod]
    public void Panel_UsesTheReadersCulture()
    {
        var growth = Evaluate(ThreeMinutes, i => 1024 + (ulong)i * 1024 / 36);

        var panel = InsightPanel.From(QuietHistory(), zone: TimeZoneInfo.Utc, provider: CultureInfo.GetCultureInfo("de-DE"),
            processGrowth: growth);

        StringAssert.Contains(panel.Items.Single().Evidence, "1,0 GiB → 2,0 GiB (+1,0 GiB, +100 %)");
        StringAssert.Contains(InsightPanel.From(QuietHistory(), provider: CultureInfo.GetCultureInfo("de-DE")).Status,
            "at least 512,0 MiB and 50 %");
    }

    [TestMethod]
    public void Panel_WithoutGrowthOrReadings_IsUnchanged()
    {
        Assert.AreEqual(InsightPanelState.Quiet, Panel(QuietHistory(), []).State);
        var growth = Evaluate(ThreeMinutes, i => 1024 + (ulong)i * 1024 / 36);
        Assert.AreSame(InsightPanelReadout.Waiting, Panel([], growth), "No system reading yet: still waiting.");
    }

    [TestMethod]
    public void Wording_MakesNoLeakVerdictBoostOrActionClaims()
    {
        var growth = Evaluate(ThreeMinutes, i => 1024 + (ulong)i * 1024 / 36);
        var item = Panel(QuietHistory(), growth).Items.Single();
        var text = string.Join(' ', item.Title, item.Evidence, item.Explanation, item.Uncertainty, item.SourceTooltip,
            Panel(QuietHistory(), []).Status).ToLowerInvariant();

        StringAssert.Contains(text, "not a leak");
        foreach (var word in new[] { "freed", "free up", "optimi", "boost", "health", "saving", "clean", "kill", "fix",
                     "close", "end task", "terminate", "should", "leaking", "is a leak" })
            Assert.DoesNotContain(word, text, $"'{word}' in: {text}");
    }

    // --- View models -------------------------------------------------------------------------

    [TestMethod]
    public void ViewModels_EvaluateAfterEachCaptureAndShowTheCaution()
    {
        var main = new MainViewModel();
        var notified = new List<string?>();
        ((INotifyPropertyChanged)main).PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        for (var second = 0; second <= 60; second++)
            main.Apply(new MemorySnapshot(Start.AddSeconds(second), new PhysicalMemory(1000, 500, 50), new CommitCharge(500, 1000), []));
        Assert.AreEqual(InsightPanelState.Quiet, main.Insights.State);
        notified.Clear();

        for (var i = 0; i < ThreeMinutes; i++)
        {
            main.Processes.Apply(new ProcessRefreshUpdate(Capture(i * 5, Reading(10, 1024 + (ulong)i * 1024 / 36)), false));
            if (i == ThreeMinutes - 2) Assert.IsEmpty(main.Processes.Growth, "2 min 55 s is not enough.");
        }

        Assert.AreEqual(10u, main.Processes.Growth.Single().ProcessId);
        Assert.AreEqual(MemoryInsightKind.RapidProcessGrowth, main.Insights.Items.Single().Kind,
            "The panel updates when a capture changes Growth, without waiting for the next RAM reading.");
        Assert.AreEqual(ThreeMinutes, notified.Count(name => name == nameof(MainViewModel.Insights)));

        // The newest capture falls back below 90 % of the highest: current state only, the caution goes away.
        main.Processes.Apply(new ProcessRefreshUpdate(Capture(ThreeMinutes * 5, Reading(10, 1500)), false));
        Assert.IsEmpty(main.Processes.Growth);
        Assert.AreEqual(InsightPanelState.Quiet, main.Insights.State);
    }

    // --- Helpers -----------------------------------------------------------------------------

    private static IReadOnlyList<ProcessGrowth> Evaluate(int captures, Func<int, ulong?> privateMiB, Func<int, int>? secondOf = null) =>
        Evaluate(captures, [10], (i, _) => privateMiB(i), secondOf);

    private static IReadOnlyList<ProcessGrowth> Evaluate(int captures, uint[] pids, Func<int, uint, ulong?> privateMiB,
        Func<int, int>? secondOf = null)
    {
        var history = new ProcessHistory();
        ProcessInventorySnapshot? latest = null;
        for (var i = 0; i < captures; i++)
        {
            latest = Capture((secondOf ?? (n => n * 5))(i), pids.Select(pid => Reading(pid, privateMiB(i, pid))).ToArray());
            history.Add(latest);
        }

        return ProcessGrowthEvaluator.Evaluate(latest!, history.GetPoints);
    }

    private static ProcessReading Reading(uint pid, ulong? privateMiB) =>
        new(pid, $"app{pid}.exe", 100 * MiB, privateMiB * MiB, Born, null, []);

    private static ProcessInventorySnapshot Capture(int second, params ProcessReading[] readings) =>
        new(Start.AddSeconds(second), readings, []);

    private static MemoryHistoryPoint[] QuietHistory() => Enumerable.Range(0, 61)
        .Select(s => new MemoryHistoryPoint(Start.AddSeconds(s), 500, 1000, 500, 1000)).ToArray();

    private static InsightPanelReadout Panel(IReadOnlyList<MemoryHistoryPoint> points, IReadOnlyList<ProcessGrowth> growth) =>
        InsightPanel.From(points, zone: TimeZoneInfo.Utc, provider: Invariant, processGrowth: growth);
}
