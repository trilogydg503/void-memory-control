using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class MemoryModelTests
{
    private const ulong GiB = 1UL << 30;

    [TestMethod]
    public void PhysicalMemory_InUseIsTotalMinusAvailable()
    {
        var physical = new PhysicalMemory(32 * GiB, 20 * GiB, 37);

        Assert.AreEqual(12 * GiB, physical.InUseBytes);
        Assert.AreEqual(37u, physical.LoadPercent);
    }

    [TestMethod]
    public void PhysicalMemory_RejectsAvailableAboveTotal()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PhysicalMemory(8 * GiB, 9 * GiB, 10));
    }

    [TestMethod]
    public void PhysicalMemory_RejectsZeroTotal()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PhysicalMemory(0, 0, 0));
    }

    [TestMethod]
    public void PhysicalMemory_RejectsLoadAbove100()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PhysicalMemory(8 * GiB, 1 * GiB, 101));
    }

    [TestMethod]
    public void CommitCharge_FromPagesMultipliesByPageSize()
    {
        var commit = CommitCharge.FromPages(usedPages: 1000, limitPages: 5000, pageSizeBytes: 4096);

        Assert.AreEqual(4_096_000UL, commit.UsedBytes);
        Assert.AreEqual(20_480_000UL, commit.LimitBytes);
    }

    [TestMethod]
    public void CommitCharge_FromPagesThrowsOnOverflowInsteadOfWrapping()
    {
        Assert.ThrowsExactly<OverflowException>(() => CommitCharge.FromPages(ulong.MaxValue / 2, ulong.MaxValue / 2, 4096));
    }

    [TestMethod]
    public void CommitCharge_RejectsZeroPageSizeAndZeroLimit()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CommitCharge.FromPages(1, 1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new CommitCharge(0, 0));
    }

    [TestMethod]
    public void MemorySnapshot_IsCompleteOnlyWhenBothSourcesPresent()
    {
        var now = DateTimeOffset.UnixEpoch;
        var physical = new PhysicalMemory(8 * GiB, 4 * GiB, 50);
        var commit = new CommitCharge(6 * GiB, 12 * GiB);

        Assert.IsTrue(new MemorySnapshot(now, physical, commit, []).IsComplete);
        Assert.IsFalse(new MemorySnapshot(now, physical, null, ["commit failed"]).IsComplete);
        Assert.IsFalse(new MemorySnapshot(now, null, commit, ["physical failed"]).IsComplete);
    }
}
