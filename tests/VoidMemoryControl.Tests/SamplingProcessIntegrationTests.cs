using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Processes;
using VoidMemoryControl.Tests.Fakes;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class SamplingProcessIntegrationTests
{
    [TestMethod]
    [DataRow(2)]
    [DataRow(5)]
    public async Task OneTimer_SlowRamLeavesProcessServiceAtFiveSecondCadence(int intervalPulses)
    {
        var time = new ManualTimeProvider();
        var starts = new List<long>();
        using var captureFinished = new ManualResetEventSlim();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var samples = 0;
        var pulse = -1;
        await using var processes = new ProcessRefreshService(new FakeInventory(),
            new FakeClock(DateTimeOffset.UnixEpoch), update =>
            {
                if (update.IsRefreshing) starts.Add(time.GetTimestamp() / TimeSpan.TicksPerSecond);
                else captureFinished.Set();
            }, time);
        PeriodicSampler? sampler = null;
        // Only the physical timer is accelerated. The service sees explicit logical seconds.
        sampler = new PeriodicSampler(new FakeSampler(), PeriodicSampler.MinimumInterval,
            _ => Interlocked.Increment(ref samples), error => completed.TrySetException(error),
            onPulse: () =>
            {
                pulse++;
                captureFinished.Reset();
                if (processes.TryRefresh() && !captureFinished.Wait(TimeSpan.FromSeconds(5)))
                    throw new TimeoutException("Fake inventory did not finish.");
                if (pulse == 10)
                {
                    sampler!.IsPaused = true;
                    completed.TrySetResult();
                }
                time.AdvanceSecond();
            })
        { SamplingInterval = PeriodicSampler.MinimumInterval * intervalPulses };
        try
        {
            sampler.Start();
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { await sampler.DisposeAsync(); }
        CollectionAssert.AreEqual(new long[] { 0, 5, 10 }, starts);
        Assert.AreEqual(10 / intervalPulses + 1, Volatile.Read(ref samples));
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Interlocked.Read(ref _ticks);
        public void AdvanceSecond() => Interlocked.Add(ref _ticks, TimeSpan.TicksPerSecond);
    }

    private sealed class FakeInventory : IProcessInventory
    {
        public ProcessInventorySnapshot Capture(CancellationToken cancellationToken = default) =>
            new(DateTimeOffset.UnixEpoch, [], []);
    }

    private sealed class FakeSampler : IMemorySampler
    {
        public MemorySnapshot Sample() => new(DateTimeOffset.UnixEpoch, null, null, []);
    }
}
