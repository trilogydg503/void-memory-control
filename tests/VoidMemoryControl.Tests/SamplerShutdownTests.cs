using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class SamplerShutdownTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task DisposeDuringNativeRead_DiscardsResultAndDoesNotStartAnotherStream(bool fails)
    {
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var deliveries = 0;
        var errors = 0;
        var pulses = 0;
        var sampler = new PeriodicSampler(new DelegateSampler(() =>
        {
            entered.TrySetResult();
            if (!release.Wait(Timeout)) throw new TimeoutException();
            if (fails) throw new InvalidOperationException("Synthetic read failure during exit");
            return new MemorySnapshot(DateTimeOffset.UnixEpoch, null, null, []);
        }), PeriodicSampler.MinimumInterval, _ => Interlocked.Increment(ref deliveries),
            _ => Interlocked.Increment(ref errors), () => Interlocked.Increment(ref pulses));

        sampler.Start();
        try
        {
            await entered.Task.WaitAsync(Timeout);
            var disposing = sampler.DisposeAsync().AsTask();
            Assert.IsFalse(disposing.IsCompleted, "Disposal must still await the native read.");
            release.Set();
            await disposing.WaitAsync(Timeout);
            Assert.AreEqual(0, deliveries, "A stopped sampler published a late result.");
            Assert.AreEqual(0, errors, "A stopped sampler published a late error.");
            Assert.AreEqual(0, pulses, "Shutdown started another stream's refresh.");
        }
        finally
        {
            release.Set();
            try { await sampler.DisposeAsync(); }
            catch (ObjectDisposedException) { /* BUG-005 is asserted separately. */ }
        }
    }

    [TestMethod]
    public async Task DisposeBeforeStart_RejectsStartWithoutQuerying()
    {
        var reads = 0;
        var sampler = new PeriodicSampler(new DelegateSampler(() =>
        {
            Interlocked.Increment(ref reads);
            return new MemorySnapshot(DateTimeOffset.UnixEpoch, null, null, []);
        }), PeriodicSampler.MinimumInterval, _ => { }, _ => { });

        await sampler.DisposeAsync();

        Assert.ThrowsExactly<ObjectDisposedException>(sampler.Start);
        Assert.AreEqual(0, reads);
    }

    [TestMethod]
    public async Task RepeatedAndConcurrentDispose_AwaitTheSameShutdown()
    {
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sampler = new PeriodicSampler(new DelegateSampler(() =>
        {
            entered.TrySetResult();
            if (!release.Wait(Timeout)) throw new TimeoutException();
            return new MemorySnapshot(DateTimeOffset.UnixEpoch, null, null, []);
        }), PeriodicSampler.MinimumInterval, _ => { }, _ => { });
        sampler.Start();
        try
        {
            await entered.Task.WaitAsync(Timeout);
            var first = sampler.DisposeAsync().AsTask();
            var second = sampler.DisposeAsync().AsTask();
            Assert.IsFalse(first.IsCompleted);
            Assert.IsFalse(second.IsCompleted);
            release.Set();
            await Task.WhenAll(first, second).WaitAsync(Timeout);
            await sampler.DisposeAsync();
        }
        finally
        {
            release.Set();
        }
    }

    private sealed class DelegateSampler(Func<MemorySnapshot> read) : IMemorySampler
    {
        public MemorySnapshot Sample() => read();
    }
}
