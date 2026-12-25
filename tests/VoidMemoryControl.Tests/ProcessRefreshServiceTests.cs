using System.Collections.Concurrent;
using VoidMemoryControl.Core.Processes;
using VoidMemoryControl.Tests.Fakes;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class ProcessRefreshServiceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static ProcessInventorySnapshot Snapshot() => new(DateTimeOffset.UnixEpoch, [], []);
    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [TestMethod]
    public async Task Refresh_RespectsFiveSecondCadenceAndManualOverride()
    {
        var time = new ManualTimeProvider();
        var completed = new[] { Signal(), Signal(), Signal() };
        var finished = 0;
        await using var service = new ProcessRefreshService(new DelegateInventory(_ => Snapshot()), new FakeClock(DateTimeOffset.UnixEpoch),
            update => { if (!update.IsRefreshing) completed[Interlocked.Increment(ref finished) - 1].TrySetResult(); }, time);

        Assert.IsTrue(service.TryRefresh());
        await completed[0].Task.WaitAsync(Timeout);
        Assert.IsFalse(service.TryRefresh());
        time.Advance(TimeSpan.FromSeconds(4));
        Assert.IsFalse(service.TryRefresh());
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.IsTrue(service.TryRefresh());
        await completed[1].Task.WaitAsync(Timeout);
        Assert.IsTrue(service.TryRefresh(force: true));
        await completed[2].Task.WaitAsync(Timeout);
    }

    [TestMethod]
    public async Task Refresh_NeverOverlapsAndPauseCancelsWithoutPublishingCancelledRows()
    {
        var started = Signal();
        var finished = Signal();
        var updates = new ConcurrentQueue<ProcessRefreshUpdate>();
        using var wait = new ManualResetEventSlim();
        await using var service = new ProcessRefreshService(new DelegateInventory(token =>
        {
            started.TrySetResult();
            wait.Wait(token);
            return Snapshot();
        }), new FakeClock(DateTimeOffset.UnixEpoch), update =>
        {
            updates.Enqueue(update);
            if (!update.IsRefreshing) finished.TrySetResult();
        });

        Assert.IsTrue(service.TryRefresh());
        await started.Task.WaitAsync(Timeout);
        Assert.IsFalse(service.TryRefresh(force: true));
        service.SetPaused(true);
        await finished.Task.WaitAsync(Timeout);
        Assert.IsFalse(service.TryRefresh(force: true));
        Assert.IsTrue(updates.All(u => u.Snapshot is null));
        service.SetPaused(false);
        wait.Set();
        Assert.IsTrue(service.TryRefresh());
    }

    [TestMethod]
    public async Task Dispose_CancelsAndAwaitsWorkerWithoutUiDeliveryDependency()
    {
        var started = Signal();
        using var release = new ManualResetEventSlim();
        var publications = 0;
        var service = new ProcessRefreshService(new DelegateInventory(_ =>
        {
            started.TrySetResult();
            release.Wait(Timeout);
            return Snapshot();
        }), new FakeClock(DateTimeOffset.UnixEpoch), _ => Interlocked.Increment(ref publications));
        try
        {
            service.TryRefresh();
            await started.Task.WaitAsync(Timeout);
            var disposing = service.DisposeAsync().AsTask();
            Assert.IsFalse(disposing.IsCompleted);
            release.Set();
            await disposing.WaitAsync(Timeout);
            Assert.IsFalse(service.TryRefresh(force: true));
            Assert.AreEqual(1, Volatile.Read(ref publications), "Only the initial busy update should have been published.");
        }
        finally
        {
            release.Set();
            await service.DisposeAsync();
        }
    }

    [TestMethod]
    public async Task Refresh_UnexpectedFailureIsVisibleWithoutLeakingMessageAndNextRefreshRecovers()
    {
        var calls = 0;
        var finished = new[] { Signal(), Signal() };
        var updates = new ConcurrentQueue<ProcessRefreshUpdate>();
        var completion = 0;
        await using var service = new ProcessRefreshService(new DelegateInventory(_ =>
            Interlocked.Increment(ref calls) == 1 ? throw new InvalidOperationException(@"C:\Private\secret.exe") : Snapshot()),
            new FakeClock(DateTimeOffset.UnixEpoch), update =>
            {
                updates.Enqueue(update);
                if (!update.IsRefreshing) finished[Interlocked.Increment(ref completion) - 1].TrySetResult();
            });

        service.TryRefresh();
        await finished[0].Task.WaitAsync(Timeout);
        var error = updates.Last().Snapshot!.Issues.Single();
        StringAssert.Contains(error, "InvalidOperationException");
        Assert.IsFalse(error.Contains("secret.exe", StringComparison.Ordinal));
        Assert.IsTrue(service.TryRefresh(force: true));
        await finished[1].Task.WaitAsync(Timeout);
        Assert.IsEmpty(updates.Last().Snapshot!.Issues);
    }

    private sealed class DelegateInventory(Func<CancellationToken, ProcessInventorySnapshot> capture) : IProcessInventory
    {
        public ProcessInventorySnapshot Capture(CancellationToken cancellationToken = default) => capture(cancellationToken);
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public void Advance(TimeSpan elapsed) => _ticks += elapsed.Ticks;
    }
}
