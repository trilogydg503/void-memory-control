using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class MemoryHistoryTests
{
    private static MemorySnapshot Sample(int second) => new(
        DateTimeOffset.UnixEpoch.AddSeconds(second),
        new PhysicalMemory(1024, 256, 75),
        new CommitCharge(2048, 4096),
        []);

    [TestMethod]
    public void NewHistory_IsEmptyAndUsesBoundedDefault()
    {
        var history = new MemoryHistory();

        Assert.AreEqual(300, history.Capacity);
        Assert.AreEqual(0, history.Count);
        Assert.IsEmpty(history.GetPoints());
    }

    [TestMethod]
    public void Constructor_RejectsInvalidCapacity()
    {
        foreach (var capacity in new[] { int.MinValue, -1, 0, MemoryHistory.MaximumCapacity + 1, int.MaxValue })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MemoryHistory(capacity));
        }
    }

    [TestMethod]
    public void Add_RetainsMetricsAndSamplingOrderBeforeFull()
    {
        var history = new MemoryHistory(3);
        history.Add(Sample(0));
        history.Add(Sample(1));

        var points = history.GetPoints();

        Assert.AreEqual(2, history.Count);
        Assert.AreEqual(new MemoryHistoryPoint(DateTimeOffset.UnixEpoch, 768, 1024, 2048, 4096), points[0]);
        Assert.AreEqual(DateTimeOffset.UnixEpoch.AddSeconds(1), points[1].Timestamp);
    }

    [TestMethod]
    public void Add_WrapsAndKeepsOnlyNewestReadingsInOrder()
    {
        var history = new MemoryHistory(3);
        for (var second = 0; second < 8; second++)
        {
            history.Add(Sample(second));
        }

        Assert.AreEqual(3, history.Count);
        CollectionAssert.AreEqual(
            new[] { 5, 6, 7 }.Select(s => DateTimeOffset.UnixEpoch.AddSeconds(s)).ToArray(),
            history.GetPoints().Select(p => p.Timestamp).ToArray());
    }

    [TestMethod]
    public void Add_SustainedSamplingStaysAtCapacity()
    {
        var history = new MemoryHistory();
        for (var second = 0; second < 100_000; second++)
        {
            history.Add(Sample(second));
        }

        var points = history.GetPoints();
        Assert.AreEqual(history.Capacity, history.Count);
        Assert.HasCount(history.Capacity, points);
        Assert.AreEqual(DateTimeOffset.UnixEpoch.AddSeconds(99_700), points[0].Timestamp);
        Assert.AreEqual(DateTimeOffset.UnixEpoch.AddSeconds(99_999), points[^1].Timestamp);
    }

    [TestMethod]
    public void Add_MissingSourcesStayNullAndRealZeroStaysZero()
    {
        var history = new MemoryHistory(3);
        history.Add(new MemorySnapshot(DateTimeOffset.UnixEpoch, null, null, ["both failed"]));
        history.Add(new MemorySnapshot(DateTimeOffset.UnixEpoch, new PhysicalMemory(1024, 1024, 0), null, []));
        history.Add(new MemorySnapshot(DateTimeOffset.UnixEpoch, null, new CommitCharge(0, 4096), []));

        var points = history.GetPoints();
        Assert.IsNull(points[0].InUseBytes);
        Assert.IsNull(points[0].TotalPhysicalBytes);
        Assert.IsNull(points[0].CommitUsedBytes);
        Assert.IsNull(points[0].CommitLimitBytes);
        Assert.AreEqual((ulong?)0, points[1].InUseBytes);
        Assert.IsNull(points[1].CommitUsedBytes);
        Assert.IsNull(points[2].InUseBytes);
        Assert.AreEqual((ulong?)0, points[2].CommitUsedBytes);
    }

    [TestMethod]
    public void GetPoints_DoesNotExposeOrReuseStorage()
    {
        var history = new MemoryHistory(1);
        history.Add(Sample(0));
        var earlierCopy = history.GetPoints();
        earlierCopy[0] = default;
        Assert.AreEqual((ulong?)768, history.GetPoints()[0].InUseBytes);

        var retainedCopy = history.GetPoints();
        history.Add(Sample(1));
        Assert.AreEqual(DateTimeOffset.UnixEpoch, retainedCopy[0].Timestamp);
        Assert.AreEqual(DateTimeOffset.UnixEpoch.AddSeconds(1), history.GetPoints()[0].Timestamp);
    }

    [TestMethod]
    public void Add_ClockChangesPreserveSamplingOrderAndTimestamps()
    {
        var history = new MemoryHistory(3);
        foreach (var second in new[] { 10, 10, -10 })
        {
            history.Add(Sample(second));
        }

        CollectionAssert.AreEqual(
            new[] { 10, 10, -10 }.Select(s => DateTimeOffset.UnixEpoch.AddSeconds(s)).ToArray(),
            history.GetPoints().Select(p => p.Timestamp).ToArray());
    }

    [TestMethod]
    public void Add_NullSnapshotLeavesHistoryIntact()
    {
        var history = new MemoryHistory(1);
        history.Add(Sample(0));

        Assert.ThrowsExactly<ArgumentNullException>(() => history.Add(null!));
        Assert.AreEqual(1, history.Count);
        Assert.AreEqual(DateTimeOffset.UnixEpoch, history.GetPoints()[0].Timestamp);
    }
}
