using VoidMemoryControl.Core.Time;

namespace VoidMemoryControl.Core.Processes;

public sealed record ProcessRefreshUpdate(ProcessInventorySnapshot? Snapshot, bool IsRefreshing);

/// <summary>
/// Background inventory refresh, driven by existing app ticks or a manual request, with no timer.
/// At most one capture runs. Pause/exit cancels it. Publication never waits for the UI.
/// </summary>
public sealed class ProcessRefreshService : IAsyncDisposable
{
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);
    private readonly object _gate = new();
    private readonly IProcessInventory _inventory;
    private readonly IClock _clock;
    private readonly TimeProvider _timeProvider;
    private readonly Action<ProcessRefreshUpdate> _publish;
    private CancellationTokenSource? _capture;
    private Task _active = Task.CompletedTask;
    private long? _lastStarted;
    private ProcessInventorySnapshot? _latest;
    private bool _paused;
    private bool _disposed;

    public ProcessRefreshService(IProcessInventory inventory, IClock clock,
        Action<ProcessRefreshUpdate> publish, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(publish);
        _inventory = inventory;
        _clock = clock;
        _publish = publish;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public bool TryRefresh(bool force = false)
    {
        lock (_gate)
        {
            if (_disposed || _paused || _capture is not null) return false;
            if (!force && _lastStarted is { } last && _timeProvider.GetElapsedTime(last) < RefreshInterval) return false;
            _lastStarted = _timeProvider.GetTimestamp();
            var cancellation = new CancellationTokenSource();
            _capture = cancellation;
            try
            {
                _publish(new ProcessRefreshUpdate(_latest, true));
                _active = Task.Run(() => Capture(cancellation));
            }
            catch
            {
                _capture = null;
                _lastStarted = null;
                cancellation.Dispose();
                throw;
            }
            return true;
        }
    }

    public void SetPaused(bool paused)
    {
        lock (_gate)
        {
            if (_paused == paused) return;
            _paused = paused;
            if (paused) _capture?.Cancel();
            else _lastStarted = null;
        }
    }

    private void Capture(CancellationTokenSource cancellation)
    {
        ProcessInventorySnapshot? result = null;
        try
        {
            result = _inventory.Capture(cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error)
        {
            // Keep potentially sensitive exception messages out of the UI and routine diagnostics.
            result = new ProcessInventorySnapshot(_clock.UtcNow, [],
                [$"Process capture unavailable ({error.GetType().Name}). Refresh to try again."]);
        }
        finally
        {
            lock (_gate)
            {
                if (!cancellation.IsCancellationRequested && result is not null) _latest = result;
                _capture = null;
                cancellation.Dispose();
                if (!_disposed) _publish(new ProcessRefreshUpdate(_latest, false));
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task active;
        lock (_gate)
        {
            _disposed = true;
            _capture?.Cancel();
            active = _active;
        }

        await active.ConfigureAwait(false);
    }
}
