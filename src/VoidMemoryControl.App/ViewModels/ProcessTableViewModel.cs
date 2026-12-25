using System.ComponentModel;
using System.Runtime.CompilerServices;
using VoidMemoryControl.App.Commands;
using VoidMemoryControl.Core.Insights;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.App.ViewModels;

/// <summary>UI-thread state only; filtering/sorting never queries Windows.</summary>
public sealed class ProcessTableViewModel : INotifyPropertyChanged
{
    private ProcessInventorySnapshot? _snapshot;
    private string _filter = string.Empty;
    private ProcessRowReadout? _selectedRow;
    private bool _refreshing;
    private bool _paused;
    private readonly ProcessHistory _history = new();

    public ProcessTableViewModel(Action refresh) =>
        RefreshCommand = new RelayCommand(refresh, () => !_refreshing && !_paused);

    public event PropertyChangedEventHandler? PropertyChanged;
    public RelayCommand RefreshCommand { get; }
    public IReadOnlyList<ProcessRowReadout> Rows { get; private set; } = [];
    public ProcessSortColumn SortColumn { get; private set; } = ProcessSortColumn.WorkingSet;
    public bool SortDescending { get; private set; } = true;
    public string Filter
    {
        get => _filter;
        set { if (_filter == value) return; _filter = value ?? string.Empty; Changed(); Rebuild(); }
    }
    public ProcessRowReadout? SelectedRow
    {
        get => _selectedRow;
        set { _selectedRow = value; Changed(); Changed(nameof(SelectionHint)); UpdateTrend(); }
    }

    /// <summary>Private-bytes trend of the selected identity (PID + creation time) from this session's captures.</summary>
    public ProcessTrendReadout SelectedTrend { get; private set; } = ProcessTrendReadout.None;

    /// <summary>Identities retained in the bounded per-process history.</summary>
    public int TrackedProcesses => _history.TrackedCount;

    /// <summary>The latest capture, for opt-in export. Null before the first capture.</summary>
    public ProcessInventorySnapshot? Snapshot => _snapshot;

    /// <summary>Processes whose private bytes rose quickly, evaluated after each new capture (ADR 0002 step 4c).</summary>
    public IReadOnlyList<ProcessGrowth> Growth { get; private set; } = [];

    private void UpdateTrend()
    {
        SelectedTrend = SelectedRow is null ? ProcessTrendReadout.None
            : SelectedRow.Reading.Identity is { } identity ? ProcessTrend.From(_history.GetPoints(identity))
            : ProcessTrend.NoIdentity;
        Changed(nameof(SelectedTrend));
    }

    public string SelectionHint => SelectedRow is null ? "Select a process to inspect its path, creation time and access details." : string.Empty;
    public string Summary => _snapshot is null ? "Waiting for process inventory…" :
        $"Showing {Rows.Count} of {_snapshot.Processes.Count} · Sampled {_snapshot.Timestamp.ToLocalTime():HH:mm:ss}";
    public string Status
    {
        get
        {
            var state = _paused ? "Paused while minimized." : _refreshing ? "Refreshing…" : "Refreshes every 5 seconds.";
            var issues = _snapshot?.Issues ?? [];
            return issues.Count == 0 ? state : state + Environment.NewLine + string.Join(Environment.NewLine, issues);
        }
    }

    public void Apply(ProcessRefreshUpdate update)
    {
        _refreshing = update.IsRefreshing;
        if (update.Snapshot is { } snapshot && !ReferenceEquals(snapshot, _snapshot))
        {
            _snapshot = snapshot;
            _history.Add(snapshot);
            Growth = ProcessGrowthEvaluator.Evaluate(snapshot, _history.GetPoints);
            Changed(nameof(Growth));
            Rebuild();
        }

        Changed(nameof(Status));
        RefreshCommand.RefreshAvailability();
    }

    public void SetPaused(bool paused)
    {
        _paused = paused;
        Changed(nameof(Status));
        RefreshCommand.RefreshAvailability();
    }

    public void ToggleSort(ProcessSortColumn column)
    {
        SortDescending = SortColumn == column ? !SortDescending : column is ProcessSortColumn.WorkingSet or ProcessSortColumn.PrivateBytes;
        SortColumn = column;
        Rebuild();
    }

    private void Rebuild()
    {
        var identity = SelectedRow?.Reading.Identity;
        Rows = ProcessTable.Build(_snapshot?.Processes ?? [], Filter, SortColumn, SortDescending);
        Changed(nameof(Rows));
        // Never carry details across a reused PID or an unreadable creation time.
        SelectedRow = identity is { } stable ? Rows.FirstOrDefault(r => r.Reading.Identity == stable) : null;
        Changed(nameof(Summary));
    }

    private void Changed([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
