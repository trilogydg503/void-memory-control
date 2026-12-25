namespace VoidMemoryControl.Core.Threading;

/// <summary>
/// Coalesces producer updates into one pending scheduled delivery. Superseded values are discarded.
/// The scheduler must enqueue asynchronously; the consumer runs on that scheduler's thread.
/// </summary>
public sealed class LatestValueDispatcher<T>(Action<Action> schedule, Action<T> consume) : IDisposable
{
    private readonly Action<Action> _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
    private readonly Action<T> _consume = consume ?? throw new ArgumentNullException(nameof(consume));
    private readonly object _gate = new();
    private T? _latest;
    private bool _pending;
    private bool _disposed;

    public void Publish(T value)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _latest = value;
            if (_pending) return;
            _pending = true;
        }

        try
        {
            _schedule(Deliver);
        }
        catch
        {
            lock (_gate) { _pending = false; _latest = default; }
            throw;
        }
    }

    private void Deliver()
    {
        T value;
        lock (_gate)
        {
            if (_disposed) return;
            value = _latest!;
            _latest = default;
            _pending = false;
        }

        _consume(value);
    }

    public void Dispose()
    {
        lock (_gate) { _disposed = true; _latest = default; }
    }
}
