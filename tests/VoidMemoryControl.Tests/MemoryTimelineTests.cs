using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class MemoryTimelineTests
{
    private static MemoryHistoryPoint Point(int second, ulong? used = 25, ulong? total = 100) =>
        new(DateTimeOffset.UnixEpoch.AddSeconds(second), used, total, null, null);

    [TestMethod]
    public void Project_EmptyHistoryHasNoInventedData() =>
        Assert.IsEmpty(MemoryTimeline.Project([]));

    [TestMethod]
    public void Project_UsesFiveMinuteTimeAxisAndFullPhysicalScale()
    {
        var vertices = MemoryTimeline.Project([Point(0, 0), Point(150, 50), Point(300, 100)]);

        Assert.AreEqual(new TimelineVertex(0, 1, true), vertices[0]);
        Assert.AreEqual(new TimelineVertex(0.5, 0.5, true), vertices[1]);
        Assert.AreEqual(new TimelineVertex(1, 0, true), vertices[2]);
    }

    [TestMethod]
    public void Project_MissingReadingAndPauseBreakLine()
    {
        var vertices = MemoryTimeline.Project([
            Point(0), Point(1), Point(2, null, null), Point(3), Point(30), Point(31)]);

        CollectionAssert.AreEqual(new[] { true, false, true, true, false },
            vertices.Select(v => v.StartsSegment).ToArray());
        Assert.HasCount(5, vertices);
    }

    [TestMethod]
    public void Project_DuplicateAndReversedTimesBreakLine()
    {
        var vertices = MemoryTimeline.Project([Point(10), Point(10), Point(9), Point(11)]);

        CollectionAssert.AreEqual(new[] { true, true, true, false },
            vertices.Select(v => v.StartsSegment).ToArray());
    }

    [TestMethod]
    public void Project_OutsideWindowAndInvalidMetricsAreNotPlotted()
    {
        var vertices = MemoryTimeline.Project([
            Point(-301), Point(1), Point(-2, 101), Point(-1, 0, 0), Point(0)]);

        Assert.HasCount(1, vertices);
        Assert.AreEqual(new TimelineVertex(1, 0.75, true), vertices[0]);
    }

    [TestMethod]
    public void Project_LargeValuesRemainFiniteAndInRange()
    {
        var vertex = MemoryTimeline.Project([Point(0, ulong.MaxValue / 2, ulong.MaxValue)])[0];

        Assert.AreEqual(0.5, vertex.Y, 0.000001);
        Assert.IsTrue(double.IsFinite(vertex.X) && double.IsFinite(vertex.Y));
    }
}
