using VoidMemoryControl.Core.Insights;
using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Tests;

/// <summary>Synthetic history only: no real sampling, clock or process data (ADR 0002).</summary>
[TestClass]
public sealed class MemoryInsightTests
{
    private const ulong Total = 1000;
    private static readonly DateTimeOffset Epoch = DateTimeOffset.UnixEpoch;

    // Commit is used out of a 1000-byte limit; available is out of 1000 bytes of total RAM.
    private static MemoryHistoryPoint Point(double second, ulong? commitUsed = 500, ulong? available = 500,
        TimeSpan? interval = null, bool breakBefore = false, ulong? commitLimit = Total) =>
        new(Epoch.AddSeconds(second), available is { } free ? Total - free : null, Total,
            commitUsed, commitLimit, interval, breakBefore);

    private static MemoryHistoryPoint[] Run(int fromSecond, int toSecond, ulong? commitUsed = 500, ulong? available = 500) =>
        Enumerable.Range(fromSecond, toSecond - fromSecond + 1)
            .Select(second => Point(second, commitUsed, available))
            .ToArray();

    [TestMethod]
    public void Evaluate_NoHistoryOrOneReading_ReportsNothing()
    {
        var lenient = new MemoryInsightThresholds { SustainedDuration = TimeSpan.FromTicks(1), MinimumReadings = 2 };

        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate([]));
        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate([Point(0, 999, 1)], lenient));
    }

    [TestMethod]
    public void HighCommit_ReportsTheRunEndingAtTheNewestReadingWithItsEvidence()
    {
        var points = Run(0, 60, commitUsed: 950);
        points[10] = points[10] with { CommitUsedBytes = 990 };
        points[20] = points[20] with { CommitUsedBytes = 900 }; // Exactly at the threshold still counts.

        var insight = MemoryInsightEvaluator.Evaluate(points).Single();

        Assert.AreEqual(MemoryInsightKind.SustainedHighCommit, insight.Kind);
        Assert.AreEqual(MemoryInsightEvaluator.HighCommitTitle, insight.Title);
        Assert.AreEqual("Commit utilization", insight.Metric);
        Assert.AreEqual(MemoryInsightEvaluator.HighCommitSource, insight.Source);
        Assert.AreEqual(new MemoryInsightEvidence(Epoch, Epoch.AddSeconds(60), 61, 90, TimeSpan.FromMinutes(1), 90, 99, 95),
            insight.Evidence);
        Assert.AreEqual(TimeSpan.FromSeconds(60), insight.Evidence.Duration);
    }

    [TestMethod]
    public void HighCommit_RunShorterThanTheSustainedDuration_ReportsNothing()
    {
        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(Run(0, 59, commitUsed: 950)));
    }

    [TestMethod]
    [DataRow(30, 31)]    // 31..120 lasts 89 s: reported from the reading after the dip.
    [DataRow(70, null)]  // 71..120 lasts 49 s: too short.
    public void HighCommit_DipBelowThresholdRestartsTheRun(int dipSecond, int? expectedFirstSecond)
    {
        var points = Run(0, 120, commitUsed: 950);
        points[dipSecond] = points[dipSecond] with { CommitUsedBytes = 899 };

        var insights = MemoryInsightEvaluator.Evaluate(points);

        Assert.HasCount(expectedFirstSecond.HasValue ? 1 : 0, insights);
        if (expectedFirstSecond is { } first)
            Assert.AreEqual(Epoch.AddSeconds(first), insights[0].Evidence.FirstReading);
    }

    [TestMethod]
    [DataRow(899UL, 1000UL)]
    [DataRow(null, 1000UL)]
    [DataRow(950UL, null)]
    public void HighCommit_NewestReadingBelowThresholdOrMissing_ReportsNothing(ulong? used, ulong? limit)
    {
        var points = Run(0, 120, commitUsed: 950);
        points[^1] = points[^1] with { CommitUsedBytes = used, CommitLimitBytes = limit };

        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(points));
    }

    [TestMethod]
    [DataRow(null, 1000UL)]
    [DataRow(950UL, null)]
    [DataRow(950UL, 0UL)]
    [DataRow(1001UL, 1000UL)]
    public void HighCommit_MissingOrInconsistentReadingEndsTheRun(ulong? used, ulong? limit)
    {
        var points = Run(0, 120, commitUsed: 950);
        points[30] = points[30] with { CommitUsedBytes = used, CommitLimitBytes = limit };

        var insight = MemoryInsightEvaluator.Evaluate(points).Single();

        Assert.AreEqual(Epoch.AddSeconds(31), insight.Evidence.FirstReading);
        Assert.AreEqual(90, insight.Evidence.ReadingCount);
    }

    [TestMethod]
    public void HighCommit_UsesEachReadingsOwnLimit()
    {
        var points = Run(0, 120, commitUsed: 950);
        points[^1] = points[^1] with { CommitLimitBytes = 1100 }; // 86.4% after the limit grows.

        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(points));
    }

    [TestMethod]
    [DataRow(new[] { 40 }, true)]           // A 2 s gap is within 2.5 one-second intervals.
    [DataRow(new[] { 40, 41, 42 }, false)]  // A 4 s gap breaks continuity; 43..60 is too short.
    public void HighCommit_GapsLongerThanTwoAndAHalfIntervalsBreakTheRun(int[] missingSeconds, bool expectInsight)
    {
        var points = Run(0, 60, commitUsed: 950)
            .Where(point => !missingSeconds.Contains((int)(point.Timestamp - Epoch).TotalSeconds))
            .ToArray();

        var insights = MemoryInsightEvaluator.Evaluate(points);

        Assert.HasCount(expectInsight ? 1 : 0, insights);
        if (expectInsight)
            Assert.AreEqual(Epoch, insights[0].Evidence.FirstReading);
    }

    [TestMethod]
    public void HighCommit_FiveSecondCadenceIsContinuousButALongerGapIsNot()
    {
        var interval = TimeSpan.FromSeconds(5);
        var points = Enumerable.Range(0, 13).Select(step => Point(step * 5, 950, interval: interval)).ToList();

        var insight = MemoryInsightEvaluator.Evaluate(points).Single();
        Assert.AreEqual(13, insight.Evidence.ReadingCount);

        points[^1] = points[^1] with { Timestamp = points[^2].Timestamp.AddSeconds(13) }; // > 12.5 s
        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(points));
    }

    [TestMethod]
    [DataRow(61, false)] // Pause/interval boundary leaves 61..120 = 59 s.
    [DataRow(60, true)]  // 60..120 = 60 s still qualifies.
    public void HighCommit_ExplicitBoundaryBreaksTheRun(int boundarySecond, bool expectInsight)
    {
        var points = Run(0, 120, commitUsed: 950);
        points[boundarySecond] = points[boundarySecond] with { BreakBefore = true };

        var insights = MemoryInsightEvaluator.Evaluate(points);

        Assert.HasCount(expectInsight ? 1 : 0, insights);
        if (expectInsight)
            Assert.AreEqual(Epoch.AddSeconds(boundarySecond), insights[0].Evidence.FirstReading);
    }

    [TestMethod]
    public void HighCommit_ClockReversalBreaksTheRun()
    {
        MemoryHistoryPoint[] points = [.. Run(0, 60, commitUsed: 950), .. Run(30, 90, commitUsed: 950)];

        var insight = MemoryInsightEvaluator.Evaluate(points).Single();

        Assert.AreEqual(Epoch.AddSeconds(30), insight.Evidence.FirstReading);
        Assert.AreEqual(61, insight.Evidence.ReadingCount); // Not 122: the backwards step started a new run.
    }

    [TestMethod]
    public void LowAvailable_ReportsSustainedLowShareOfTotal()
    {
        var points = Run(0, 60, available: 50);
        points[5] = points[5] with { InUseBytes = Total - 100 }; // Exactly 10% still counts.

        var insight = MemoryInsightEvaluator.Evaluate(points).Single();

        Assert.AreEqual(MemoryInsightKind.SustainedLowAvailable, insight.Kind);
        Assert.AreEqual("Available", insight.Metric);
        Assert.AreEqual(MemoryInsightEvaluator.LowAvailableSource, insight.Source);
        Assert.AreEqual(new MemoryInsightEvidence(Epoch, Epoch.AddSeconds(60), 61, 10, TimeSpan.FromMinutes(1), 5, 10, 5),
            insight.Evidence);
    }

    [TestMethod]
    [DataRow(null, Total)]
    [DataRow(Total - 50, null)]
    [DataRow(Total + 1, Total)]
    [DataRow(0UL, 0UL)]
    public void LowAvailable_MissingOrInconsistentReadingEndsTheRun(ulong? inUse, ulong? total)
    {
        var points = Run(0, 120, available: 50);
        points[30] = points[30] with { InUseBytes = inUse, TotalPhysicalBytes = total };

        var insight = MemoryInsightEvaluator.Evaluate(points).Single();

        Assert.AreEqual(Epoch.AddSeconds(31), insight.Evidence.FirstReading);
    }

    [TestMethod]
    public void BothConditions_AreReportedInKindOrder()
    {
        var kinds = MemoryInsightEvaluator.Evaluate(Run(0, 60, commitUsed: 950, available: 50))
            .Select(insight => insight.Kind)
            .ToArray();

        CollectionAssert.AreEqual(
            new[] { MemoryInsightKind.SustainedHighCommit, MemoryInsightKind.SustainedLowAvailable }, kinds);
    }

    [TestMethod]
    public void MissingCommitDoesNotAffectTheAvailableRun()
    {
        var points = Run(0, 60, commitUsed: 950, available: 50);
        points[30] = points[30] with { CommitUsedBytes = null };

        var insight = MemoryInsightEvaluator.Evaluate(points).Single();

        Assert.AreEqual(MemoryInsightKind.SustainedLowAvailable, insight.Kind);
        Assert.AreEqual(Epoch, insight.Evidence.FirstReading);
    }

    [TestMethod]
    public void MinimumReadings_IsRequiredEvenWhenTheDurationIsMet()
    {
        var interval = TimeSpan.FromSeconds(60);
        MemoryHistoryPoint[] points = [Point(0, 950, interval: interval), Point(60, 950, interval: interval)];

        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(points));
        Assert.HasCount(1, MemoryInsightEvaluator.Evaluate(points, new MemoryInsightThresholds { MinimumReadings = 2 }));
    }

    [TestMethod]
    public void CustomThresholds_AreUsedAndReportedInTheEvidence()
    {
        var rules = new MemoryInsightThresholds { HighCommitPercent = 50, SustainedDuration = TimeSpan.FromSeconds(10) };

        var evidence = MemoryInsightEvaluator.Evaluate(Run(0, 10, commitUsed: 600), rules).Single().Evidence;

        Assert.AreEqual(50, evidence.ThresholdPercent);
        Assert.AreEqual(TimeSpan.FromSeconds(10), evidence.RequiredDuration);
        Assert.AreEqual(11, evidence.ReadingCount);
    }

    [TestMethod]
    [DataRow(0.0, 10.0, 60, 3)]
    [DataRow(-1.0, 10.0, 60, 3)]
    [DataRow(100.1, 10.0, 60, 3)]
    [DataRow(double.NaN, 10.0, 60, 3)]
    [DataRow(double.PositiveInfinity, 10.0, 60, 3)]
    [DataRow(90.0, 0.0, 60, 3)]
    [DataRow(90.0, double.NaN, 60, 3)]
    [DataRow(90.0, 10.0, 0, 3)]
    [DataRow(90.0, 10.0, -1, 3)]
    [DataRow(90.0, 10.0, 60, 1)]
    public void InvalidThresholds_AreRejected(double highCommit, double lowAvailable, int seconds, int minimumReadings)
    {
        var rules = new MemoryInsightThresholds
        {
            HighCommitPercent = highCommit,
            LowAvailablePercent = lowAvailable,
            SustainedDuration = TimeSpan.FromSeconds(seconds),
            MinimumReadings = minimumReadings,
        };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MemoryInsightEvaluator.Evaluate([], rules));
    }

    [TestMethod]
    public void NullHistory_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MemoryInsightEvaluator.Evaluate(null!));
    }

    [TestMethod]
    public void RetainedHistoryBoundsTheEvidence()
    {
        var history = new MemoryHistory();
        for (var second = 0; second < 400; second++)
        {
            history.Add(new MemorySnapshot(Epoch.AddSeconds(second), new PhysicalMemory(Total, 500, 50),
                new CommitCharge(950, Total), []), TimeSpan.FromSeconds(1));
        }

        var evidence = MemoryInsightEvaluator.Evaluate(history.GetPoints()).Single().Evidence;

        Assert.AreEqual(MemoryHistory.DefaultCapacity, evidence.ReadingCount);
        Assert.AreEqual(Epoch.AddSeconds(100), evidence.FirstReading);
    }

    [TestMethod]
    public void InsightText_StatesUncertaintyAndMakesNoBoostOrHealthClaims()
    {
        var insights = MemoryInsightEvaluator.Evaluate(Run(0, 60, commitUsed: 950, available: 50));
        string[] forbidden = ["freed", "free up", "optimi", "boost", "health", "saving", "clean", "kill", "fix"];

        Assert.HasCount(2, insights);
        foreach (var insight in insights)
        {
            var text = string.Join(' ', insight.Title, insight.Explanation, insight.Uncertainty).ToLowerInvariant();
            foreach (var word in forbidden)
                Assert.DoesNotContain(word, text, $"{insight.Kind} must not say '{word}'.");

            StringAssert.Contains(insight.Uncertainty, "this session's readings");
            StringAssert.Contains(insight.Uncertainty, "not a leak diagnosis");
        }
    }

    [TestMethod]
    [DataRow(null, 1.0, false, true)]  // No previous valid reading.
    [DataRow(0.0, 1.0, true, true)]    // Explicit boundary.
    [DataRow(0.0, 0.0, false, true)]   // Duplicate time.
    [DataRow(1.0, 0.0, false, true)]   // Clock reversal.
    [DataRow(0.0, 2.5, false, false)]  // Exactly 2.5 default intervals still continues.
    [DataRow(0.0, 2.51, false, true)]  // Beyond 2.5 intervals breaks.
    public void HistoryContinuity_MatchesTheChartRule(double? previousSecond, double second, bool breakBefore, bool starts)
    {
        DateTimeOffset? previous = previousSecond is { } p ? Epoch.AddSeconds(p) : null;

        Assert.AreEqual(starts, HistoryContinuity.StartsSegment(previous, Point(second, breakBefore: breakBefore)));
    }
}
