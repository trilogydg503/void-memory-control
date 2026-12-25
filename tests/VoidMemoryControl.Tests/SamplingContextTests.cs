using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class SamplingContextTests
{
    private static MemorySnapshot Snapshot(int seconds, TimeSpan interval, long generation) =>
        new(DateTimeOffset.UnixEpoch.AddSeconds(seconds), new PhysicalMemory(100, 50, 50), null, [])
        { SamplingContext = new SamplingContext(interval, generation) };

    [TestMethod]
    public void Cadence_ContextChangesOnlyAtActualTransitions()
    {
        var cadence = new SamplingCadence(TimeSpan.FromSeconds(1));
        Assert.IsTrue(cadence.TryTakeSample(out var initial));
        cadence.Interval = TimeSpan.FromSeconds(1);
        Assert.IsTrue(cadence.TryTakeSample(out var unchanged));
        Assert.AreEqual(initial, unchanged);
        cadence.Interval = TimeSpan.FromSeconds(5);
        Assert.IsTrue(cadence.TryTakeSample(out var slow));
        cadence.IsPaused = true;
        cadence.IsPaused = true;
        Assert.IsFalse(cadence.TryTakeSample());
        cadence.IsPaused = false;
        Assert.IsTrue(cadence.TryTakeSample(out var restored));
        Assert.AreEqual(new SamplingContext(TimeSpan.FromSeconds(1), 0), initial);
        Assert.AreEqual(new SamplingContext(TimeSpan.FromSeconds(5), 1), slow);
        Assert.AreEqual(new SamplingContext(TimeSpan.FromSeconds(5), 3), restored);
    }

    [TestMethod]
    public void Timeline_LatePrePauseReadingCannotConsumeTheRestoredGenerationBoundary()
    {
        var vm = new MainViewModel { SamplingIntervalSeconds = 5 };
        var slow = TimeSpan.FromSeconds(5);
        vm.Apply(Snapshot(0, slow, 1));
        vm.SetPaused(true);
        vm.SetPaused(false);
        vm.Apply(Snapshot(1, slow, 1)); // Started before pause; delivered after restore.
        vm.Apply(Snapshot(6, slow, 3)); // Gap is below the 12.5 s threshold; epoch must break it.
        vm.Apply(Snapshot(11, slow, 3));
        CollectionAssert.AreEqual(new[] { true, true, true, false },
            MemoryTimeline.Project(vm.HistoryPoints).Select(v => v.StartsSegment).ToArray());
    }

    [TestMethod]
    public async Task Loop_ReadingRetainsContextFromBeforeAnInflightIntervalChange()
    {
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var snapshots = new List<MemorySnapshot>();
        var calls = 0;
        var sampler = new PeriodicSampler(new BlockingSampler(() =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
            }
            return new MemorySnapshot(DateTimeOffset.UnixEpoch, null, null, []);
        }), PeriodicSampler.MinimumInterval,
        snapshot => { snapshots.Add(snapshot); if (snapshots.Count == 2) finished.TrySetResult(); },
        error => finished.TrySetException(error));
        try
        {
            sampler.Start();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            sampler.SamplingInterval = TimeSpan.FromSeconds(5);
            sampler.IsPaused = true;
            sampler.IsPaused = false;
            release.Set();
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally { release.Set(); await sampler.DisposeAsync(); }
        Assert.AreEqual(new SamplingContext(PeriodicSampler.MinimumInterval, 0), snapshots[0].SamplingContext);
        Assert.AreEqual(new SamplingContext(TimeSpan.FromSeconds(5), 3), snapshots[1].SamplingContext);
    }

    private sealed class BlockingSampler(Func<MemorySnapshot> read) : IMemorySampler
    {
        public MemorySnapshot Sample() => read();
    }
}
