using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class CommitTimelineTests
{
    private static MemoryHistoryPoint Point(int second, ulong? used = 50, ulong? limit = 100) =>
        new(DateTimeOffset.UnixEpoch.AddSeconds(second), null, null, used, limit);

    [TestMethod]
    public void ProjectCommit_UsesEachSamplesLimitAndTheFixedScale()
    {
        var vertices = MemoryTimeline.ProjectCommit([
            Point(0, 0), Point(100), Point(200, 50, 200), Point(300, ulong.MaxValue, ulong.MaxValue)]);

        Assert.HasCount(4, vertices);
        Assert.AreEqual(new TimelineVertex(0, 1, true), vertices[0]);
        Assert.AreEqual(0.5, vertices[1].Y);
        Assert.AreEqual(0.75, vertices[2].Y);
        Assert.AreEqual(new TimelineVertex(1, 0, true), vertices[3]);
    }

    [TestMethod]
    [DataRow(null, 100)]
    [DataRow(50, null)]
    [DataRow(0, 0)]
    [DataRow(101, 100)]
    public void ProjectCommit_InvalidSampleBreaksOnlyTheCommitLine(int? used, int? limit)
    {
        MemoryHistoryPoint[] points = [
            Point(0), Point(1, (ulong?)used, (ulong?)limit), Point(2), Point(3)];
        for (var index = 0; index < points.Length; index++)
        {
            points[index] = points[index] with { InUseBytes = 25, TotalPhysicalBytes = 100 };
        }

        var commit = MemoryTimeline.ProjectCommit(points);
        var physical = MemoryTimeline.Project(points);

        CollectionAssert.AreEqual(new[] { true, true, false }, commit.Select(v => v.StartsSegment).ToArray());
        CollectionAssert.AreEqual(new[] { true, false, false, false }, physical.Select(v => v.StartsSegment).ToArray());
    }

    [TestMethod]
    public void ProjectCommit_NewestMissingSampleStillAnchorsTheWindow()
    {
        Assert.IsEmpty(MemoryTimeline.ProjectCommit([]));

        var vertices = MemoryTimeline.ProjectCommit([Point(-301), Point(-300), Point(-150), Point(0, null, null)]);

        Assert.HasCount(2, vertices);
        Assert.AreEqual(0.0, vertices[0].X);
        Assert.AreEqual(0.5, vertices[1].X);
    }

    [TestMethod]
    public void ProjectCommit_UsesCadenceAndPauseBoundariesFromViewModelHistory()
    {
        var viewModel = new MainViewModel();
        void Apply(int second) => viewModel.Apply(
            new MemorySnapshot(DateTimeOffset.UnixEpoch.AddSeconds(second), null, new CommitCharge(50, 100), []));

        Apply(0);
        Apply(1);
        viewModel.SamplingIntervalSeconds = 5;
        Apply(2);  // Interval change breaks a segment even though readings are close together.
        Apply(7);  // A five-second interval is continuous here.
        viewModel.SetPaused(true);
        viewModel.SetPaused(false);
        Apply(9);  // Pause/resume breaks the segment even at this short gap.
        Apply(14);
        Apply(27); // A gap longer than 2.5 intervals breaks the segment.
        Apply(26); // A backwards timestamp also breaks the segment.
        Apply(28);

        var vertices = MemoryTimeline.ProjectCommit(viewModel.HistoryPoints);

        CollectionAssert.AreEqual(new[] { true, false, true, false, true, false, true, true, false },
            vertices.Select(v => v.StartsSegment).ToArray());
    }
}
