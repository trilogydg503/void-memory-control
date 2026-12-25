using System.ComponentModel;
using System.Runtime.CompilerServices;
using VoidMemoryControl.App.Commands;
using VoidMemoryControl.Core.Clipboard;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.App.ViewModels;

/// <summary>UI-thread copy state. Sampling never writes to the clipboard; only CopyCommand does.</summary>
public sealed class MemorySummaryViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ITextClipboard? _clipboard;
    private readonly CancellationTokenSource _lifetime = new();
    private MemorySnapshot? _latest;
    private bool _copying;
    private bool _disposed;
    private string _status = string.Empty;

    public MemorySummaryViewModel(ITextClipboard? clipboard)
    {
        _clipboard = clipboard;
        CopyCommand = new AsyncRelayCommand(CopyAsync, () => !_disposed && !_copying && _latest is not null && _clipboard is not null);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public AsyncRelayCommand CopyCommand { get; }
    public string Status
    {
        get => _status;
        private set { _status = value; Changed(); }
    }

    public void Apply(MemorySnapshot snapshot)
    {
        if (_disposed) return;
        _latest = snapshot;
        CopyCommand.RefreshAvailability();
    }

    private async Task CopyAsync()
    {
        var snapshot = _latest!;
        _copying = true;
        Status = "Copying system-memory summary…";
        CopyCommand.RefreshAvailability();
        try
        {
            var result = await _clipboard!.WriteTextAsync(MemorySummary.Format(snapshot), _lifetime.Token);
            if (!_disposed)
                Status = result == ClipboardWriteResult.Copied
                    ? $"Copied sample from {snapshot.Timestamp.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}."
                    : "Clipboard unavailable; nothing was confirmed copied. Try again.";
        }
        catch (OperationCanceledException) when (_disposed) { }
        catch (Exception error)
        {
            if (!_disposed) Status = $"Copy failed ({error.GetType().Name}); try again.";
        }
        finally
        {
            _copying = false;
            if (!_disposed) CopyCommand.RefreshAvailability();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _latest = null;
        _lifetime.Cancel();
        _lifetime.Dispose();
        CopyCommand.RefreshAvailability();
    }

    private void Changed([CallerMemberName] string? property = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
