using System.Globalization;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class MemoryReadoutTests
{
    private const ulong GiB = 1UL << 30;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly DateTimeOffset At = new(2026, 10, 16, 21, 5, 9, TimeSpan.Zero);

    [TestMethod]
    public void From_CompleteSnapshot_FormatsEveryCard()
    {
        var snapshot = new MemorySnapshot(
            At,
            new PhysicalMemory(32 * GiB, 20 * GiB, 37),
            new CommitCharge(14 * GiB, 40 * GiB),
            []);

        var readout = MemoryReadout.From(snapshot, TimeZoneInfo.Utc, Inv);

        Assert.AreEqual("32.0 GiB", readout.Total);
        Assert.AreEqual("12.0 GiB", readout.InUse);
        Assert.AreEqual("20.0 GiB", readout.Available);
        Assert.AreEqual("37 %", readout.Load);
        Assert.AreEqual("14.0 GiB", readout.CommitUsed);
        Assert.AreEqual("40.0 GiB", readout.CommitLimit);
        Assert.AreEqual("21:05:09", readout.LastSample);
        Assert.AreEqual(string.Empty, readout.Status);
    }

    [TestMethod]
    public void From_MissingSources_ShowsUnavailableNotZero()
    {
        var snapshot = new MemorySnapshot(At, null, null, ["physical failed", "commit failed"]);

        var readout = MemoryReadout.From(snapshot, TimeZoneInfo.Utc, Inv);

        foreach (var value in new[] { readout.Total, readout.InUse, readout.Available, readout.Load, readout.CommitUsed, readout.CommitLimit })
        {
            Assert.AreEqual("unavailable", value);
        }

        StringAssert.Contains(readout.Status, "physical failed");
        StringAssert.Contains(readout.Status, "commit failed");
    }

    [TestMethod]
    public void From_ConvertsTimestampToGivenZone()
    {
        var plusTwo = TimeZoneInfo.CreateCustomTimeZone("Test+2", TimeSpan.FromHours(2), "Test+2", "Test+2");
        var snapshot = new MemorySnapshot(At, null, null, []);

        Assert.AreEqual("23:05:09", MemoryReadout.From(snapshot, plusTwo, Inv).LastSample);
    }
}
