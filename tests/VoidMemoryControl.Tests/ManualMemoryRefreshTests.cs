using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class ManualMemoryRefreshTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static MemorySnapshot Snapshot(int second = 0) => new(DateTimeOffset.UnixEpoch.AddSeconds(second),
        new PhysicalMemory(100, 50, 50), new CommitCharge(10, 200), []);

    [TestMethod]
    public void Request_BypassesRemainingPulsesWithoutChangingIntervalOrHistoryGeneration()
    {
        var cadence = new SamplingCadence(TimeSpan.FromSeconds(1)) { Interval = TimeSpan.FromSeconds(5) };
        Assert.IsTrue(cadence.TryTakeSample(out var before));
        Assert.IsFalse(cadence.TryTakeSample());
        Assert.IsTrue(cadence.RequestSample());
        Assert.IsFalse(cadence.RequestSample(), "Repeated clicks must not queue requests.");
        Assert.IsTrue(cadence.TryTakeSample(out var refreshed));
        Assert.AreEqual(before, refreshed, "Manual refresh must not create a false chart boundary.");
        for (var pulse = 0; pulse < 4; pulse++) Assert.IsFalse(cadence.TryTakeSample());
        Assert.IsTrue(cadence.TryTakeSample());
    }

    [TestMethod]
    public void Pause_DropsPendingRequestAndRejectsNewRequestsUntilResume()
    {
        var cadence = new SamplingCadence(TimeSpan.FromSeconds(1));
        Assert.IsTrue(cadence.RequestSample());
        cadence.IsPaused = true;
        Assert.IsFalse(cadence.RequestSample());
        Assert.IsFalse(cadence.TryTakeSample());
        cadence.IsPaused = false;
        Assert.IsTrue(cadence.RequestSample(), "Pre-pause request must no longer occupy the gate.");
        Assert.IsTrue(cadence.TryTakeSample());
    }

    [TestMethod]
    public void Command_OnlyRequestsOnGesture_PendingAndPauseAreGated_ReadingReenables()
    {
        var requests = 0;
        var vm = new MainViewModel(refreshMemory: () => { requests++; return true; });
        vm.SamplingIntervalSeconds = 5;
        vm.Apply(Snapshot());
        Assert.AreEqual(0, requests);
        vm.RefreshMemoryCommand.Execute(null);
        vm.RefreshMemoryCommand.Execute(null);
        Assert.AreEqual(1, requests);
        Assert.IsFalse(vm.RefreshMemoryCommand.CanExecute(null));
        StringAssert.Contains(vm.MemoryRefreshStatus, "next timer pulse");
        vm.Apply(Snapshot(1));
        Assert.IsTrue(vm.RefreshMemoryCommand.CanExecute(null));
        Assert.AreEqual(5, vm.SamplingIntervalSeconds);
        Assert.IsFalse(MemoryTimeline.Project(vm.HistoryPoints)[1].StartsSegment);
        vm.SetPaused(true);
        vm.RefreshMemoryCommand.Execute(null);
        Assert.AreEqual(1, requests);
        Assert.IsFalse(vm.RefreshMemoryCommand.CanExecute(null));
        vm.SetPaused(false);
        Assert.IsTrue(vm.RefreshMemoryCommand.CanExecute(null));
    }

    [TestMethod]
    public void BusyRejectionAndFailedRead_AreRetryableWithoutFakeSuccess()
    {
        var accepted = false;
        var vm = new MainViewModel(refreshMemory: () => accepted);
        vm.RefreshMemoryCommand.Execute(null);
        StringAssert.Contains(vm.MemoryRefreshStatus, "pending or in progress");
        Assert.IsTrue(vm.RefreshMemoryCommand.CanExecute(null));
        accepted = true;
        vm.RefreshMemoryCommand.Execute(null);
        vm.Apply(new MemorySnapshot(DateTimeOffset.UnixEpoch, null, null, ["Synthetic source failure"]));
        Assert.IsTrue(vm.RefreshMemoryCommand.CanExecute(null));
        Assert.AreEqual("unavailable", vm.Readout.Total);
        StringAssert.Contains(vm.Readout.Status, "Synthetic source failure");
        Assert.AreEqual(string.Empty, vm.MemoryRefreshStatus);
        Assert.IsFalse(new MainViewModel().RefreshMemoryCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task Loop_ManualRefreshRejectsBusyPendingPausedAndDisposed_NoExtraWorker()
    {
        using var releaseRead = new ManualResetEventSlim();
        using var releasePulse = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstPulse = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refreshed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        var pulses = 0;
        var sampler = new PeriodicSampler(new DelegateSampler(() =>
        {
            var call = Interlocked.Increment(ref count);
            if (call == 1)
            {
                entered.TrySetResult();
                if (!releaseRead.Wait(Timeout)) throw new TimeoutException();
            }
            return Snapshot(call);
        }), TimeSpan.FromMilliseconds(100),
            _ => { if (Volatile.Read(ref count) == 2) refreshed.TrySetResult(); },
            error => refreshed.TrySetException(error), () =>
            {
                if (Interlocked.Increment(ref pulses) != 1) return;
                firstPulse.TrySetResult();
                if (!releasePulse.Wait(Timeout)) throw new TimeoutException();
            }) { SamplingInterval = TimeSpan.FromHours(1) };
        Assert.IsFalse(sampler.RequestRefresh(), "An unstarted loop cannot fulfill a request.");
        sampler.Start();
        try
        {
            await entered.Task.WaitAsync(Timeout);
            Assert.IsFalse(sampler.RequestRefresh(), "The native read is busy.");
            releaseRead.Set();
            await firstPulse.Task.WaitAsync(Timeout);
            Assert.IsTrue(sampler.RequestRefresh());
            Assert.IsFalse(sampler.RequestRefresh(), "Only one pending request is allowed.");
            Assert.AreEqual(1, Volatile.Read(ref count), "RequestRefresh must not query inline.");
            releasePulse.Set();
            await refreshed.Task.WaitAsync(Timeout);
            Assert.AreEqual(TimeSpan.FromHours(1), sampler.SamplingInterval);
            sampler.IsPaused = true;
            Assert.IsFalse(sampler.RequestRefresh());
        }
        finally
        {
            releaseRead.Set();
            releasePulse.Set();
            await sampler.DisposeAsync();
        }
        Assert.IsFalse(sampler.RequestRefresh());
        Assert.AreEqual(2, Volatile.Read(ref count));
    }

    private sealed class DelegateSampler(Func<MemorySnapshot> read) : IMemorySampler
    {
        public MemorySnapshot Sample() => read();
    }
}
