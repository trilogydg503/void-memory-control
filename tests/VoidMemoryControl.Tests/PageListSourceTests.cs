using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Tests.Fakes;
using VoidMemoryControl.Windows.Memory;

namespace VoidMemoryControl.Tests;

/// <summary>
/// Standby/modified/free page lists (ADR 0002 increment 3). Real-host tests only read the local
/// PDH \Memory counters; fakes cover failure handling. Nothing here changes host memory.
/// </summary>
[TestClass]
public sealed class PageListSourceTests
{
    private const ulong MiB = 1UL << 20;
    private const ulong GiB = 1UL << 30;
    private static readonly DateTimeOffset At = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestCategory("RealHost")]
    public void RealSampler_ReadsPageListsThatAgreeWithAvailable()
    {
        using var sampler = new Win32MemorySampler(new FakeClock(At));

        var snapshot = sampler.Sample();

        Assert.IsEmpty(snapshot.Issues, string.Join("; ", snapshot.Issues));
        var lists = snapshot.PageLists;
        Assert.IsNotNull(lists);
        var physical = snapshot.Physical!;
        Assert.IsGreaterThan(0UL, lists.StandbyBytes + lists.FreeBytes);
        Assert.IsLessThanOrEqualTo(physical.TotalBytes + 256 * MiB, lists.StandbyBytes + lists.ModifiedBytes + lists.FreeBytes);

        // Read moments apart while other tests run, so allow drift (Compare-VmcMemory.ps1 checks 64 MiB serially).
        var parts = (double)(lists.StandbyBytes + lists.FreeBytes);
        var allowed = Math.Max(512.0 * MiB, physical.TotalBytes * 0.05);
        Assert.IsLessThanOrEqualTo(allowed, Math.Abs(parts - physical.AvailableBytes),
            $"standby + free {parts / GiB:0.00} GiB vs available {physical.AvailableBytes / (double)GiB:0.00} GiB");
    }

    [TestMethod]
    [TestCategory("RealHost")]
    public void RealQuery_KeepsOneQueryOpenAcrossReadsAndLogsCost()
    {
        using var query = new PdhPageListQuery();
        var stopwatch = new Stopwatch();

        for (var i = 0; i < 5; i++)
        {
            stopwatch.Restart();
            var ok = query.TryRead(out var standby, out _, out var free, out var failure);
            stopwatch.Stop();

            Assert.IsTrue(ok, failure);
            Assert.IsTrue(query.IsOpen);
            Assert.IsGreaterThan(0UL, standby + free);
            TestContext.WriteLine($"Read {i}: {stopwatch.Elapsed.TotalMilliseconds:0.000} ms");
        }
    }

    [TestMethod]
    [TestCategory("RealHost")]
    public void RealQuery_MissingCounterFailsWithoutThrowingAndRetriesFresh()
    {
        const string missing = @"\Memory\VMC Test Counter That Does Not Exist";
        using var query = new PdhPageListQuery(PdhPageListQuery.StandbyCounters, missing, PdhPageListQuery.FreeCounter);

        for (var i = 0; i < 2; i++)
        {
            var ok = query.TryRead(out var standby, out var modified, out var free, out var failure);

            Assert.IsFalse(ok);
            Assert.AreEqual(0UL, standby + modified + free, "A failed read must not return partial values.");
            StringAssert.Contains(failure, missing);
            StringAssert.Contains(failure, "PDH status 0x");
            Assert.IsFalse(query.IsOpen, "A failure closes the query so the next read starts fresh.");
        }
    }

    [TestMethod]
    [TestCategory("RealHost")]
    public void RealQuery_AfterDisposeReportsClosedAndDisposeIsRepeatable()
    {
        var query = new PdhPageListQuery();
        Assert.IsTrue(query.TryRead(out _, out _, out _, out var first), first);

        query.Dispose();
        query.Dispose();

        Assert.IsFalse(query.TryRead(out _, out _, out _, out var failure));
        Assert.AreEqual("the counter query is closed.", failure);
        Assert.IsFalse(query.IsOpen);
    }

    [TestMethod]
    public void Sampler_AttachesPageListsWithoutAddingIssues()
    {
        using var sampler = new Win32MemorySampler(new FakeClock(At), new GoodQuery(),
            new FakePageLists { Standby = 6 * GiB, Modified = 200 * MiB, Free = 1 * GiB });

        var snapshot = sampler.Sample();

        Assert.IsEmpty(snapshot.Issues);
        Assert.AreEqual(new MemoryPageLists(6 * GiB, 200 * MiB, 1 * GiB), snapshot.PageLists);
        Assert.AreEqual(6 * GiB + 200 * MiB, snapshot.PageLists!.CachedBytes);
    }

    [TestMethod]
    public void Sampler_PageListFailureLeavesOtherSourcesAndRecoversFresh()
    {
        var lists = new FakePageLists { Failure = "adding \\Memory\\X returned PDH status 0xC0000BB9." };
        using var sampler = new Win32MemorySampler(new FakeClock(At), new GoodQuery(), lists);

        var failed = sampler.Sample();

        Assert.IsNull(failed.PageLists);
        Assert.IsTrue(failed.IsComplete, "Physical and commit must not depend on the page-list source.");
        Assert.HasCount(1, failed.Issues);
        Assert.AreEqual(Win32MemorySampler.PageListsIssuePrefix + lists.Failure, failed.Issues[0]);
        Assert.AreEqual("unavailable", MemoryReadout.From(failed).Cached);

        lists.Failure = null;
        var recovered = sampler.Sample();
        Assert.IsNotNull(recovered.PageLists);
        Assert.IsEmpty(recovered.Issues);
    }

    [TestMethod]
    public void Sampler_SourceExceptionsBecomeIssuesButBugsPropagate()
    {
        var lists = new FakePageLists { Error = new Win32Exception(5) };
        using var sampler = new Win32MemorySampler(new FakeClock(At), new GoodQuery(), lists);

        var snapshot = sampler.Sample();
        Assert.IsNull(snapshot.PageLists);
        StringAssert.StartsWith(snapshot.Issues.Single(), Win32MemorySampler.PageListsIssuePrefix);

        lists.Error = new DllNotFoundException("pdh.dll");
        StringAssert.Contains(sampler.Sample().Issues.Single(), "pdh.dll");

        lists.Error = new InvalidOperationException("bug");
        Assert.ThrowsExactly<InvalidOperationException>(() => sampler.Sample());
    }

    [TestMethod]
    public void Sampler_CachedOverflowIsReportedNotWrapped()
    {
        using var sampler = new Win32MemorySampler(new FakeClock(At), new GoodQuery(),
            new FakePageLists { Standby = ulong.MaxValue, Modified = 1 });

        var snapshot = sampler.Sample();

        Assert.IsNull(snapshot.PageLists);
        StringAssert.StartsWith(snapshot.Issues.Single(), Win32MemorySampler.PageListsIssuePrefix);
    }

    [TestMethod]
    public void Sampler_WithoutPageListSourceAddsNoIssueAndDisposeClosesTheSource()
    {
        var plain = new Win32MemorySampler(new FakeClock(At), new GoodQuery()).Sample();
        Assert.IsNull(plain.PageLists);
        Assert.IsEmpty(plain.Issues);

        var lists = new FakePageLists();
        var sampler = new Win32MemorySampler(new FakeClock(At), new GoodQuery(), lists);
        sampler.Dispose();
        Assert.AreEqual(1, lists.DisposeCalls);
    }

    [TestMethod]
    public void PageLists_CachedIsStandbyPlusModifiedAndRealZeroesStayZero()
    {
        var lists = new MemoryPageLists(3 * GiB, 512 * MiB, 0);

        Assert.AreEqual(3 * GiB + 512 * MiB, lists.CachedBytes);
        Assert.AreEqual(0UL, lists.FreeBytes);
        Assert.ThrowsExactly<OverflowException>(() => new MemoryPageLists(ulong.MaxValue, 1, 0));
    }

    [TestMethod]
    public void Readout_FormatsFourValuesAndShowsUnavailableNotZero()
    {
        var snapshot = Snapshot() with { PageLists = new MemoryPageLists(6 * GiB, 256 * MiB, 0) };

        var readout = MemoryReadout.From(snapshot, TimeZoneInfo.Utc, CultureInfo.InvariantCulture);
        var missing = MemoryReadout.From(Snapshot(), TimeZoneInfo.Utc, CultureInfo.InvariantCulture);

        Assert.AreEqual("6.3 GiB", readout.Cached);
        Assert.AreEqual("6.0 GiB", readout.Standby);
        Assert.AreEqual("256.0 MiB", readout.Modified);
        Assert.AreEqual("0 B", readout.Free);
        Assert.AreEqual("unavailable", missing.Cached);
        Assert.AreEqual("unavailable", missing.Standby);
        Assert.AreEqual("unavailable", missing.Modified);
        Assert.AreEqual("unavailable", missing.Free);
        Assert.AreEqual("…", MemoryReadout.Waiting.Cached);
        Assert.AreEqual("…", MemoryReadout.Waiting.Free);
    }

    [TestMethod]
    public void Readout_UsesCurrentCultureDecimalSeparatorLikeOtherCards()
    {
        var snapshot = Snapshot() with { PageLists = new MemoryPageLists(GiB + GiB / 2, 0, 0) };

        var readout = MemoryReadout.From(snapshot, TimeZoneInfo.Utc, CultureInfo.GetCultureInfo("de-DE"));

        Assert.AreEqual(MemoryReadout.From(snapshot with { Physical = new PhysicalMemory(4 * GiB, GiB + GiB / 2, 60) },
            TimeZoneInfo.Utc, CultureInfo.GetCultureInfo("de-DE")).Available, readout.Standby);
    }

    [TestMethod]
    public void CopySummary_ListsPageListsSourceAndCacheExplanation()
    {
        var text = MemorySummary.Format(Snapshot() with { PageLists = new MemoryPageLists(6 * GiB, 256 * MiB, GiB) });
        var missing = MemorySummary.Format(Snapshot());

        StringAssert.Contains(text, "Cached (standby + modified): 6.3 GiB");
        StringAssert.Contains(text, "Standby (cache): 6.0 GiB");
        StringAssert.Contains(text, "Modified: 256.0 MiB");
        StringAssert.Contains(text, "Free (free + zeroed): 1.0 GiB");
        StringAssert.Contains(text, "Page lists: available.");
        StringAssert.Contains(text, "Source availability: physical available; commit available.");
        StringAssert.Contains(text, MemoryReadout.PageListSource);
        StringAssert.Contains(text, MemoryReadout.CacheDefinition);
        StringAssert.Contains(missing, "Standby (cache): unavailable");
        StringAssert.Contains(missing, "Page lists: unavailable.");
        Assert.IsLessThan(2600, text.Length);
    }

    [TestMethod]
    public void CacheWording_ExplainsStandbyIsUsefulWithoutBoosterLanguage()
    {
        StringAssert.Contains(MemoryReadout.CacheDefinition, "available");
        StringAssert.Contains(MemoryReadout.CacheDefinition, "normal use, not a shortage");
        StringAssert.Contains(MemoryReadout.PageListSource, "can differ slightly");
        foreach (var text in new[] { MemoryReadout.CacheDefinition, MemoryReadout.PageListSource })
        {
            foreach (var word in new[] { "freed", "free up", "optimi", "boost", "health", "saving", "clean", "purge", "waste" })
                Assert.IsFalse(text.Contains(word, StringComparison.OrdinalIgnoreCase), $"'{word}' in: {text}");
        }
    }

    private static MemorySnapshot Snapshot() =>
        new(At, new PhysicalMemory(16 * GiB, 8 * GiB, 50), new CommitCharge(10 * GiB, 24 * GiB), []);

    private sealed class FakePageLists : IPageListQuery
    {
        public ulong Standby = 4 * GiB;
        public ulong Modified = 100 * MiB;
        public ulong Free = 2 * GiB;
        public string? Failure;
        public Exception? Error;
        public int DisposeCalls;

        public bool TryRead(out ulong standbyBytes, out ulong modifiedBytes, out ulong freeBytes, out string failure)
        {
            if (Error is not null) throw Error;
            standbyBytes = Failure is null ? Standby : 0;
            modifiedBytes = Failure is null ? Modified : 0;
            freeBytes = Failure is null ? Free : 0;
            failure = Failure ?? string.Empty;
            return Failure is null;
        }

        public void Dispose() => DisposeCalls++;
    }

    private sealed class GoodQuery : IMemoryQuery
    {
        public bool TryReadPhysical(ref NativeMethods.MemoryStatusEx status, out int errorCode)
        {
            status.TotalPhys = 16 * GiB;
            status.AvailPhys = 8 * GiB;
            status.MemoryLoad = 50;
            errorCode = 0;
            return true;
        }

        public bool TryReadCommit(ref NativeMethods.PerformanceInformation info, uint size, out int errorCode)
        {
            info.CommitTotal = 1024;
            info.CommitLimit = 2048;
            info.PageSize = 4096;
            errorCode = 0;
            return true;
        }
    }
}
