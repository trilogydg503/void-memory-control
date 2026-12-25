using System.ComponentModel;
using System.Globalization;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Tests;

/// <summary>Per-process history and trend view (ADR 0002 step 4a/4b). Synthetic inventories only.</summary>
[TestClass]
public sealed class ProcessHistoryTests
{
    private const ulong MiB = 1UL << 20;
    private static readonly DateTimeOffset Start = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset BornA = new(2026, 11, 25, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset BornB = new(2026, 11, 25, 8, 30, 0, TimeSpan.Zero);

    // --- ProcessHistory ------------------------------------------------------------------------

    [TestMethod]
    public void Add_KeepsReadingsPerIdentityOldestFirst()
    {
        var history = new ProcessHistory();
        history.Add(Capture(0, Reading(10, BornA, 100)));
        history.Add(Capture(5, Reading(10, BornA, 110)));

        var points = history.GetPoints(new ProcessIdentity(10, BornA));

        Assert.HasCount(2, points);
        Assert.AreEqual(Start, points[0].Timestamp);
        Assert.AreEqual(100 * MiB, points[0].PrivateBytes);
        Assert.AreEqual(110 * MiB, points[1].PrivateBytes);
        Assert.AreEqual(1, history.TrackedCount);
    }

    [TestMethod]
    public void ReadingWithoutCreationTime_IsNeverTracked()
    {
        var history = new ProcessHistory();
        history.Add(Capture(0, Reading(10, null, 100)));

        Assert.AreEqual(0, history.TrackedCount);
    }

    [TestMethod]
    public void ReusedPid_IsANewIdentityAndTheExitedOneIsDroppedAfterACompleteCapture()
    {
        var history = new ProcessHistory();
        history.Add(Capture(0, Reading(10, BornA, 100)));
        history.Add(Capture(5, Reading(10, BornB, 20)));

        Assert.IsEmpty(history.GetPoints(new ProcessIdentity(10, BornA)));
        Assert.HasCount(1, history.GetPoints(new ProcessIdentity(10, BornB)));
        Assert.AreEqual(1, history.TrackedCount);
    }

    [TestMethod]
    public void PartialCapture_DropsNothing()
    {
        var history = new ProcessHistory();
        history.Add(Capture(0, Reading(10, BornA, 100), Reading(11, BornB, 50)));
        history.Add(Capture(5, ["Capture budget expired; list may be partial."], Reading(11, BornB, 55)));

        Assert.HasCount(1, history.GetPoints(new ProcessIdentity(10, BornA)));
        Assert.HasCount(2, history.GetPoints(new ProcessIdentity(11, BornB)));
    }

    [TestMethod]
    public void PerProcessRing_KeepsOnlyTheNewestReadings()
    {
        var history = new ProcessHistory(readingsPerProcess: 3);
        for (var i = 0; i < 5; i++) history.Add(Capture(i * 5, Reading(10, BornA, (ulong)(100 + i))));

        var values = history.GetPoints(new ProcessIdentity(10, BornA)).Select(p => p.PrivateBytes!.Value / MiB).ToArray();

        CollectionAssert.AreEqual(new ulong[] { 102, 103, 104 }, values);
    }

    [TestMethod]
    public void IdentityCap_DropsTheLeastRecentlySeenFirst()
    {
        var history = new ProcessHistory(maximumProcesses: 2);
        string[] partial = ["partial"];
        history.Add(Capture(0, partial, Reading(10, BornA, 1), Reading(11, BornA, 1)));
        history.Add(Capture(5, partial, Reading(11, BornA, 1), Reading(12, BornA, 1)));

        Assert.AreEqual(2, history.TrackedCount);
        Assert.IsEmpty(history.GetPoints(new ProcessIdentity(10, BornA)), "PID 10 was seen least recently.");
        Assert.HasCount(2, history.GetPoints(new ProcessIdentity(11, BornA)));
        Assert.HasCount(1, history.GetPoints(new ProcessIdentity(12, BornA)));
    }

    [TestMethod]
    public void SameCaptureTwiceAndDuplicateRows_AreCountedOnce()
    {
        var history = new ProcessHistory();
        var capture = Capture(0, Reading(10, BornA, 100), Reading(10, BornA, 999));
        history.Add(capture);
        history.Add(capture);

        var points = history.GetPoints(new ProcessIdentity(10, BornA));
        Assert.HasCount(1, points);
        Assert.AreEqual(100 * MiB, points[0].PrivateBytes);
    }

    [TestMethod]
    public void GetPoints_ReturnsAnIndependentCopy()
    {
        var history = new ProcessHistory();
        history.Add(Capture(0, Reading(10, BornA, 100)));
        var copy = history.GetPoints(new ProcessIdentity(10, BornA));
        copy[0] = default;

        Assert.AreEqual(100 * MiB, history.GetPoints(new ProcessIdentity(10, BornA))[0].PrivateBytes);
    }

    [TestMethod]
    [DataRow(1, 1024)]
    [DataRow(721, 1024)]
    [DataRow(60, 0)]
    [DataRow(60, 8193)]
    public void Constructor_RejectsOutOfRangeBounds(int readings, int processes)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ProcessHistory(readings, processes));
    }

    [TestMethod]
    public void Continuity_BreaksOnGapsOver12Point5SecondsAndOnNonIncreasingTime()
    {
        var point = new ProcessHistoryPoint(Start, null, 1);

        Assert.IsTrue(ProcessHistory.StartsSegment(null, point));
        Assert.IsFalse(ProcessHistory.StartsSegment(Start.AddSeconds(-12.5), point));
        Assert.IsTrue(ProcessHistory.StartsSegment(Start.AddSeconds(-12.6), point));
        Assert.IsTrue(ProcessHistory.StartsSegment(Start, point));
        Assert.IsTrue(ProcessHistory.StartsSegment(Start.AddSeconds(1), point));
    }

    // --- ProcessTrend --------------------------------------------------------------------------

    [TestMethod]
    public void Trend_RisingRunReportsChangeRangeAndFullScaleChart()
    {
        var points = Series(0, 60, second => 100 + (ulong)second);

        var trend = ProcessTrend.From(points, CultureInfo.InvariantCulture);

        Assert.IsTrue(trend.IsShown);
        Assert.AreEqual("Private bytes over 1 min (13 readings): 100.0 MiB → 160.0 MiB (+60.0 MiB). " +
            "Lowest 100.0 MiB, highest 160.0 MiB.", trend.Summary);
        Assert.AreEqual("100.0 MiB", trend.ScaleLow);
        Assert.AreEqual("160.0 MiB", trend.ScaleHigh);
        Assert.HasCount(13, trend.Vertices);
        Assert.AreEqual(0.95, trend.Vertices[0].Y, 1e-9);
        Assert.AreEqual(0.05, trend.Vertices[^1].Y, 1e-9);
        Assert.AreEqual(1.0, trend.Vertices[^1].X, 1e-9);
        Assert.IsTrue(trend.Vertices[0].StartsSegment);
        Assert.IsFalse(trend.Vertices.Skip(1).Any(v => v.StartsSegment));
    }

    [TestMethod]
    public void Trend_FallingRunUsesAMinusSign()
    {
        var trend = ProcessTrend.From(Series(0, 10, second => 200 - (ulong)second), CultureInfo.InvariantCulture);

        StringAssert.Contains(trend.Summary, "200.0 MiB → 190.0 MiB (−10.0 MiB)");
    }

    [TestMethod]
    public void Trend_FlatLineSitsMidHeightWithEqualScaleLabels()
    {
        var trend = ProcessTrend.From(Series(0, 20, _ => 64), CultureInfo.InvariantCulture);

        Assert.IsTrue(trend.Vertices.All(v => Math.Abs(v.Y - 0.5) < 1e-9));
        Assert.AreEqual(trend.ScaleLow, trend.ScaleHigh);
        StringAssert.Contains(trend.Summary, "(+0 B)");
    }

    [TestMethod]
    public void Trend_GapStartsANewRunAndANewChartSegment()
    {
        var points = Series(0, 30, _ => 100).Concat(Series(50, 70, _ => 120)).ToArray();

        var trend = ProcessTrend.From(points, CultureInfo.InvariantCulture);

        StringAssert.StartsWith(trend.Summary, "Private bytes over 20 s (5 readings): 120.0 MiB → 120.0 MiB");
        Assert.AreEqual(2, trend.Vertices.Count(v => v.StartsSegment));
        Assert.AreEqual("100.0 MiB", trend.ScaleLow, "The chart still shows the earlier segment inside the window.");
    }

    [TestMethod]
    public void Trend_MissingValuesBreakTheLineAndAreNeverZero()
    {
        var points = Series(0, 20, _ => 100);
        points[2] = points[2] with { PrivateBytes = null };

        var trend = ProcessTrend.From(points, CultureInfo.InvariantCulture);
        Assert.HasCount(4, trend.Vertices);
        Assert.AreEqual("100.0 MiB", trend.ScaleLow);
        StringAssert.StartsWith(trend.Summary, "Private bytes over 5 s (2 readings)", "The run starts after the missing value.");

        points[^1] = points[^1] with { PrivateBytes = null };
        StringAssert.StartsWith(ProcessTrend.From(points).Summary, "Private bytes are unavailable in the latest reading");
    }

    [TestMethod]
    public void Trend_ChartShowsOnlyTheLastFiveMinutes()
    {
        var trend = ProcessTrend.From(Series(0, 400, second => (ulong)second), CultureInfo.InvariantCulture);

        Assert.HasCount(61, trend.Vertices);
        Assert.AreEqual(0.0, trend.Vertices[0].X, 1e-9);
        Assert.AreEqual("100.0 MiB", trend.ScaleLow);
    }

    [TestMethod]
    public void Trend_EmptyAndSingleReadingSayTheyAreCollecting()
    {
        StringAssert.StartsWith(ProcessTrend.From([]).Summary, "Collecting readings for this process.");
        var one = ProcessTrend.From(Series(0, 0, _ => 5), CultureInfo.InvariantCulture);
        Assert.AreEqual("Collecting readings for this process: 1 so far. A trend needs two or more readings in a row, about 5 s apart.",
            one.Summary);
        Assert.HasCount(1, one.Vertices);
    }

    [TestMethod]
    public void Trend_FormatsForTheReadersCulture()
    {
        var trend = ProcessTrend.From(Series(0, 5, second => 1536 + (ulong)second * 103), CultureInfo.GetCultureInfo("de-DE"));

        StringAssert.Contains(trend.Summary, "1,5 GiB → 2,0 GiB");
    }

    [TestMethod]
    public void TrendWording_HasCaveatsAndNoBoosterLanguage()
    {
        StringAssert.Contains(ProcessTrend.Caption, "Auto-scaled");
        StringAssert.Contains(ProcessTrend.Caption, "does not mean a leak");
        var text = string.Join(' ', ProcessTrend.Caption, ProcessTrend.NoIdentitySummary).ToLowerInvariant();
        foreach (var word in new[] { "freed", "free up", "optimi", "boost", "health", "saving", "clean", "kill", "fix", "close", "end task" })
            Assert.IsFalse(text.Contains(word, StringComparison.Ordinal), $"'{word}' in: {text}");
    }

    // --- View model wiring ---------------------------------------------------------------------

    [TestMethod]
    public void ViewModel_SelectedRowShowsItsOwnIdentitysTrend()
    {
        var table = new ProcessTableViewModel(() => { });
        var changed = new List<string?>();
        ((INotifyPropertyChanged)table).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.AreSame(ProcessTrendReadout.None, table.SelectedTrend);

        table.Apply(new ProcessRefreshUpdate(Capture(0, Reading(10, BornA, 100), Reading(11, BornA, 7)), false));
        table.SelectedRow = table.Rows.Single(r => r.ProcessId == 10);
        StringAssert.StartsWith(table.SelectedTrend.Summary, "Collecting readings for this process: 1 so far.");
        CollectionAssert.Contains(changed, nameof(ProcessTableViewModel.SelectedTrend));

        table.Apply(new ProcessRefreshUpdate(Capture(5, Reading(10, BornA, 104), Reading(11, BornA, 7)), false));
        StringAssert.StartsWith(table.SelectedTrend.Summary, "Private bytes over 5 s (2 readings): 100.0 MiB → 104.0 MiB");
        Assert.AreEqual(2, table.TrackedProcesses);

        table.SelectedRow = null;
        Assert.AreSame(ProcessTrendReadout.None, table.SelectedTrend);
    }

    [TestMethod]
    public void ViewModel_ReusedPidClearsSelectionAndUnreadableCreationTimeHasNoTrend()
    {
        var table = new ProcessTableViewModel(() => { });
        table.Apply(new ProcessRefreshUpdate(Capture(0, Reading(10, BornA, 100), Reading(12, null, 5)), false));
        table.SelectedRow = table.Rows.Single(r => r.ProcessId == 10);

        table.Apply(new ProcessRefreshUpdate(Capture(5, Reading(10, BornB, 300), Reading(12, null, 5)), false));
        Assert.IsNull(table.SelectedRow, "Details never follow a reused PID.");
        Assert.AreSame(ProcessTrendReadout.None, table.SelectedTrend);

        table.SelectedRow = table.Rows.Single(r => r.ProcessId == 12);
        Assert.AreSame(ProcessTrend.NoIdentity, table.SelectedTrend);
    }

    // --- Helpers -------------------------------------------------------------------------------

    private static ProcessReading Reading(uint pid, DateTimeOffset? created, ulong privateMiB) =>
        new(pid, $"app{pid}.exe", 2 * privateMiB * MiB, privateMiB * MiB, created, null, []);

    private static ProcessInventorySnapshot Capture(int second, params ProcessReading[] readings) =>
        new(Start.AddSeconds(second), readings, []);

    private static ProcessInventorySnapshot Capture(int second, string[] issues, params ProcessReading[] readings) =>
        new(Start.AddSeconds(second), readings, issues);

    private static ProcessHistoryPoint[] Series(int from, int to, Func<int, ulong> privateMiB) =>
        Enumerable.Range(0, (to - from) / 5 + 1).Select(i => from + i * 5)
            .Select(second => new ProcessHistoryPoint(Start.AddSeconds(second), null, privateMiB(second) * MiB))
            .ToArray();
}
