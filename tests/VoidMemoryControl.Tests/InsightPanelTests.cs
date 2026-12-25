using System.ComponentModel;
using System.Globalization;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Insights;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

/// <summary>Synthetic history only. Formatting uses fixed cultures and UTC so results are host-independent.</summary>
[TestClass]
public sealed class InsightPanelTests
{
    private const ulong Total = 1000;
    private static readonly DateTimeOffset Epoch = DateTimeOffset.UnixEpoch;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static MemoryHistoryPoint Point(double second, ulong? commitUsed = 500, ulong? available = 500,
        TimeSpan? interval = null, bool breakBefore = false) =>
        new(Epoch.AddSeconds(second), available is { } free ? Total - free : null, Total,
            commitUsed, Total, interval, breakBefore);

    private static MemoryHistoryPoint[] Run(int fromSecond, int toSecond, ulong? commitUsed = 500, ulong? available = 500) =>
        Enumerable.Range(fromSecond, toSecond - fromSecond + 1)
            .Select(second => Point(second, commitUsed, available))
            .ToArray();

    private static InsightPanelReadout Panel(IReadOnlyList<MemoryHistoryPoint> points,
        MemoryInsightThresholds? thresholds = null, CultureInfo? culture = null) =>
        InsightPanel.From(points, thresholds, TimeZoneInfo.Utc, culture ?? Invariant);

    [TestMethod]
    public void NoReadings_IsWaiting()
    {
        var panel = Panel([]);

        Assert.AreSame(InsightPanelReadout.Waiting, panel);
        Assert.AreEqual(InsightPanelState.Waiting, panel.State);
        Assert.AreEqual("Waiting for the first reading.", panel.Status);
        Assert.IsEmpty(panel.Items);
    }

    [TestMethod]
    public void ShortRun_IsCollectingAndSaysHowLong()
    {
        var panel = Panel(Run(0, 30, commitUsed: 950));

        Assert.AreEqual(InsightPanelState.Collecting, panel.State);
        Assert.AreEqual("Collecting readings. Insights need 1 min of continuous readings; the current run has 30 s. " +
            "Pauses and interval changes start a new run.", panel.Status);
        Assert.IsEmpty(panel.Items);
    }

    [TestMethod]
    public void TooFewReadings_IsCollectingEvenWhenTheDurationIsMet()
    {
        var interval = TimeSpan.FromSeconds(60);

        var panel = Panel([Point(0, interval: interval), Point(60, interval: interval)]);

        Assert.AreEqual(InsightPanelState.Collecting, panel.State);
    }

    [TestMethod]
    public void PauseBoundary_StartsCollectingAgain()
    {
        var points = Run(0, 120);
        points[100] = points[100] with { BreakBefore = true };

        var panel = Panel(points);

        Assert.AreEqual(InsightPanelState.Collecting, panel.State);
        StringAssert.Contains(panel.Status, "the current run has 20 s");
    }

    [TestMethod]
    public void EnoughReadingsAndNoRule_IsQuietAndStatesTheThresholds()
    {
        var panel = Panel(Run(0, 60));

        Assert.AreEqual(InsightPanelState.Quiet, panel.State);
        Assert.AreEqual("No insight right now. One appears when commit stays at or above 90 % of its limit, or available " +
            "memory stays at or below 10 % of total RAM, for 1 min. A cache note appears when Free stays at or below " +
            "10 % of RAM while Standby holds at least 25 %. A process caution appears when one process's private bytes " +
            "rise by at least 512.0 MiB and 50 % over 3 min.", panel.Status);
        Assert.IsEmpty(panel.Items);
    }

    [TestMethod]
    public void OneInsight_IsActiveWithFormattedEvidence()
    {
        var points = Run(0, 60, commitUsed: 950);
        points[10] = points[10] with { CommitUsedBytes = 991 };

        var panel = Panel(points);

        Assert.AreEqual(InsightPanelState.Active, panel.State);
        Assert.AreEqual("1 insight from this session's readings. It describes what was measured, not a fault.", panel.Status);
        var item = panel.Items.Single();
        Assert.AreEqual(MemoryInsightKind.SustainedHighCommit, item.Kind);
        Assert.AreEqual(MemoryInsightEvaluator.HighCommitTitle, item.Title);
        Assert.AreEqual("At or above 90 % for 1 min (61 readings since 00:00:00). Latest 95.0 %, lowest 95.0 %, highest 99.1 %.",
            item.Evidence);
        Assert.AreEqual(MemoryInsightEvaluator.HighCommitExplanation, item.Explanation);
        Assert.AreEqual(MemoryInsightEvaluator.HighCommitUncertainty, item.Uncertainty);
        StringAssert.StartsWith(item.SourceTooltip, "Shown in the Commit utilization card and chart. Source: GetPerformanceInfo");
    }

    [TestMethod]
    public void TwoInsights_AreListedInKindOrder()
    {
        var panel = Panel(Run(0, 90, commitUsed: 950, available: 50));

        Assert.AreEqual("2 insights from this session's readings. They describe what was measured, not a fault.", panel.Status);
        CollectionAssert.AreEqual(
            new[] { MemoryInsightKind.SustainedHighCommit, MemoryInsightKind.SustainedLowAvailable },
            panel.Items.Select(item => item.Kind).ToArray());
        Assert.AreEqual("At or below 10 % for 1 min 30 s (91 readings since 00:00:00). Latest 5.0 %, lowest 5.0 %, highest 5.0 %.",
            panel.Items[1].Evidence);
        StringAssert.StartsWith(panel.Items[1].SourceTooltip, "Shown in the Available card;");
    }

    [TestMethod]
    public void EvidenceAndThresholds_UseTheReadersCulture()
    {
        var rules = new MemoryInsightThresholds { HighCommitPercent = 92.5 };

        var panel = Panel(Run(0, 60, commitUsed: 955), rules, CultureInfo.GetCultureInfo("de-DE"));

        Assert.AreEqual("At or above 92,5 % for 1 min (61 readings since 00:00:00). Latest 95,5 %, lowest 95,5 %, highest 95,5 %.",
            panel.Items.Single().Evidence);
        StringAssert.Contains(Panel(Run(0, 60), rules, CultureInfo.GetCultureInfo("de-DE")).Status, "at or above 92,5 %");
    }

    [TestMethod]
    public void FirstReadingTime_UsesTheGivenTimeZone()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("Plus2", TimeSpan.FromHours(2), "Plus2", "Plus2");

        var panel = InsightPanel.From(Run(0, 60, commitUsed: 950), zone: zone, provider: Invariant);

        StringAssert.Contains(panel.Items.Single().Evidence, "since 02:00:00");
    }

    [TestMethod]
    public void NewestReadingUnavailable_SaysSoInsteadOfQuiet()
    {
        var points = Run(0, 60);
        points[^1] = points[^1] with { InUseBytes = null, CommitUsedBytes = null };

        Assert.AreEqual(InsightPanelState.Unavailable, Panel(points).State);
        Assert.AreEqual(InsightPanel.UnavailableStatus, Panel(points).Status);

        points[^1] = points[^1] with { InUseBytes = Total - 500 }; // One source back: no longer "unavailable".
        Assert.AreEqual(InsightPanelState.Quiet, Panel(points).State);
    }

    [TestMethod]
    [DataRow(-5.0, "0 s")]
    [DataRow(0.0, "0 s")]
    [DataRow(59.9, "59 s")]
    [DataRow(60.0, "1 min")]
    [DataRow(125.0, "2 min 5 s")]
    [DataRow(3600.0, "1 h")]
    [DataRow(3780.0, "1 h 3 min")]
    public void FormatDuration_UsesWholeUnits(double seconds, string expected)
    {
        Assert.AreEqual(expected, InsightPanel.FormatDuration(TimeSpan.FromSeconds(seconds), Invariant));
    }

    [TestMethod]
    public void InvalidThresholds_AreRejectedEvenWithoutHistory()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            Panel([], new MemoryInsightThresholds { MinimumReadings = 1 }));
    }

    [TestMethod]
    public void PanelText_MakesNoBoostOrHealthClaims()
    {
        var unavailable = Run(0, 60);
        unavailable[^1] = unavailable[^1] with { InUseBytes = null, CommitUsedBytes = null };
        InsightPanelReadout[] panels =
        [
            Panel([]), Panel(Run(0, 10)), Panel(Run(0, 60)), Panel(unavailable),
            Panel(Run(0, 60, commitUsed: 950, available: 50)),
        ];
        string[] forbidden = ["freed", "free up", "optimi", "boost", "health", "saving", "clean", "kill", "fix"];

        CollectionAssert.AreEquivalent(Enum.GetValues<InsightPanelState>(), panels.Select(p => p.State).ToArray());
        foreach (var panel in panels)
        {
            var text = string.Join(' ', panel.Items.Select(item => item.Evidence + " " + item.SourceTooltip).Prepend(panel.Status))
                .ToLowerInvariant();
            foreach (var word in forbidden)
                Assert.DoesNotContain(word, text, $"{panel.State} must not say '{word}'.");
        }
    }

    [TestMethod]
    public void MainViewModel_EvaluatesInsightsFromEachAppliedReading()
    {
        var viewModel = new MainViewModel();
        var notified = 0;
        ((INotifyPropertyChanged)viewModel).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Insights)) notified++;
        };
        Assert.AreEqual(InsightPanelState.Waiting, viewModel.Insights.State);

        for (var second = 0; second <= 60; second++)
        {
            viewModel.Apply(new MemorySnapshot(Epoch.AddSeconds(second), new PhysicalMemory(Total, 500, 50),
                new CommitCharge(950, Total), []));
            if (second == 0) Assert.AreEqual(InsightPanelState.Collecting, viewModel.Insights.State);
        }

        Assert.AreEqual(61, notified);
        Assert.AreEqual(InsightPanelState.Active, viewModel.Insights.State);
        Assert.AreEqual(MemoryInsightKind.SustainedHighCommit, viewModel.Insights.Items.Single().Kind);

        viewModel.SetPaused(true);
        viewModel.SetPaused(false);
        viewModel.Apply(new MemorySnapshot(Epoch.AddSeconds(61), new PhysicalMemory(Total, 500, 50),
            new CommitCharge(950, Total), []));
        Assert.AreEqual(InsightPanelState.Collecting, viewModel.Insights.State); // A pause starts a new run.
    }
}
