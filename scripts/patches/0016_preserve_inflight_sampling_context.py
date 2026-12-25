"""Patch 0016: stamp in-flight RAM readings before capture; preserve transition boundaries; avoid Alt+R collision (no BUG)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / "src/VoidMemoryControl.Core/Memory"
APP = ROOT / "src/VoidMemoryControl.App"
EDITS = [
    (CORE / "MemorySnapshot.cs", "    public bool IsComplete => Physical is not null && Commit is not null;",
     """    /// <summary>Optional scheduling metadata; native providers do not invent it.</summary>
    public SamplingContext? SamplingContext { get; init; }

    public bool IsComplete => Physical is not null && Commit is not null;"""),
    (CORE / "SamplingCadence.cs", "    private long _remainingPulses;", "    private long _remainingPulses;\n    private long _generation;"),
    (CORE / "SamplingCadence.cs", "                _interval = value;\n                _remainingPulses = 0;", "                _interval = value;\n                _remainingPulses = 0;\n                _generation++;"),
    (CORE / "SamplingCadence.cs", "                _paused = value;\n                _remainingPulses = 0;", "                _paused = value;\n                _remainingPulses = 0;\n                _generation++;"),
    (CORE / "SamplingCadence.cs", """    public bool TryTakeSample()
    {
        lock (_gate)
        {
            if (_paused) return false;""", """    public bool TryTakeSample() => TryTakeSample(out _);

    public bool TryTakeSample(out SamplingContext context)
    {
        lock (_gate)
        {
            context = new SamplingContext(_interval, _generation);
            if (_paused) return false;"""),
    (CORE / "PeriodicSampler.cs", "            if (_cadence.TryTakeSample()) SampleOnce();", "            if (_cadence.TryTakeSample(out var context)) SampleOnce(context);"),
    (CORE / "PeriodicSampler.cs", "    private void SampleOnce()", "    private void SampleOnce(SamplingContext context)"),
    (CORE / "PeriodicSampler.cs", "            _onSample(_sampler.Sample());", "            _onSample(_sampler.Sample() with { SamplingContext = context });"),
    (APP / "ViewModels/MainViewModel.cs", "    private bool _breakBeforeNext;", "    private bool _breakBeforeNext;\n    private long? _lastSamplingGeneration;"),
    (APP / "ViewModels/MainViewModel.cs", """        _history.Add(snapshot, TimeSpan.FromSeconds(SamplingIntervalSeconds), _breakBeforeNext);
        _breakBeforeNext = false;""", """        var context = snapshot.SamplingContext;
        var changedGeneration = context.HasValue && _lastSamplingGeneration.HasValue &&
            context.Value.Generation != _lastSamplingGeneration.Value;
        _history.Add(snapshot, context?.Interval ?? TimeSpan.FromSeconds(SamplingIntervalSeconds),
            _breakBeforeNext || changedGeneration);
        if (context.HasValue) _lastSamplingGeneration = context.Value.Generation;
        _breakBeforeNext = false;"""),
    (APP / "MainWindow.xaml", 'Content="_RAM interval (seconds)"', 'Content="RAM _interval (seconds)"'),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
