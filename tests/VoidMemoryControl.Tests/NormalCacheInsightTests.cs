using System.Globalization;
using VoidMemoryControl.Core.Insights;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

/// <summary>"Normal cached use" note (ADR 0002 increment 3b). Synthetic history only.</summary>
[TestClass]
public sealed class NormalCacheInsightTests
{
    private const ulong Total = 1000;
    private static readonly DateTimeOffset Start = new(2026, 11, 25, 0, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void SustainedSmallFreeWithLargeStandby_ReportsNoteWithEvidence()
    {
        var insight = MemoryInsightEvaluator.Evaluate(Run(0, 60)).Single();

        Assert.AreEqual(MemoryInsightKind.NormalCacheUse, insight.Kind);
        Assert.AreEqual(MemoryInsightEvaluator.NormalCacheTitle, insight.Title);
        Assert.AreEqual("Standby (cache)", insight.Metric);
        var evidence = insight.Evidence;
        Assert.AreEqual(Start, evidence.FirstReading);
        Assert.AreEqual(Start.AddSeconds(60), evidence.LatestReading);
        Assert.AreEqual(61, evidence.ReadingCount);
        Assert.AreEqual(25, evidence.ThresholdPercent);
        Assert.AreEqual(30, evidence.LatestPercent, 1e-9);
        Assert.AreEqual(10, evidence.CompanionThresholdPercent);
        Assert.AreEqual(5, evidence.CompanionLatestPercent!.Value, 1e-9);
        Assert.AreEqual(5, evidence.CompanionHighestPercent!.Value, 1e-9);
    }

    [TestMethod]
    public void ShorterThanSustainedDuration_ReportsNothing()
    {
        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(Run(0, 59)));
    }

    [TestMethod]
    public void ExactThresholds_Count()
    {
        Assert.HasCount(1, MemoryInsightEvaluator.Evaluate(Run(0, 60, standby: 250, free: 100)));
        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(Run(0, 60, standby: 249, free: 100)));
        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(Run(0, 60, standby: 250, free: 101)));
    }

    [TestMethod]
    [DataRow("free", DisplayName = "Free rises above the ceiling")]
    [DataRow("standby", DisplayName = "Standby drops below the floor")]
    [DataRow("missing", DisplayName = "Page lists unavailable")]
    [DataRow("inconsistent", DisplayName = "Standby + free larger than total")]
    [DataRow("pause", DisplayName = "Pause or interval boundary")]
    public void AnyBreakInTheRun_StartsANewRun(string kind)
    {
        var points = Run(0, 91);
        points[30] = kind switch
        {
            "free" => points[30] with { FreeBytes = 150 },
            "standby" => points[30] with { StandbyBytes = 100 },
            "missing" => points[30] with { StandbyBytes = null, FreeBytes = null },
            "inconsistent" => points[30] with { StandbyBytes = 980, FreeBytes = 50 },
            _ => points[30] with { BreakBefore = true },
        };

        var insights = MemoryInsightEvaluator.Evaluate(points);
        var first = kind == "pause" ? 30 : 31;

        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(points.Take(first + 60).ToArray()), "Run restarted, so 59 s is too short.");
        var evidence = insights.Single().Evidence;
        Assert.AreEqual(Start.AddSeconds(first), evidence.FirstReading);
        Assert.AreEqual(92 - first, evidence.ReadingCount);
    }

    [TestMethod]
    public void NewestReadingNotMeetingTheRule_EndsTheNote()
    {
        var points = Run(0, 90);
        points[^1] = points[^1] with { FreeBytes = 200 };

        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(points));
    }

    [TestMethod]
    public void CompanionHighestIsTheLargestFreeShareInTheRun()
    {
        var points = Run(0, 60);
        points[10] = points[10] with { FreeBytes = 90 };
        points[60] = points[60] with { FreeBytes = 20, StandbyBytes = 400 };

        var evidence = MemoryInsightEvaluator.Evaluate(points).Single().Evidence;

        Assert.AreEqual(9, evidence.CompanionHighestPercent!.Value, 1e-9);
        Assert.AreEqual(2, evidence.CompanionLatestPercent!.Value, 1e-9);
        Assert.AreEqual(40, evidence.HighestPercent, 1e-9);
        Assert.AreEqual(30, evidence.LowestPercent, 1e-9);
    }

    [TestMethod]
    public void CautionsAndNoteCanHoldTogether_CautionsListedFirst()
    {
        var insights = MemoryInsightEvaluator.Evaluate(Run(0, 60, commitUsed: 950));

        CollectionAssert.AreEqual(
            new[] { MemoryInsightKind.SustainedHighCommit, MemoryInsightKind.NormalCacheUse },
            insights.Select(insight => insight.Kind).ToArray());
        Assert.IsNull(insights[0].Evidence.CompanionThresholdPercent, "One-part rules carry no companion values.");
    }

    [TestMethod]
    public void CustomThresholdsApply()
    {
        var rules = new MemoryInsightThresholds { CacheStandbyPercent = 50, CacheFreePercent = 2 };

        Assert.IsEmpty(MemoryInsightEvaluator.Evaluate(Run(0, 60), rules));
        Assert.HasCount(1, MemoryInsightEvaluator.Evaluate(Run(0, 60, standby: 500, free: 20), rules));
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(-1.0)]
    [DataRow(100.5)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public void InvalidCacheThresholds_Throw(double value)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            MemoryInsightEvaluator.Evaluate([], new MemoryInsightThresholds { CacheStandbyPercent = value }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            MemoryInsightEvaluator.Evaluate([], new MemoryInsightThresholds { CacheFreePercent = value }));
    }

    [TestMethod]
    public void History_KeepsPageListsAndLeavesThemNullWhenUnavailable()
    {
        var history = new MemoryHistory();
        var snapshot = new MemorySnapshot(Start, new PhysicalMemory(Total, 400, 60), new CommitCharge(100, 1000), []);
        history.Add(snapshot with { PageLists = new MemoryPageLists(300, 20, 50) });
        history.Add(snapshot with { Timestamp = Start.AddSeconds(1) });

        var points = history.GetPoints();

        Assert.AreEqual(300UL, points[0].StandbyBytes);
        Assert.AreEqual(50UL, points[0].FreeBytes);
        Assert.IsNull(points[1].StandbyBytes);
        Assert.IsNull(points[1].FreeBytes);
    }

    [TestMethod]
    public void Panel_ShowsNoteWithEvidenceAndCardsAndOnlyNotesAreMarked()
    {
        var panel = InsightPanel.From(Run(0, 60, commitUsed: 950), zone: TimeZoneInfo.Utc, provider: CultureInfo.InvariantCulture);

        Assert.AreEqual(InsightPanelState.Active, panel.State);
        Assert.AreEqual("2 insights from this session's readings. They describe what was measured, not a fault.", panel.Status);
        Assert.IsFalse(panel.Items[0].IsNote);
        var note = panel.Items[1];
        Assert.IsTrue(note.IsNote);
        Assert.AreEqual(MemoryInsightEvaluator.NormalCacheTitle, note.Title);
        Assert.AreEqual("Standby at or above 25 % of RAM and Free at or below 10 % for 1 min (61 readings since 00:00:00). " +
            "Standby latest 30.0 %, lowest 30.0 %, highest 30.0 %; Free latest 5.0 %, highest 5.0 %.", note.Evidence);
        StringAssert.StartsWith(note.SourceTooltip, "Shown in the Standby (cache) and Free cards.");
        StringAssert.Contains(note.SourceTooltip, MemoryInsightEvaluator.NormalCacheSource);
        StringAssert.Contains(note.SourceTooltip, "not Windows limits");
    }

    [TestMethod]
    public void Panel_CautionEvidenceTextIsUnchanged()
    {
        var panel = InsightPanel.From(Run(0, 60, commitUsed: 950, standby: null, free: null),
            zone: TimeZoneInfo.Utc, provider: CultureInfo.InvariantCulture);

        Assert.AreEqual("At or above 90 % for 1 min (61 readings since 00:00:00). Latest 95.0 %, lowest 95.0 %, highest 95.0 %.",
            panel.Items.Single().Evidence);
    }

    [TestMethod]
    public void Panel_FormatsNoteNumbersForTheReadersCulture()
    {
        var points = Run(0, 60);
        points[^1] = points[^1] with { StandbyBytes = 312, FreeBytes = 45 };

        var note = InsightPanel.From(points, zone: TimeZoneInfo.Utc, provider: CultureInfo.GetCultureInfo("de-DE")).Items.Single();

        StringAssert.Contains(note.Evidence, "Standby latest 31,2 %");
        StringAssert.Contains(note.Evidence, "Free latest 4,5 %");
    }

    [TestMethod]
    public void Wording_IsReassuringHonestAndFreeOfBoosterLanguage()
    {
        StringAssert.Contains(MemoryInsightEvaluator.NormalCacheExplanation, "normal use, not a shortage");
        StringAssert.Contains(MemoryInsightEvaluator.NormalCacheUncertainty, "this session's readings");
        StringAssert.Contains(MemoryInsightEvaluator.NormalCacheUncertainty, "reported separately");
        var panel = InsightPanel.From(Run(0, 60), zone: TimeZoneInfo.Utc, provider: CultureInfo.InvariantCulture);
        var item = panel.Items.Single();
        var text = string.Join(' ', panel.Status, item.Title, item.Evidence, item.Explanation, item.Uncertainty, item.SourceTooltip)
            .ToLowerInvariant();
        foreach (var word in new[] { "freed", "free up", "optimi", "boost", "health", "saving", "clean", "kill", "fix", "purge", "waste" })
            Assert.IsFalse(text.Contains(word, StringComparison.Ordinal), $"'{word}' in: {text}");
    }

    private static MemoryHistoryPoint[] Run(int from, int to, ulong? standby = 300, ulong? free = 50, ulong commitUsed = 100) =>
        Enumerable.Range(from, to - from + 1)
            .Select(second => new MemoryHistoryPoint(Start.AddSeconds(second), InUseBytes: 400, TotalPhysicalBytes: Total,
                CommitUsedBytes: commitUsed, CommitLimitBytes: 1000, SamplingInterval: TimeSpan.FromSeconds(1),
                StandbyBytes: standby, FreeBytes: free))
            .ToArray();
}
