"""Patch 0013: session-only RAM cadence on the single timer; cadence-aware chart (no BUG)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / "src/VoidMemoryControl.Core"
APP = ROOT / "src/VoidMemoryControl.App"

EDITS = [
    (CORE / "Memory/PeriodicSampler.cs",
     "    private readonly TimeSpan _interval;",
     "    private readonly TimeSpan _pulseInterval;\n    private readonly SamplingCadence _cadence;\n    private readonly Action? _onPulse;"),
    (CORE / "Memory/PeriodicSampler.cs",
     "    private volatile bool _paused;\n\n    public PeriodicSampler(", "\n    public PeriodicSampler("),
    (CORE / "Memory/PeriodicSampler.cs",
     "        Action<Exception> onError)",
     "        Action<Exception> onError,\n        Action? onPulse = null)"),
    (CORE / "Memory/PeriodicSampler.cs",
     "        _interval = interval;",
     "        _pulseInterval = interval;\n        _cadence = new SamplingCadence(interval);\n        _onPulse = onPulse;"),
    (CORE / "Memory/PeriodicSampler.cs",
     "        get => _paused;\n        set => _paused = value;",
     "        get => _cadence.IsPaused;\n        set => _cadence.IsPaused = value;"),
    (CORE / "Memory/PeriodicSampler.cs",
     "    /// <summary>Starts the loop. The first sample is taken immediately (unless paused).</summary>",
     """    /// <summary>RAM interval in whole timer pulses, at least one pulse. No timer is replaced or added.</summary>
    public TimeSpan SamplingInterval
    {
        get => _cadence.Interval;
        set => _cadence.Interval = value;
    }

    /// <summary>Starts the loop. The first sample is taken immediately (unless paused).</summary>"""),
    (CORE / "Memory/PeriodicSampler.cs",
     """        using var timer = new PeriodicTimer(_interval);
        do
        {
            if (!_paused)
            {
                SampleOnce();
            }
        }""",
     """        using var timer = new PeriodicTimer(_pulseInterval);
        do
        {
            if (_cadence.TryTakeSample()) SampleOnce();
            // Process refresh keeps its own five-second due gate, regardless of RAM cadence.
            if (!_cadence.IsPaused && _onPulse is not null)
            {
                try { _onPulse(); }
                catch (Exception ex) { _onError(ex); }
            }
        }"""),
    (CORE / "Memory/MemoryHistoryPoint.cs",
     "    ulong? CommitLimitBytes);",
     "    ulong? CommitLimitBytes,\n    TimeSpan? SamplingInterval = null,\n    bool BreakBefore = false);"),
    (CORE / "Memory/MemoryHistory.cs",
     "    public void Add(MemorySnapshot snapshot)",
     "    public void Add(MemorySnapshot snapshot, TimeSpan? samplingInterval = null, bool breakBefore = false)"),
    (CORE / "Memory/MemoryHistory.cs",
     "        ArgumentNullException.ThrowIfNull(snapshot);",
     "        ArgumentNullException.ThrowIfNull(snapshot);\n        if (samplingInterval is { } interval)\n            ArgumentOutOfRangeException.ThrowIfLessThan(interval, PeriodicSampler.MinimumInterval);"),
    (CORE / "Memory/MemoryHistory.cs",
     "            snapshot.Commit?.LimitBytes);",
     "            snapshot.Commit?.LimitBytes,\n            samplingInterval,\n            breakBefore);"),
    (CORE / "Presentation/MemoryTimeline.cs",
     "    private static readonly TimeSpan MaximumConnectedGap = TimeSpan.FromSeconds(2.5);",
     "    private const double MaximumGapIntervals = 2.5;"),
    (CORE / "Presentation/MemoryTimeline.cs",
     "    /// Clock reversals, duplicate times, missing sources and gaps over 2.5 s break the line.",
     "    /// Clock reversals, missing sources, explicit boundaries and gaps over 2.5 configured intervals break the line."),
    (CORE / "Presentation/MemoryTimeline.cs",
     "            var startsSegment = !previous.HasValue || gap <= TimeSpan.Zero || gap > MaximumConnectedGap;",
     """            var interval = point.SamplingInterval ?? PeriodicSampler.DefaultInterval;
            var startsSegment = point.BreakBefore || !previous.HasValue || gap <= TimeSpan.Zero ||
                interval <= TimeSpan.Zero || gap.TotalSeconds > interval.TotalSeconds * MaximumGapIntervals;"""),
    (APP / "ViewModels/MainViewModel.cs",
     "    public MainViewModel(Action? refreshProcesses = null, ITextClipboard? clipboard = null)",
     """    private readonly Action<TimeSpan> _changeSamplingInterval;
    private int _samplingIntervalSeconds = 1;
    private bool _breakBeforeNext;
    private bool _paused;

    public MainViewModel(Action? refreshProcesses = null, ITextClipboard? clipboard = null,
        Action<TimeSpan>? changeSamplingInterval = null)"""),
    (APP / "ViewModels/MainViewModel.cs",
     "        Summary = new MemorySummaryViewModel(clipboard);",
     "        Summary = new MemorySummaryViewModel(clipboard);\n        _changeSamplingInterval = changeSamplingInterval ?? (_ => { });"),
    (APP / "ViewModels/MainViewModel.cs",
     "    public MemorySummaryViewModel Summary { get; }",
     """    public IReadOnlyList<int> SamplingIntervalsSeconds { get; } = Array.AsReadOnly(new[] { 1, 2, 5 });

    public int SamplingIntervalSeconds
    {
        get => _samplingIntervalSeconds;
        set
        {
            if (!SamplingIntervalsSeconds.Contains(value)) throw new ArgumentOutOfRangeException(nameof(value));
            if (_samplingIntervalSeconds == value) return;
            _changeSamplingInterval(TimeSpan.FromSeconds(value));
            _samplingIntervalSeconds = value;
            _breakBeforeNext = true;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SamplingDescription));
        }
    }

    public string SamplingDescription =>
        $"RAM: every {SamplingIntervalSeconds} s. Processes: every 5 s. Pauses while minimized or hidden. Interval applies to this session only.";

    public void SetPaused(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;
        _breakBeforeNext = true;
    }

    public MemorySummaryViewModel Summary { get; }"""),
    (APP / "ViewModels/MainViewModel.cs",
     "        _history.Add(snapshot);",
     "        _history.Add(snapshot, TimeSpan.FromSeconds(SamplingIntervalSeconds), _breakBeforeNext);\n        _breakBeforeNext = false;"),
    (APP / "App.xaml.cs",
     "        var viewModel = new MainViewModel(() => _processRefresh?.TryRefresh(force: true), new WpfTextClipboard());",
     """        var viewModel = new MainViewModel(() => _processRefresh?.TryRefresh(force: true), new WpfTextClipboard(),
            interval => { if (_sampler is { } active) active.SamplingInterval = interval; });"""),
    (APP / "App.xaml.cs",
     """        void ReceiveMemory(MemorySnapshot snapshot)
        {
            memoryDelivery.Publish(snapshot);
            processRefresh.TryRefresh();
        }""",
     "        void ReceiveMemory(MemorySnapshot snapshot) => memoryDelivery.Publish(snapshot);"),
    (APP / "App.xaml.cs",
     '                [$"Sampling error ({error.GetType().Name}). Refresh will retry automatically."])));',
     '                [$"Sampling error ({error.GetType().Name}). Refresh will retry automatically."])),\n            onPulse: () => processRefresh.TryRefresh());'),
    (APP / "App.xaml.cs",
     "            sampler.IsPaused = paused;",
     "            sampler.IsPaused = paused;\n            viewModel.SetPaused(paused);"),
    (APP / "MainWindow.xaml",
     '        <UniformGrid Columns="2" Margin="0,0,-12,0">',
     """        <StackPanel Orientation="Horizontal" Margin="0,0,0,12">
            <Label Content="_RAM interval (seconds)" Target="{Binding ElementName=SamplingInterval}"
                   Foreground="#A0A0B8" VerticalAlignment="Center" Padding="0,0,10,0" />
            <ComboBox x:Name="SamplingInterval" Width="64" Padding="6,3"
                      ItemsSource="{Binding SamplingIntervalsSeconds}"
                      SelectedItem="{Binding SamplingIntervalSeconds, Mode=TwoWay}"
                      AutomationProperties.Name="RAM sampling interval in seconds"
                      ToolTip="Choose 1, 2 or 5 seconds for RAM readings. Changes apply on the next timer pulse and last only for this session. Processes still refresh every five seconds." />
        </StackPanel>
        <UniformGrid Columns="2" Margin="0,0,-12,0">"""),
    (APP / "MainWindow.xaml",
     "At most 300 samples; gaps mark unavailable readings or pauses.",
     "At most 300 samples; gaps mark unavailable readings, pauses or interval changes."),
    (APP / "MainWindow.xaml",
     'Text="Available includes standby memory, which Windows uses as cache and gives back instantly when needed. High usage is not a problem by itself. Values refresh every second and pause while the window is minimized. Units are IEC (1 GiB = 1024 MiB)." />',
     'Text="Available includes standby memory, which Windows uses as cache and gives back instantly when needed. High usage is not a problem by itself. Units are IEC (1 GiB = 1024 MiB)." />\n            <TextBlock Text="{Binding SamplingDescription}" Margin="0,8,0,0" Foreground="#A0A0B8" FontSize="12" TextWrapping="Wrap" />'),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
