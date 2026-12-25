namespace VoidMemoryControl.Core.Memory;

/// <summary>
/// Runs one <see cref="IMemorySampler"/> on a single background timer. Ticks never overlap,
/// sampling is skipped while paused, and disposal cancels and waits for the loop to finish.
/// Callbacks run on a thread-pool thread, so marshal to the UI yourself.
/// </summary>
public sealed class PeriodicSampler : IAsyncDisposable
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMilliseconds(10);

    private readonly IMemorySampler _sampler;
    private readonly TimeSpan _pulseInterval;
    private readonly SamplingCadence _cadence;
    private readonly Action? _onPulse;
    private readonly Action<MemorySnapshot> _onSample;
    private readonly Action<Exception> _onError;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _lifetimeGate = new();
    private Task? _loop;
    private Task? _shutdown;
    private bool _sampling;

    public PeriodicSampler(
        IMemorySampler sampler,
        TimeSpan interval,
        Action<MemorySnapshot> onSample,
        Action<Exception> onError,
        Action? onPulse = null)
    {
        ArgumentNullException.ThrowIfNull(sampler);
        ArgumentNullException.ThrowIfNull(onSample);
        ArgumentNullException.ThrowIfNull(onError);
        ArgumentOutOfRangeException.ThrowIfLessThan(interval, MinimumInterval);

        _sampler = sampler;
        _pulseInterval = interval;
        _cadence = new SamplingCadence(interval);
        _onPulse = onPulse;
        _onSample = onSample;
        _onError = onError;
    }

    /// <summary>When true, ticks still fire but no sample is taken (e.g. window minimized).</summary>
    public bool IsPaused
    {
        get => _cadence.IsPaused;
        set => _cadence.IsPaused = value;
    }

    /// <summary>RAM interval in whole timer pulses, at least one pulse. No timer is replaced or added.</summary>
    public TimeSpan SamplingInterval
    {
        get => _cadence.Interval;
        set => _cadence.Interval = value;
    }

    /// <summary>Starts the loop. The first sample is taken immediately (unless paused).</summary>
    public void Start()
    {
        lock (_lifetimeGate)
        {
            ObjectDisposedException.ThrowIf(_shutdown is not null, this);
            if (_loop is not null)
            {
                throw new InvalidOperationException("PeriodicSampler is already started.");
            }

            _loop = Task.Run(() => RunAsync(_cts.Token));
        }
    }

    /// <summary>Requests one reading on the next pulse. Rejects paused, busy, pending or stopped work.</summary>
    public bool RequestRefresh()
    {
        lock (_lifetimeGate)
        {
            return _shutdown is null && _loop is not null && !_sampling && _cadence.RequestSample();
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (_lifetimeGate)
        {
            return new ValueTask(_shutdown ??= StopAsync());
        }
    }

    private async Task StopAsync()
    {
        try
        {
            await _cts.CancelAsync().ConfigureAwait(false);
            if (_loop is not null) await _loop.ConfigureAwait(false);
        }
        finally { _cts.Dispose(); }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_pulseInterval);
        do
        {
            if (ct.IsCancellationRequested) break;
            SampleIfDue(ct);
            // Process refresh keeps its own five-second due gate, regardless of RAM cadence.
            if (!ct.IsCancellationRequested && !_cadence.IsPaused && _onPulse is not null)
            {
                try { _onPulse(); }
                catch (Exception ex) { if (!ct.IsCancellationRequested) _onError(ex); }
            }
        }
        while (await WaitForTickAsync(timer, ct).ConfigureAwait(false));
    }

    private static async Task<bool> WaitForTickAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            return await timer.WaitForNextTickAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private void SampleIfDue(CancellationToken ct)
    {
        SamplingContext context;
        lock (_lifetimeGate)
        {
            if (ct.IsCancellationRequested || !_cadence.TryTakeSample(out context)) return;
            _sampling = true;
        }

        try { SampleOnce(context, ct); }
        finally { lock (_lifetimeGate) _sampling = false; }
    }

    private void SampleOnce(SamplingContext context, CancellationToken ct)
    {
        // Isolate failures so one bad tick can't silently kill the loop. They are reported, not swallowed.
        try
        {
            if (ct.IsCancellationRequested) return;
            var snapshot = _sampler.Sample() with { SamplingContext = context };
            if (!ct.IsCancellationRequested) _onSample(snapshot);
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) _onError(ex);
        }
    }
}
