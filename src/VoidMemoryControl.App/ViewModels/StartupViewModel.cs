using System.ComponentModel;
using System.Runtime.CompilerServices;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Core.Shell;

namespace VoidMemoryControl.App.ViewModels;

/// <summary>
/// Opt-in Start with Windows. Loading only reads; the Startup folder changes only when the user changes
/// <see cref="StartWithWindows"/>. Shell work runs on the thread pool; set properties from the UI thread.
/// </summary>
public sealed class StartupViewModel : INotifyPropertyChanged
{
    private readonly IShellIntegration? _shell;
    private StartupShortcutStatus? _status;
    private bool _busy;
    private bool _requested;

    public StartupViewModel(IShellIntegration? shell = null) => _shell = shell;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The latest started read or change, so tests can await it.</summary>
    public Task Pending { get; private set; } = Task.CompletedTask;

    /// <summary>Checked while VMC's shortcut is present. While a change runs, shows the requested value.</summary>
    public bool StartWithWindows
    {
        get => _busy ? _requested : _status?.ShortcutPresent == true;
        set
        {
            if (value == StartWithWindows) return;
            if (!CanChange)
            {
                OnPropertyChanged(); // Return the checkbox to the real state.
                return;
            }

            _requested = value;
            Pending = RunAsync(value ? static shell => shell.EnableStartup() : static shell => shell.DisableStartup());
        }
    }

    public bool CanChange => _shell is not null && !_busy && _status?.CanChange == true;

    public string Status =>
        _shell is null ? StartupShortcutReadout.NotConfigured :
        _status is null ? StartupShortcutReadout.Checking :
        _busy ? StartupShortcutReadout.Updating :
        StartupShortcutReadout.Describe(_status);

    /// <summary>Reads the current state. Never writes.</summary>
    public Task LoadAsync() => Pending = RunAsync(static shell => shell.GetStartupStatus());

    private async Task RunAsync(Func<IShellIntegration, StartupShortcutStatus> operation)
    {
        var shell = _shell;
        if (shell is null) return;
        _busy = true;
        RaiseAll();
        try
        {
            _status = await Task.Run(() => operation(shell));
        }
        catch (Exception error)
        {
            // Surfaced, not swallowed: the type name is shown and changes stay disabled.
            _status = new StartupShortcutStatus(StartupShortcutState.Unavailable,
                Problem: $"Unexpected error ({error.GetType().Name}).");
        }
        finally
        {
            _busy = false;
            RaiseAll();
        }
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(StartWithWindows));
        OnPropertyChanged(nameof(CanChange));
        OnPropertyChanged(nameof(Status));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
