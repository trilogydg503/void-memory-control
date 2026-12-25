using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class SamplingIntervalTests
{
    private static readonly TimeSpan Pulse = TimeSpan.FromSeconds(1);
    private static MemorySnapshot Snapshot(int seconds) => new(DateTimeOffset.UnixEpoch.AddSeconds(seconds),
        new PhysicalMemory(100, 50, 50), null, []);

    [TestMethod]
    public void Cadence_DefaultSamplesEveryPulse()
    {
        var cadence = new SamplingCadence(Pulse);
        Assert.AreEqual(Pulse, cadence.Interval);
        for (var pulse = 0; pulse < 100; pulse++) Assert.IsTrue(cadence.TryTakeSample());
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(5)]
    public void Cadence_SamplesAtSelectedPulseIntervals(int seconds)
    {
        var cadence = new SamplingCadence(Pulse) { Interval = TimeSpan.FromSeconds(seconds) };
        var samples = new List<int>();
        for (var pulse = 0; pulse <= 20; pulse++)
        {
            if (cadence.TryTakeSample()) samples.Add(pulse);
        }
        CollectionAssert.AreEqual(Enumerable.Range(0, 21).Where(p => p % seconds == 0).ToArray(), samples);
    }

    [TestMethod]
    public void Cadence_ChangesTakeEffectNextPulse_IdenticalValueDoesNotReset()
    {
        var cadence = new SamplingCadence(Pulse) { Interval = TimeSpan.FromSeconds(5) };
        Assert.IsTrue(cadence.TryTakeSample());
        Assert.IsFalse(cadence.TryTakeSample());
        cadence.Interval = TimeSpan.FromSeconds(5);
        Assert.IsFalse(cadence.TryTakeSample());
        cadence.Interval = TimeSpan.FromSeconds(2);
        Assert.IsTrue(cadence.TryTakeSample());
        Assert.IsFalse(cadence.TryTakeSample());
        Assert.IsTrue(cadence.TryTakeSample());
        cadence.Interval = Pulse;
        Assert.IsTrue(cadence.TryTakeSample());
    }

    [TestMethod]
    public void Cadence_PauseAndIntervalChangesDuringPause_ResumeWithoutBackfill()
    {
        var cadence = new SamplingCadence(Pulse);
        Assert.IsTrue(cadence.TryTakeSample());
        cadence.IsPaused = true;
        cadence.Interval = TimeSpan.FromSeconds(5);
        for (var pulse = 0; pulse < 10000; pulse++) Assert.IsFalse(cadence.TryTakeSample());
        cadence.IsPaused = false;
        Assert.IsTrue(cadence.TryTakeSample());
        cadence.IsPaused = false;
        for (var pulse = 0; pulse < 4; pulse++) Assert.IsFalse(cadence.TryTakeSample());
        Assert.IsTrue(cadence.TryTakeSample());
    }

    [TestMethod]
    public void Cadence_RejectsShortOrFractionalPulseIntervals()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SamplingCadence(TimeSpan.Zero));
        var cadence = new SamplingCadence(Pulse);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => cadence.Interval = TimeSpan.Zero);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => cadence.Interval = TimeSpan.FromSeconds(1.5));
        Assert.AreEqual(Pulse, cadence.Interval);
    }

    [TestMethod]
    public void Selector_DefaultChoicesValidationAndSessionReset()
    {
        var changes = new List<TimeSpan>();
        var vm = new MainViewModel(changeSamplingInterval: changes.Add);
        CollectionAssert.AreEqual(new[] { 1, 2, 5 }, vm.SamplingIntervalsSeconds.ToArray());
        Assert.AreEqual(1, vm.SamplingIntervalSeconds);
        var notifications = new List<string?>();
        vm.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);
        vm.SamplingIntervalSeconds = 2;
        vm.SamplingIntervalSeconds = 2;
        vm.SamplingIntervalSeconds = 5;
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => vm.SamplingIntervalSeconds = 0);
        CollectionAssert.AreEqual(new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5) }, changes);
        Assert.AreEqual(2, notifications.Count(n => n == nameof(vm.SamplingDescription)));
        StringAssert.Contains(vm.SamplingDescription, "RAM: every 5 s");
        Assert.AreEqual(1, new MainViewModel().SamplingIntervalSeconds);
    }

    [TestMethod]
    public void Timeline_MixedCadencesStayContinuousWithinSegments_PauseAlwaysBreaks()
    {
        var vm = new MainViewModel();
        vm.Apply(Snapshot(0));
        vm.Apply(Snapshot(1));
        vm.SamplingIntervalSeconds = 2;
        vm.Apply(Snapshot(2));
        vm.Apply(Snapshot(4));
        vm.SamplingIntervalSeconds = 5;
        vm.Apply(Snapshot(5));
        vm.Apply(Snapshot(10));
        vm.SetPaused(true);
        vm.SetPaused(false);
        vm.Apply(Snapshot(11)); // Even a short pause must be explicit, below any gap threshold.
        vm.Apply(Snapshot(16));
        CollectionAssert.AreEqual(new[] { true, false, true, false, true, false, true, false },
            MemoryTimeline.Project(vm.HistoryPoints).Select(p => p.StartsSegment).ToArray());
        CollectionAssert.AreEqual(new[] { 1d, 1, 2, 2, 5, 5, 5, 5 },
            vm.HistoryPoints.Select(p => p.SamplingInterval!.Value.TotalSeconds).ToArray());
    }

    [TestMethod]
    public void Timeline_SlowCadenceStillBreaksOnMissingDataLongGapsAndClockReversal()
    {
        var history = new MemoryHistory();
        var slow = TimeSpan.FromSeconds(5);
        history.Add(Snapshot(0), slow);
        history.Add(Snapshot(5), slow);
        history.Add(new MemorySnapshot(DateTimeOffset.UnixEpoch.AddSeconds(10), null, null, []), slow);
        history.Add(Snapshot(15), slow);
        history.Add(Snapshot(30), slow);
        history.Add(Snapshot(29), slow);
        history.Add(Snapshot(34), slow);
        CollectionAssert.AreEqual(new[] { true, false, true, true, true, false },
            MemoryTimeline.Project(history.GetPoints()).Select(p => p.StartsSegment).ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => history.Add(Snapshot(35), TimeSpan.Zero));
        Assert.AreEqual(7, history.Count);
    }

    [TestMethod]
    public async Task Loop_PulsesContinueAtSlowRamRate_ChangesResumeAndDispose()
    {
        var samples = 0;
        var pulses = 0;
        var pulseReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var recovered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var errors = new List<Exception>();
        var sampler = new PeriodicSampler(new FakeSampler(), PeriodicSampler.MinimumInterval,
            _ =>
            {
                if (Interlocked.Increment(ref samples) >= 2) recovered.TrySetResult();
            }, error => { lock (errors) errors.Add(error); },
            onPulse: () => { if (Interlocked.Increment(ref pulses) == 5) pulseReached.TrySetResult(); })
        { SamplingInterval = TimeSpan.FromHours(1) };
        try
        {
            sampler.Start();
            await pulseReached.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(1, Volatile.Read(ref samples));
            sampler.IsPaused = true;
            sampler.SamplingInterval = PeriodicSampler.MinimumInterval;
            // Pause never changes the configured interval; resume applies it on the next pulse.
            Assert.AreEqual(PeriodicSampler.MinimumInterval, sampler.SamplingInterval);
            sampler.IsPaused = false;
            await recovered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally { await sampler.DisposeAsync(); }
        var finalSamples = Volatile.Read(ref samples);
        var finalPulses = Volatile.Read(ref pulses);
        await Task.Delay(50);
        Assert.AreEqual(finalSamples, Volatile.Read(ref samples));
        Assert.AreEqual(finalPulses, Volatile.Read(ref pulses));
        Assert.IsEmpty(errors);
    }

    private sealed class FakeSampler : IMemorySampler
    {
        public MemorySnapshot Sample() => Snapshot(0);
    }
}
