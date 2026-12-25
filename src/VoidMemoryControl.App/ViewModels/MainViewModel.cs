using System.ComponentModel;
using System.Runtime.CompilerServices;
using VoidMemoryControl.App.Commands;
using VoidMemoryControl.Core.Clipboard;
using VoidMemoryControl.Core.Export;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Core.Shell;

namespace VoidMemoryControl.App.ViewModels;

/// <summary>Holds the latest readout for the overview cards. Update it on the UI thread only.</summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly Action<TimeSpan> _changeSamplingInterval;
    private int _samplingIntervalSeconds = 1;
    private bool _breakBeforeNext;
    private long? _lastSamplingGeneration;
    private bool _paused;
    private bool _refreshPending;
    private readonly Func<bool>? _refreshMemory;
    private string _memoryRefreshStatus = string.Empty;

    public MainViewModel(Action? refreshProcesses = null, ITextClipboard? clipboard = null,
        Action<TimeSpan>? changeSamplingInterval = null, Func<bool>? refreshMemory = null,
        IShellIntegration? shell = null, IExportDestinationPicker? exportPicker = null,
        IExportFileWriter? exportWriter = null)
    {
        Processes = new ProcessTableViewModel(refreshProcesses ?? (() => { }));
        Export = new ExportViewModel(() => HistoryPoints, () => Processes.Snapshot, exportPicker, exportWriter);
        Startup = new StartupViewModel(shell);
        Summary = new MemorySummaryViewModel(clipboard);
        _changeSamplingInterval = changeSamplingInterval ?? (_ => { });
        _refreshMemory = refreshMemory;
        RefreshMemoryCommand = new RelayCommand(RequestMemoryRefresh,
            () => _refreshMemory is not null && !_paused && !_refreshPending);
        Processes.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProcessTableViewModel.Growth)) UpdateInsights();
        };
    }

    public RelayCommand RefreshMemoryCommand { get; }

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

    public IReadOnlyList<int> SamplingIntervalsSeconds { get; } = Array.AsReadOnly(new[] { 1, 2, 5 });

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
        _refreshPending = false;
        MemoryRefreshStatus = string.Empty;
        RefreshMemoryCommand.RefreshAvailability();
        _breakBeforeNext = true;
    }

    public MemorySummaryViewModel Summary { get; }

    /// <summary>Opt-in Start with Windows; off unless the user turns it on.</summary>
    public StartupViewModel Startup { get; }

    public ProcessTableViewModel Processes { get; }

    /// <summary>Opt-in CSV/JSON export of the system history and the latest process capture (ADR 0002 step 5).</summary>
    public ExportViewModel Export { get; }
    private MemoryReadout _readout = MemoryReadout.Waiting;
    private readonly MemoryHistory _history = new();
    public IReadOnlyList<MemoryHistoryPoint> HistoryPoints { get; private set; } = [];

    /// <summary>Insights evaluated from the same history copy as the charts (ADR 0002).</summary>
    public InsightPanelReadout Insights { get; private set; } = InsightPanelReadout.Waiting;

    public event PropertyChangedEventHandler? PropertyChanged;

    public MemoryReadout Readout
    {
        get => _readout;
        private set
        {
            _readout = value;
            OnPropertyChanged();
        }
    }

    public void Apply(MemorySnapshot snapshot)
    {
        _refreshPending = false;
        MemoryRefreshStatus = string.Empty;
        RefreshMemoryCommand.RefreshAvailability();
        Readout = MemoryReadout.From(snapshot);
        Summary.Apply(snapshot);
        var context = snapshot.SamplingContext;
        var changedGeneration = context.HasValue && _lastSamplingGeneration.HasValue &&
            context.Value.Generation != _lastSamplingGeneration.Value;
        _history.Add(snapshot, context?.Interval ?? TimeSpan.FromSeconds(SamplingIntervalSeconds),
            _breakBeforeNext || changedGeneration);
        if (context.HasValue) _lastSamplingGeneration = context.Value.Generation;
        _breakBeforeNext = false;
        HistoryPoints = _history.GetPoints();
        OnPropertyChanged(nameof(HistoryPoints));
        UpdateInsights();
    }

    // System rules over the chart history, plus the latest process growth result.
    private void UpdateInsights()
    {
        Insights = InsightPanel.From(HistoryPoints, processGrowth: Processes.Growth);
        OnPropertyChanged(nameof(Insights));
    }

    public void ApplyError(Exception error, DateTimeOffset timestamp) =>
        Apply(new MemorySnapshot(timestamp, null, null,
            [$"Sampling error ({error.GetType().Name}): {error.Message}"]));

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
