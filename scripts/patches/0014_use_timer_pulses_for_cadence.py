"""Patch 0014: count delivered timer pulses so sub-millisecond timer jitter cannot skip RAM ticks (no BUG)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "src/VoidMemoryControl.Core/Memory/SamplingCadence.cs"
EDITS = [
    (TARGET, "Monotonic, thread-safe sample gate", "Thread-safe sample gate"),
    (TARGET, "    private readonly TimeProvider _time;\n    private readonly TimeSpan _minimum;", "    private readonly TimeSpan _minimum;"),
    (TARGET, "    private long? _lastSample;", "    private long _remainingPulses;"),
    (TARGET, "public SamplingCadence(TimeSpan minimum, TimeProvider? timeProvider = null)", "public SamplingCadence(TimeSpan minimum)"),
    (TARGET, "        _minimum = _interval = minimum;\n        _time = timeProvider ?? TimeProvider.System;", "        _minimum = _interval = minimum;"),
    (TARGET, "            ArgumentOutOfRangeException.ThrowIfLessThan(value, _minimum);", """            ArgumentOutOfRangeException.ThrowIfLessThan(value, _minimum);
            if (value.Ticks % _minimum.Ticks != 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Interval must be a whole number of timer pulses.");"""),
    (TARGET, "                _interval = value;\n                _lastSample = null;", "                _interval = value;\n                _remainingPulses = 0;"),
    (TARGET, "                _paused = value;\n                _lastSample = null;", "                _paused = value;\n                _remainingPulses = 0;"),
    (TARGET, """            var now = _time.GetTimestamp();
            if (_lastSample is { } last && _time.GetElapsedTime(last, now) < _interval) return false;
            _lastSample = now;""", """            if (_remainingPulses > 0)
            {
                _remainingPulses--;
                return false;
            }
            _remainingPulses = _interval.Ticks / _minimum.Ticks - 1;"""),
    (TARGET, "Missed readings are never backfilled.", "Each call is one delivered timer pulse. Coalesced/missed ticks are never backfilled."),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
