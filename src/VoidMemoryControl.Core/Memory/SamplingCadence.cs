namespace VoidMemoryControl.Core.Memory;

/// <summary>Thread-safe sample gate driven by the existing timer; owns no timer itself.</summary>
public sealed class SamplingCadence
{
    private readonly object _gate = new();
    private readonly TimeSpan _minimum;
    private TimeSpan _interval;
    private long _remainingPulses;
    private long _generation;
    private bool _paused;
    private bool _refreshRequested;

    public SamplingCadence(TimeSpan minimum)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(minimum, PeriodicSampler.MinimumInterval);
        _minimum = _interval = minimum;
    }

    /// <summary>Must be a whole number of timer pulses. A change takes effect on the next pulse.</summary>
    public TimeSpan Interval
    {
        get { lock (_gate) return _interval; }
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, _minimum);
            if (value.Ticks % _minimum.Ticks != 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Interval must be a whole number of timer pulses.");
            lock (_gate)
            {
                if (_interval == value) return;
                _interval = value;
                _remainingPulses = 0;
                _generation++;
            }
        }
    }

    public bool IsPaused
    {
        get { lock (_gate) return _paused; }
        set
        {
            lock (_gate)
            {
                if (_paused == value) return;
                _paused = value;
                _refreshRequested = false;
                _remainingPulses = 0;
                _generation++;
            }
        }
    }

    /// <summary>Coalesces explicit refresh requests into the next pulse; never samples here.</summary>
    public bool RequestSample()
    {
        lock (_gate)
        {
            if (_paused || _refreshRequested) return false;
            _refreshRequested = true;
            _remainingPulses = 0;
            return true;
        }
    }

    /// <summary>Each call is one delivered timer pulse. Coalesced/missed ticks are never backfilled. Resume produces one reading on the next pulse.</summary>
    public bool TryTakeSample() => TryTakeSample(out _);

    public bool TryTakeSample(out SamplingContext context)
    {
        lock (_gate)
        {
            context = new SamplingContext(_interval, _generation);
            if (_paused) return false;
            if (_remainingPulses > 0)
            {
                _remainingPulses--;
                return false;
            }
            _refreshRequested = false;
            _remainingPulses = _interval.Ticks / _minimum.Ticks - 1;
            return true;
        }
    }
}
