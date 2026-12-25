using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using VoidMemoryControl.App.Commands;
using VoidMemoryControl.Core.Export;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.App.ViewModels;

/// <summary>
/// Opt-in exports (ADR 0002 step 5). Nothing is written without a click and a chosen file. Executable
/// paths stay out unless <see cref="IncludePaths"/> is checked; it is off at every launch and never saved.
/// UI thread only; the file write itself runs off the UI thread inside the writer.
/// </summary>
public sealed class ExportViewModel : INotifyPropertyChanged
{
    public const string HistoryKind = "system-history";
    public const string ProcessesKind = "processes";

    private readonly Func<IReadOnlyList<MemoryHistoryPoint>> _history;
    private readonly Func<ProcessInventorySnapshot?> _processes;
    private readonly IExportDestinationPicker? _picker;
    private readonly IExportFileWriter? _writer;
    private readonly Func<DateTimeOffset> _now;
    private bool _busy;
    private bool _includePaths;
    private string _status = string.Empty;

    public ExportViewModel(Func<IReadOnlyList<MemoryHistoryPoint>> history, Func<ProcessInventorySnapshot?> processes,
        IExportDestinationPicker? picker, IExportFileWriter? writer, Func<DateTimeOffset>? now = null)
    {
        _history = history;
        _processes = processes;
        _picker = picker;
        _writer = writer;
        _now = now ?? (() => DateTimeOffset.Now);
        ExportHistoryCommand = new AsyncRelayCommand(ExportHistoryAsync, CanExport);
        ExportProcessesCommand = new AsyncRelayCommand(ExportProcessesAsync, CanExport);
        if (!IsAvailable) _status = "Export is unavailable in this build.";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public AsyncRelayCommand ExportHistoryCommand { get; }
    public AsyncRelayCommand ExportProcessesCommand { get; }
    public string PrivacyNotice => ExportDocuments.PrivacyNotice;
    private bool IsAvailable => _picker is not null && _writer is not null;

    /// <summary>Include executable paths in process exports. Off by default; session only.</summary>
    public bool IncludePaths
    {
        get => _includePaths;
        set { if (_includePaths == value) return; _includePaths = value; Changed(); }
    }

    public string Status
    {
        get => _status;
        private set { _status = value; Changed(); }
    }

    private bool CanExport() => IsAvailable && !_busy;

    private Task ExportHistoryAsync()
    {
        var points = _history();
        if (points.Count == 0)
        {
            Status = "Nothing to export yet: no system readings. Try again after the first reading.";
            return Task.CompletedTask;
        }

        return RunAsync("Export system memory history", HistoryKind, format =>
        {
            // Read again after the dialog closes so the file holds the newest history.
            var latest = _history();
            return (ExportDocuments.SystemHistory(latest, _now(), format),
                $"{Count(latest.Count, "system reading", "system readings")}, no process data.");
        });
    }

    private Task ExportProcessesAsync()
    {
        if (_processes() is null)
        {
            Status = "Nothing to export yet: no process list. Try again after the first process capture.";
            return Task.CompletedTask;
        }

        var includePaths = IncludePaths;
        return RunAsync("Export process list", ProcessesKind, format =>
        {
            var snapshot = _processes()!;
            var captured = snapshot.Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);
            var partial = snapshot.Issues.Count == 0 ? string.Empty : " The capture reported issues, so the list may be partial.";
            return (ExportDocuments.Processes(snapshot, includePaths, _now(), format),
                $"{Count(snapshot.Processes.Count, "process", "processes")} from the {captured} capture, " +
                (includePaths ? "with executable paths" : "without executable paths") + "." + partial);
        });
    }

    private async Task RunAsync(string title, string kind, Func<ExportFormat, (string Content, string Description)> build)
    {
        SetBusy(true);
        try
        {
            var destination = _picker!.Choose(title, ExportDocuments.SuggestedFileName(kind, _now()));
            if (destination is null)
            {
                Status = "Export canceled. Nothing was written.";
                return;
            }

            var (content, description) = build(destination.Format);
            Status = "Saving…";
            await _writer!.WriteAsync(destination, content);
            var format = destination.Format == ExportFormat.Csv ? "CSV" : "JSON";
            Status = $"Saved {Path.GetFileName(destination.Path)} ({format}): {description}";
        }
        catch (Exception error)
        {
            Status = $"Export failed ({error.GetType().Name}): {error.Message} An existing file was left unchanged.";
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        ExportHistoryCommand.RefreshAvailability();
        ExportProcessesCommand.RefreshAvailability();
    }

    private static string Count(int count, string one, string many) =>
        count == 1 ? $"1 {one}" : $"{count.ToString(CultureInfo.CurrentCulture)} {many}";

    private void Changed([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
