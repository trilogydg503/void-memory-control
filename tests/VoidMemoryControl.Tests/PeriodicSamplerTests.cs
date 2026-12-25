using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Tests;

/// <summary>Uses a 10 ms interval and generous timeouts so the tests don't depend on precise timing.</summary>
[TestClass]
public sealed class PeriodicSamplerTests
{
    private static readonly TimeSpan Fast = PeriodicSampler.MinimumInterval;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static MemorySnapshot Snapshot() => new(DateTimeOffset.UnixEpoch, null, null, []);

    [TestMethod]
    public async Task Start_DeliversRepeatedSamples()
    {
        var count = 0;
        var reachedThree = new TaskCompletionSource();
        await using var sampler = new PeriodicSampler(
            new DelegateSampler(Snapshot),
            Fast,
            _ => { if (Interlocked.Increment(ref count) == 3) reachedThree.TrySetResult(); },
            ex => reachedThree.TrySetException(ex));

        sampler.Start();

        await reachedThree.Task.WaitAsync(Timeout);
    }

    [TestMethod]
    public async Task Paused_TakesNoSamples_ThenResumes()
    {
        var count = 0;
        var resumed = new TaskCompletionSource();
        await using var sampler = new PeriodicSampler(
            new DelegateSampler(Snapshot),
            Fast,
            _ => { Interlocked.Increment(ref count); resumed.TrySetResult(); },
            ex => resumed.TrySetException(ex));

        sampler.IsPaused = true;
        sampler.Start();
        await Task.Delay(200);
        Assert.AreEqual(0, Volatile.Read(ref count), "Sampled while paused.");

        sampler.IsPaused = false;
        await resumed.Task.WaitAsync(Timeout);
    }

    [TestMethod]
    public async Task SamplerException_IsReported_AndLoopContinues()
    {
        var calls = 0;
        var errors = 0;
        var recovered = new TaskCompletionSource();
        await using var sampler = new PeriodicSampler(
            new DelegateSampler(() => Interlocked.Increment(ref calls) == 1
                ? throw new InvalidOperationException("boom")
                : Snapshot()),
            Fast,
            _ => recovered.TrySetResult(),
            _ => Interlocked.Increment(ref errors));

        sampler.Start();

        await recovered.Task.WaitAsync(Timeout);
        Assert.AreEqual(1, Volatile.Read(ref errors));
    }

    [TestMethod]
    public async Task Dispose_StopsTheLoop()
    {
        var count = 0;
        var first = new TaskCompletionSource();
        var sampler = new PeriodicSampler(
            new DelegateSampler(Snapshot),
            Fast,
            _ => { Interlocked.Increment(ref count); first.TrySetResult(); },
            ex => first.TrySetException(ex));

        sampler.Start();
        await first.Task.WaitAsync(Timeout);
        await sampler.DisposeAsync();

        var afterDispose = Volatile.Read(ref count);
        await Task.Delay(100);
        Assert.AreEqual(afterDispose, Volatile.Read(ref count), "Sampled after dispose.");
    }

    [TestMethod]
    public void Constructor_RejectsIntervalBelowMinimum()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new PeriodicSampler(new DelegateSampler(Snapshot), TimeSpan.Zero, _ => { }, _ => { }));
    }

    [TestMethod]
    public async Task Start_Twice_Throws()
    {
        await using var sampler = new PeriodicSampler(new DelegateSampler(Snapshot), Fast, _ => { }, _ => { });
        sampler.Start();

        Assert.ThrowsExactly<InvalidOperationException>(sampler.Start);
    }

    private sealed class DelegateSampler(Func<MemorySnapshot> sample) : IMemorySampler
    {
        public MemorySnapshot Sample() => sample();
    }
}
