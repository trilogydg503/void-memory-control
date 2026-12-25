using System.Globalization;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class CommitCapacityTests
{
    private const ulong GiB = 1UL << 30;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [TestMethod]
    public void Capacity_UsesUnroundedBytesFromTheSameSnapshot()
    {
        var readout = MemoryReadout.From(Snapshot(new CommitCharge(14 * GiB, 40 * GiB)), TimeZoneInfo.Utc, Inv);

        Assert.AreEqual("35.0 %", readout.CommitCapacity.Utilization);
        Assert.AreEqual("26.0 GiB", readout.CommitCapacity.Headroom);
        Assert.AreEqual(string.Empty, readout.CommitCapacity.Status);
        Assert.AreEqual("14.0 GiB", readout.CommitUsed);
        Assert.AreEqual("40.0 GiB", readout.CommitLimit);
    }

    [TestMethod]
    [DataRow(0UL, 1024UL, "0.0 %", "1.0 KiB")]
    [DataRow(1024UL, 1024UL, "100.0 %", "0 B")]
    [DataRow(1UL, 3UL, "33.3 %", "2 B")]
    [DataRow(2UL, 3UL, "66.7 %", "1 B")]
    [DataRow(1023UL, 1024UL, "99.9 %", "1 B")]
    public void Capacity_ZeroFullAndFractionalReadingsRemainHonest(ulong used, ulong limit, string utilization, string headroom)
    {
        var capacity = CommitCapacityReadout.From(new CommitCharge(used, limit), Inv);

        Assert.AreEqual(utilization, capacity.Utilization);
        Assert.AreEqual(headroom, capacity.Headroom);
        Assert.AreEqual(string.Empty, capacity.Status);
    }

    [TestMethod]
    public void Capacity_LargeValuesAvoidOverflowAndPreserveOneByteHeadroom()
    {
        var capacity = CommitCapacityReadout.From(new CommitCharge(ulong.MaxValue - 1, ulong.MaxValue), Inv);

        Assert.AreEqual("100.0 %", capacity.Utilization, "Utilization is explicitly rounded to one decimal place.");
        Assert.AreEqual("1 B", capacity.Headroom, "Subtract before display formatting or floating-point conversion.");
        var empty = CommitCapacityReadout.From(new CommitCharge(0, ulong.MaxValue), Inv);
        Assert.AreEqual("0.0 %", empty.Utilization);
        Assert.AreEqual("16.0 EiB", empty.Headroom);
    }

    [TestMethod]
    public void MissingCommit_IsUnavailableIndependentlyOfPhysicalSource()
    {
        var readout = MemoryReadout.From(new(DateTimeOffset.UnixEpoch,
            new PhysicalMemory(8 * GiB, 4 * GiB, 50), null, []), TimeZoneInfo.Utc, Inv);

        Assert.AreEqual("8.0 GiB", readout.Total);
        Assert.AreEqual("unavailable", readout.CommitCapacity.Utilization);
        Assert.AreEqual("unavailable", readout.CommitCapacity.Headroom);
        StringAssert.Contains(readout.CommitCapacity.Status, "no commit reading");

        var commitOnly = MemoryReadout.From(Snapshot(new CommitCharge(1, 2)), TimeZoneInfo.Utc, Inv);
        Assert.AreEqual("unavailable", commitOnly.Total);
        Assert.AreEqual("50.0 %", commitOnly.CommitCapacity.Utilization);
        Assert.AreEqual("1 B", commitOnly.CommitCapacity.Headroom);
    }

    [TestMethod]
    [DataRow(3UL, 2UL)]
    [DataRow(ulong.MaxValue, 1UL)]
    public void UsedAboveLimit_IsUnavailableWithoutClampingOrChangingRawCards(ulong used, ulong limit)
    {
        var readout = MemoryReadout.From(Snapshot(new CommitCharge(used, limit)), TimeZoneInfo.Utc, Inv);

        Assert.AreEqual("unavailable", readout.CommitCapacity.Utilization);
        Assert.AreEqual("unavailable", readout.CommitCapacity.Headroom);
        StringAssert.Contains(readout.CommitCapacity.Status, "used exceeds the current limit");
        Assert.AreNotEqual("unavailable", readout.CommitUsed);
        Assert.AreNotEqual("unavailable", readout.CommitLimit);
    }

    [TestMethod]
    public void Capacity_RespectsExplicitCulture()
    {
        var readout = MemoryReadout.From(Snapshot(new CommitCharge(GiB / 2, 2 * GiB)),
            TimeZoneInfo.Utc, CultureInfo.GetCultureInfo("de-DE"));

        Assert.AreEqual("25,0 %", readout.CommitCapacity.Utilization);
        Assert.AreEqual("1,5 GiB", readout.CommitCapacity.Headroom);
    }

    [TestMethod]
    public void Apply_RecomputesChangingLimitsAndClearsStaleCapacityOnFailureThenRecovers()
    {
        var vm = new MainViewModel();
        var changes = new List<string?>();
        vm.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        vm.Apply(Snapshot(new CommitCharge(512, 1024)));
        var first = vm.Readout;
        vm.Apply(Snapshot(new CommitCharge(512, 2048)));
        Assert.AreEqual(CommitCapacityReadout.From(new CommitCharge(512, 2048)), vm.Readout.CommitCapacity);
        Assert.AreEqual("512 B", first.CommitCapacity.Headroom);

        vm.Apply(Snapshot(new CommitCharge(512, 256)));
        Assert.AreEqual("unavailable", vm.Readout.CommitCapacity.Headroom);
        vm.ApplyError(new InvalidOperationException("synthetic source error"), DateTimeOffset.UnixEpoch);
        Assert.AreEqual("unavailable", vm.Readout.CommitCapacity.Utilization);
        Assert.AreEqual("unavailable", vm.Readout.CommitCapacity.Headroom);
        vm.Apply(Snapshot(new CommitCharge(0, 1024)));
        Assert.AreEqual("1.0 KiB", vm.Readout.CommitCapacity.Headroom);
        Assert.AreEqual(string.Empty, vm.Readout.CommitCapacity.Status);
        Assert.AreEqual(5, changes.Count(n => n == nameof(MainViewModel.Readout)));
    }

    [TestMethod]
    public void Waiting_DoesNotPresentAnUnsampledZero()
    {
        Assert.AreEqual("…", new MainViewModel().Readout.CommitCapacity.Utilization);
        Assert.AreEqual("…", MemoryReadout.Waiting.CommitCapacity.Headroom);
    }

    [TestMethod]
    public void Summary_UsesSameDerivedValuesWithInvariantCultureAndPagefileContext()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var snapshot = Snapshot(new CommitCharge(14 * GiB, 40 * GiB));
            var text = MemorySummary.Format(snapshot);

            StringAssert.Contains(text, "Commit utilization (derived): 35.0 %");
            StringAssert.Contains(text, "Commit headroom (current limit minus used): 26.0 GiB");
            StringAssert.Contains(text, "Commit utilization = used / current limit x 100");
            StringAssert.Contains(text, CommitCapacityReadout.PagefileContext);
            StringAssert.Contains(text, "1970-01-01T00:00:00.0000000+00:00");
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [TestMethod]
    public void Summary_MissingOrInconsistentCapacityStaysUnavailableWithSafeExplanation()
    {
        var missing = MemorySummary.Format(Snapshot(null));
        var invalid = MemorySummary.Format(Snapshot(new CommitCharge(3, 2)));

        StringAssert.Contains(missing, "Commit utilization (derived): unavailable");
        StringAssert.Contains(missing, "Commit headroom (current limit minus used): unavailable");
        StringAssert.Contains(invalid, "Commit utilization (derived): unavailable");
        StringAssert.Contains(invalid, "used exceeds the current limit");
        StringAssert.Contains(invalid, "Commit used: 3 B");
        StringAssert.Contains(invalid, "Commit limit: 2 B");
    }

    private static MemorySnapshot Snapshot(CommitCharge? commit) => new(DateTimeOffset.UnixEpoch, null, commit, []);
}
