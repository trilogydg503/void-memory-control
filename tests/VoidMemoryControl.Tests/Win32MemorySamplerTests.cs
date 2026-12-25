using System.Diagnostics;
using VoidMemoryControl.Tests.Fakes;
using VoidMemoryControl.Windows.Memory;

namespace VoidMemoryControl.Tests;

/// <summary>
/// Read-only checks against the real host APIs. They only query memory; nothing is modified.
/// </summary>
[TestClass]
[TestCategory("RealHost")]
public sealed class Win32MemorySamplerTests
{
    private const ulong GiB = 1UL << 30;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void Sample_OnRealHost_ReturnsCompletePlausibleSnapshot()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero));
        var sampler = new Win32MemorySampler(clock);

        var snapshot = sampler.Sample();

        Assert.IsEmpty(snapshot.Issues, string.Join("; ", snapshot.Issues));
        Assert.IsTrue(snapshot.IsComplete);
        Assert.AreEqual(clock.UtcNow, snapshot.Timestamp);

        var physical = snapshot.Physical!;
        Assert.IsGreaterThanOrEqualTo(1 * GiB, physical.TotalBytes, "Total physical is implausibly small.");
        Assert.IsLessThanOrEqualTo(physical.TotalBytes, physical.AvailableBytes);
        Assert.IsLessThanOrEqualTo(100u, physical.LoadPercent);

        var commit = snapshot.Commit!;
        Assert.IsGreaterThan(0UL, commit.UsedBytes);
        Assert.IsLessThanOrEqualTo(commit.LimitBytes, commit.UsedBytes, "Commit used exceeds limit.");
    }

    [TestMethod]
    public void Sample_OnRealHost_LogsCallDuration()
    {
        var sampler = new Win32MemorySampler(new FakeClock(DateTimeOffset.UnixEpoch));
        var stopwatch = new Stopwatch();

        for (var i = 0; i < 5; i++)
        {
            stopwatch.Restart();
            var snapshot = sampler.Sample();
            stopwatch.Stop();

            Assert.IsTrue(snapshot.IsComplete);
            TestContext.WriteLine($"Sample {i}: {stopwatch.Elapsed.TotalMilliseconds:0.000} ms");
        }
    }
}
