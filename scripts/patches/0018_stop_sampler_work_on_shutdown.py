"""Patch 0018: stop late sampler work (BUG-004) and make lifecycle disposal safe (BUG-005)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "src/VoidMemoryControl.Core/Memory/PeriodicSampler.cs"
EDITS = [
    (TARGET, "    private Task? _loop;",
     "    private readonly object _lifetimeGate = new();\n    private Task? _loop;\n    private Task? _shutdown;"),
    (TARGET, '''        if (_loop is not null)
        {
            throw new InvalidOperationException("PeriodicSampler is already started.");
        }

        _loop = Task.Run(() => RunAsync(_cts.Token));''',
     '''        lock (_lifetimeGate)
        {
            ObjectDisposedException.ThrowIf(_shutdown is not null, this);
            if (_loop is not null)
            {
                throw new InvalidOperationException("PeriodicSampler is already started.");
            }

            _loop = Task.Run(() => RunAsync(_cts.Token));
        }'''),
    (TARGET, '''    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            await _loop.ConfigureAwait(false);
        }

        _cts.Dispose();
    }''',
     '''    public ValueTask DisposeAsync()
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
    }'''),
    (TARGET, "            if (_cadence.TryTakeSample(out var context)) SampleOnce(context);",
     "            if (ct.IsCancellationRequested) break;\n            if (_cadence.TryTakeSample(out var context)) SampleOnce(context, ct);"),
    (TARGET, "            if (!_cadence.IsPaused && _onPulse is not null)",
     "            if (!ct.IsCancellationRequested && !_cadence.IsPaused && _onPulse is not null)"),
    (TARGET, "                catch (Exception ex) { _onError(ex); }",
     "                catch (Exception ex) { if (!ct.IsCancellationRequested) _onError(ex); }"),
    (TARGET, "    private void SampleOnce(SamplingContext context)",
     "    private void SampleOnce(SamplingContext context, CancellationToken ct)"),
    (TARGET, "            _onSample(_sampler.Sample() with { SamplingContext = context });",
     "            if (ct.IsCancellationRequested) return;\n            var snapshot = _sampler.Sample() with { SamplingContext = context };\n            if (!ct.IsCancellationRequested) _onSample(snapshot);"),
    (TARGET, "            _onError(ex);", "            if (!ct.IsCancellationRequested) _onError(ex);"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
