using VoidMemoryControl.Core.Processes;
using VoidMemoryControl.Tests.Fakes;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class ProcessRefreshFailureTests
{
    [TestMethod]
    public async Task PublicationFailureBeforeStartDoesNotLeakCaptureGate()
    {
        var fail = true;
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var service = new ProcessRefreshService(new Inventory(), new FakeClock(DateTimeOffset.UnixEpoch), update =>
        {
            if (fail) throw new InvalidOperationException("scheduler unavailable");
            if (!update.IsRefreshing) completed.TrySetResult();
        });

        Assert.ThrowsExactly<InvalidOperationException>(() => service.TryRefresh());
        fail = false;
        Assert.IsTrue(service.TryRefresh());
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task DuplicateVisibleNotificationDoesNotResetCadenceButResumeDoes()
    {
        var time = new Time();
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var service = new ProcessRefreshService(new Inventory(), new FakeClock(DateTimeOffset.UnixEpoch),
            update => { if (!update.IsRefreshing) first.TrySetResult(); }, time);

        Assert.IsTrue(service.TryRefresh());
        await first.Task.WaitAsync(TimeSpan.FromSeconds(5));
        time.Ticks = TimeSpan.FromSeconds(2).Ticks;
        service.SetPaused(false);
        Assert.IsFalse(service.TryRefresh());
        service.SetPaused(true);
        service.SetPaused(false);
        Assert.IsTrue(service.TryRefresh());
    }

    private sealed class Inventory : IProcessInventory
    {
        public ProcessInventorySnapshot Capture(CancellationToken cancellationToken = default) =>
            new(DateTimeOffset.UnixEpoch, [], []);
    }

    private sealed class Time : TimeProvider
    {
        public long Ticks { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Ticks;
    }
}
