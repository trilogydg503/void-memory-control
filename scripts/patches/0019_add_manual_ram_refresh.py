"""Patch 0019: explicit RAM refresh through the existing pulse; no extra timer or worker (no BUG)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / "src/VoidMemoryControl.Core/Memory"
APP = ROOT / "src/VoidMemoryControl.App"
EDITS = [
    (CORE / "SamplingCadence.cs", "    private bool _paused;", "    private bool _paused;\n    private bool _refreshRequested;"),
    (CORE / "SamplingCadence.cs", "                _paused = value;\n                _remainingPulses = 0;",
     "                _paused = value;\n                _refreshRequested = false;\n                _remainingPulses = 0;"),
    (CORE / "SamplingCadence.cs", "    /// <summary>Each call is one delivered timer pulse. Coalesced/missed ticks are never backfilled. Resume produces one reading on the next pulse.</summary>\n    public bool TryTakeSample() => TryTakeSample(out _);",
     '''    /// <summary>Coalesces explicit refresh requests into the next pulse; never samples here.</summary>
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
    public bool TryTakeSample() => TryTakeSample(out _);'''),
    (CORE / "SamplingCadence.cs", "            _remainingPulses = _interval.Ticks / _minimum.Ticks - 1;",
     "            _refreshRequested = false;\n            _remainingPulses = _interval.Ticks / _minimum.Ticks - 1;"),
    (CORE / "PeriodicSampler.cs", "    private Task? _shutdown;", "    private Task? _shutdown;\n    private bool _sampling;"),
    (CORE / "PeriodicSampler.cs", "    public ValueTask DisposeAsync()",
     '''    /// <summary>Requests one reading on the next pulse. Rejects paused, busy, pending or stopped work.</summary>
    public bool RequestRefresh()
    {
        lock (_lifetimeGate)
        {
            return _shutdown is null && _loop is not null && !_sampling && _cadence.RequestSample();
        }
    }

    public ValueTask DisposeAsync()'''),
    (CORE / "PeriodicSampler.cs", "            if (_cadence.TryTakeSample(out var context)) SampleOnce(context, ct);",
     "            SampleIfDue(ct);"),
    (CORE / "PeriodicSampler.cs", "    private void SampleOnce(SamplingContext context, CancellationToken ct)",
     '''    private void SampleIfDue(CancellationToken ct)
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

    private void SampleOnce(SamplingContext context, CancellationToken ct)'''),
    (APP / "ViewModels/MainViewModel.cs", "using VoidMemoryControl.Core.Clipboard;",
     "using VoidMemoryControl.App.Commands;\nusing VoidMemoryControl.Core.Clipboard;"),
    (APP / "ViewModels/MainViewModel.cs", "    private bool _paused;",
     "    private bool _paused;\n    private bool _refreshPending;\n    private readonly Func<bool>? _refreshMemory;\n    private string _memoryRefreshStatus = string.Empty;"),
    (APP / "ViewModels/MainViewModel.cs", "        Action<TimeSpan>? changeSamplingInterval = null)",
     "        Action<TimeSpan>? changeSamplingInterval = null, Func<bool>? refreshMemory = null)"),
    (APP / "ViewModels/MainViewModel.cs", "        _changeSamplingInterval = changeSamplingInterval ?? (_ => { });",
     '''        _changeSamplingInterval = changeSamplingInterval ?? (_ => { });
        _refreshMemory = refreshMemory;
        RefreshMemoryCommand = new RelayCommand(RequestMemoryRefresh,
            () => _refreshMemory is not null && !_paused && !_refreshPending);'''),
    (APP / "ViewModels/MainViewModel.cs", "    public IReadOnlyList<int> SamplingIntervalsSeconds",
     '''    public RelayCommand RefreshMemoryCommand { get; }

    public string MemoryRefreshStatus
    {
        get => _memoryRefreshStatus;
        private set { _memoryRefreshStatus = value; OnPropertyChanged(); }
    }

    private void RequestMemoryRefresh()
    {
        _refreshPending = _refreshMemory!();
        MemoryRefreshStatus = _refreshPending
            ? "RAM refresh requested for the next timer pulse."
            : "A RAM reading is already pending or in progress. Try again shortly.";
        RefreshMemoryCommand.RefreshAvailability();
    }

    public IReadOnlyList<int> SamplingIntervalsSeconds'''),
    (APP / "ViewModels/MainViewModel.cs", "        _paused = paused;\n        _breakBeforeNext = true;",
     "        _paused = paused;\n        _refreshPending = false;\n        MemoryRefreshStatus = string.Empty;\n        RefreshMemoryCommand.RefreshAvailability();\n        _breakBeforeNext = true;"),
    (APP / "ViewModels/MainViewModel.cs", "        Readout = MemoryReadout.From(snapshot);",
     "        _refreshPending = false;\n        MemoryRefreshStatus = string.Empty;\n        RefreshMemoryCommand.RefreshAvailability();\n        Readout = MemoryReadout.From(snapshot);"),
    (APP / "App.xaml.cs", "            interval => { if (_sampler is { } active) active.SamplingInterval = interval; });",
     "            interval => { if (_sampler is { } active) active.SamplingInterval = interval; },\n            refreshMemory: () => _sampler?.RequestRefresh() ?? false);"),
    (APP / "MainWindow.xaml", '        <UniformGrid Columns="2" Margin="0,0,-12,0">',
     '''        <StackPanel Margin="0,0,0,12">
            <Button Content="Refresh _memory" Command="{Binding RefreshMemoryCommand}"
                    HorizontalAlignment="Left" Padding="10,5"
                    AutomationProperties.Name="Refresh system RAM and commit readings"
                    ToolTip="Requests a RAM/commit reading on the next one-second timer pulse. Does not change the selected interval or process refresh schedule. No process is changed." />
            <TextBlock Text="{Binding MemoryRefreshStatus}" Foreground="#A0A0B8" FontSize="11"
                       TextWrapping="Wrap" Margin="0,4,0,0" AutomationProperties.LiveSetting="Polite" />
        </StackPanel>
        <UniformGrid Columns="2" Margin="0,0,-12,0">'''),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
