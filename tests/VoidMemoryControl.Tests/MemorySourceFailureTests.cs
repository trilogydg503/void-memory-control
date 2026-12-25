using System.ComponentModel;
using System.Runtime.InteropServices;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Tests.Fakes;
using VoidMemoryControl.Windows.Memory;

namespace VoidMemoryControl.Tests;

/// <summary>Native-response injection only: never changes host memory, processes or clipboard.</summary>
[TestClass]
public sealed class MemorySourceFailureTests
{
    private const ulong GiB = 1UL << 30;
    private readonly FakeClock _clock = new(DateTimeOffset.UnixEpoch);

    [TestMethod]
    public void SuccessfulResponses_UseNativeUnitsAndInitializedStructureSizes()
    {
        var query = new FakeQuery();
        var snapshot = new Win32MemorySampler(_clock, query).Sample();

        Assert.IsTrue(snapshot.IsComplete);
        Assert.IsEmpty(snapshot.Issues);
        Assert.AreEqual(_clock.UtcNow, snapshot.Timestamp);
        Assert.IsNull(snapshot.SamplingContext, "Only the scheduler attaches cadence metadata.");
        Assert.AreEqual(16 * GiB, snapshot.Physical!.TotalBytes);
        Assert.AreEqual(4 * GiB, snapshot.Physical.AvailableBytes);
        Assert.AreEqual(12 * GiB, snapshot.Physical.InUseBytes);
        Assert.AreEqual(75u, snapshot.Physical.LoadPercent);
        Assert.AreEqual(4_194_304UL, snapshot.Commit!.UsedBytes);
        Assert.AreEqual(8_388_608UL, snapshot.Commit.LimitBytes);
        Assert.AreEqual((uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>(), query.PhysicalSize);
        Assert.AreEqual((uint)Marshal.SizeOf<NativeMethods.PerformanceInformation>(), query.CommitSize);
        Assert.AreEqual(query.CommitSize, query.CommitArgumentSize);
        Assert.AreEqual(1, query.PhysicalCalls);
        Assert.AreEqual(1, query.CommitCalls);
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(false, false)]
    public void FailedNativeReturn_IgnoresOutputAndPreservesOtherSource(bool physicalOk, bool commitOk)
    {
        // The fake fills plausible buffers even on failure; failed output must never become data.
        var query = new FakeQuery { PhysicalSuccess = physicalOk, CommitSuccess = commitOk };
        var snapshot = new Win32MemorySampler(_clock, query).Sample();

        Assert.IsFalse(snapshot.IsComplete);
        Assert.AreEqual(physicalOk, snapshot.Physical is not null);
        Assert.AreEqual(commitOk, snapshot.Commit is not null);
        Assert.HasCount((physicalOk ? 0 : 1) + (commitOk ? 0 : 1), snapshot.Issues);
        if (!physicalOk)
            CollectionAssert.Contains(snapshot.Issues.ToArray(),
                $"Physical memory unavailable (GlobalMemoryStatusEx): {new Win32Exception(5).Message}");
        if (!commitOk)
            CollectionAssert.Contains(snapshot.Issues.ToArray(),
                $"Commit charge unavailable (GetPerformanceInfo): {new Win32Exception(87).Message}");
        var readout = MemoryReadout.From(snapshot);
        if (!physicalOk) Assert.AreEqual("unavailable", readout.Total);
        if (!commitOk) Assert.AreEqual("unavailable", readout.CommitUsed);
        Assert.AreEqual(1, query.PhysicalCalls);
        Assert.AreEqual(1, query.CommitCalls, "A physical source failure must not skip commit.");
    }

    [TestMethod]
    [DataRow("zero total")]
    [DataRow("available above total")]
    [DataRow("load above 100")]
    public void InvalidPhysicalResponse_BecomesUnavailableWithoutLosingCommit(string invalid)
    {
        var query = new FakeQuery();
        switch (invalid)
        {
            case "zero total": query.Physical.TotalPhys = 0; query.Physical.AvailPhys = 0; break;
            case "available above total": query.Physical.AvailPhys = query.Physical.TotalPhys + 1; break;
            case "load above 100": query.Physical.MemoryLoad = 101; break;
            default: Assert.Fail("Unknown test case."); break;
        }

        var snapshot = new Win32MemorySampler(_clock, query).Sample();

        Assert.IsNull(snapshot.Physical);
        Assert.IsNotNull(snapshot.Commit);
        Assert.HasCount(1, snapshot.Issues);
        StringAssert.StartsWith(snapshot.Issues[0], "Physical memory unavailable (GlobalMemoryStatusEx):");
    }

    [TestMethod]
    [DataRow("zero page size")]
    [DataRow("zero limit")]
    [DataRow("used overflow")]
    [DataRow("limit overflow")]
    public void InvalidCommitResponse_BecomesUnavailableWithoutLosingPhysical(string invalid)
    {
        var query = new FakeQuery();
        switch (invalid)
        {
            case "zero page size": query.Commit.PageSize = 0; break;
            case "zero limit": query.Commit.CommitLimit = 0; break;
            case "used overflow": query.Commit.CommitTotal = nuint.MaxValue; break;
            case "limit overflow": query.Commit.CommitLimit = nuint.MaxValue; break;
            default: Assert.Fail("Unknown test case."); break;
        }

        var snapshot = new Win32MemorySampler(_clock, query).Sample();

        Assert.IsNotNull(snapshot.Physical);
        Assert.IsNull(snapshot.Commit);
        Assert.HasCount(1, snapshot.Issues);
        StringAssert.StartsWith(snapshot.Issues[0], "Commit charge unavailable (GetPerformanceInfo):");
    }

    [TestMethod]
    [DataRow(true, "win32")]
    [DataRow(false, "win32")]
    [DataRow(true, "dll")]
    [DataRow(false, "dll")]
    [DataRow(true, "entry point")]
    [DataRow(false, "entry point")]
    public void ExpectedSourceException_IsIsolatedToThatSource(bool physicalFails, string failure)
    {
        Exception error = failure switch
        {
            "win32" => new Win32Exception(5),
            "dll" => new DllNotFoundException("synthetic missing library"),
            "entry point" => new EntryPointNotFoundException("synthetic missing function"),
            _ => throw new ArgumentException("Unknown test case."),
        };
        var query = new FakeQuery
        {
            PhysicalError = physicalFails ? error : null,
            CommitError = physicalFails ? null : error,
        };

        var snapshot = new Win32MemorySampler(_clock, query).Sample();

        Assert.AreEqual(!physicalFails, snapshot.Physical is not null);
        Assert.AreEqual(physicalFails, snapshot.Commit is not null);
        Assert.HasCount(1, snapshot.Issues);
        Assert.AreEqual(1, query.PhysicalCalls);
        Assert.AreEqual(1, query.CommitCalls);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UnexpectedProgrammingError_PropagatesInsteadOfBecomingUnavailable(bool physicalFails)
    {
        var error = new InvalidOperationException("synthetic programming error");
        var query = new FakeQuery
        {
            PhysicalError = physicalFails ? error : null,
            CommitError = physicalFails ? null : error,
        };

        var thrown = Assert.ThrowsExactly<InvalidOperationException>(() => new Win32MemorySampler(_clock, query).Sample());

        Assert.AreSame(error, thrown);
    }

    [TestMethod]
    public void Recovery_UsesNewReadingsAndTimestampWithoutRetainingIssuesOrValues()
    {
        var query = new FakeQuery();
        var sampler = new Win32MemorySampler(_clock, query);
        var first = sampler.Sample();
        query.PhysicalSuccess = query.CommitSuccess = false;
        var failed = sampler.Sample();
        query.PhysicalSuccess = query.CommitSuccess = true;
        query.Physical.AvailPhys = 8 * GiB;
        query.Commit.CommitTotal = 512;
        _clock.UtcNow += TimeSpan.FromSeconds(1);

        var recovered = sampler.Sample();

        Assert.IsNull(failed.Physical);
        Assert.IsNull(failed.Commit);
        Assert.HasCount(2, failed.Issues);
        Assert.IsEmpty(recovered.Issues);
        Assert.IsTrue(recovered.IsComplete);
        Assert.AreEqual(_clock.UtcNow, recovered.Timestamp);
        Assert.AreEqual(8 * GiB, recovered.Physical!.AvailableBytes);
        Assert.AreEqual(2_097_152UL, recovered.Commit!.UsedBytes);
        Assert.AreEqual(4 * GiB, first.Physical!.AvailableBytes);
        Assert.IsEmpty(first.Issues);
    }

    [TestMethod]
    public void GenuineZeroReadings_RemainZeroAndComplete()
    {
        var query = new FakeQuery();
        query.Physical.AvailPhys = query.Physical.TotalPhys;
        query.Physical.MemoryLoad = 0;
        query.Commit.CommitTotal = 0;

        var snapshot = new Win32MemorySampler(_clock, query).Sample();

        Assert.IsTrue(snapshot.IsComplete);
        Assert.IsEmpty(snapshot.Issues);
        Assert.AreEqual(0UL, snapshot.Physical!.InUseBytes);
        Assert.AreEqual(0u, snapshot.Physical.LoadPercent);
        Assert.AreEqual(0UL, snapshot.Commit!.UsedBytes);
    }

    [TestMethod]
    public void LargeNativePageCounts_Preserve64BitValues()
    {
        var query = new FakeQuery();
        query.Commit.CommitTotal = nuint.CreateChecked(1UL << 32);
        query.Commit.CommitLimit = nuint.CreateChecked(1UL << 33);
        query.Commit.PageSize = 65536;

        var snapshot = new Win32MemorySampler(_clock, query).Sample();

        Assert.IsTrue(snapshot.IsComplete);
        Assert.AreEqual(1UL << 48, snapshot.Commit!.UsedBytes);
        Assert.AreEqual(1UL << 49, snapshot.Commit.LimitBytes);
    }

    [TestMethod]
    public void NativeStructures_MatchDocumentedX64Layout()
    {
        Assert.AreEqual(8, IntPtr.Size);
        Assert.AreEqual(64, Marshal.SizeOf<NativeMethods.MemoryStatusEx>());
        Assert.AreEqual(new IntPtr(8), Marshal.OffsetOf<NativeMethods.MemoryStatusEx>(nameof(NativeMethods.MemoryStatusEx.TotalPhys)));
        Assert.AreEqual(104, Marshal.SizeOf<NativeMethods.PerformanceInformation>());
        Assert.AreEqual(new IntPtr(8), Marshal.OffsetOf<NativeMethods.PerformanceInformation>(nameof(NativeMethods.PerformanceInformation.CommitTotal)));
        Assert.AreEqual(new IntPtr(80), Marshal.OffsetOf<NativeMethods.PerformanceInformation>(nameof(NativeMethods.PerformanceInformation.PageSize)));
    }

    private sealed class FakeQuery : IMemoryQuery
    {
        public NativeMethods.MemoryStatusEx Physical = new() { TotalPhys = 16 * GiB, AvailPhys = 4 * GiB, MemoryLoad = 75 };
        public NativeMethods.PerformanceInformation Commit = new() { CommitTotal = 1024, CommitLimit = 2048, PageSize = 4096 };
        public bool PhysicalSuccess = true;
        public bool CommitSuccess = true;
        public Exception? PhysicalError;
        public Exception? CommitError;
        public int PhysicalCalls;
        public int CommitCalls;
        public uint PhysicalSize;
        public uint CommitSize;
        public uint CommitArgumentSize;

        public bool TryReadPhysical(ref NativeMethods.MemoryStatusEx status, out int errorCode)
        {
            PhysicalCalls++;
            PhysicalSize = status.Length;
            if (PhysicalError is not null) throw PhysicalError;
            status = Physical;
            errorCode = PhysicalSuccess ? 0 : 5;
            return PhysicalSuccess;
        }

        public bool TryReadCommit(ref NativeMethods.PerformanceInformation info, uint size, out int errorCode)
        {
            CommitCalls++;
            CommitSize = info.Size;
            CommitArgumentSize = size;
            if (CommitError is not null) throw CommitError;
            info = Commit;
            errorCode = CommitSuccess ? 0 : 87;
            return CommitSuccess;
        }
    }
}
