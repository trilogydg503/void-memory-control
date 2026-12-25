using System.Windows;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.App.Services;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Processes;
using VoidMemoryControl.Core.Threading;
using VoidMemoryControl.Core.Time;
using VoidMemoryControl.Windows.Export;
using VoidMemoryControl.Windows.Memory;
using VoidMemoryControl.Windows.Processes;
using VoidMemoryControl.Windows.Shell;

namespace VoidMemoryControl.App;

/// <summary>Composition root: query-only sources, bounded UI delivery and cancellation on exit.</summary>
public partial class App : Application
{
    private PeriodicSampler? _sampler;
    private Win32MemorySampler? _memorySource;
    private MemorySummaryViewModel? _summary;
    private ProcessRefreshService? _processRefresh;
    private LatestValueDispatcher<MemorySnapshot>? _memoryDelivery;
    private LatestValueDispatcher<ProcessRefreshUpdate>? _processDelivery;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var viewModel = new MainViewModel(() => _processRefresh?.TryRefresh(force: true), new WpfTextClipboard(),
            interval => { if (_sampler is { } active) active.SamplingInterval = interval; },
            refreshMemory: () => _sampler?.RequestRefresh() ?? false,
            shell: new WindowsShellIntegration(),
            exportPicker: new WpfExportDestinationPicker(() => Current?.MainWindow),
            exportWriter: new FileExportWriter());
        _summary = viewModel.Summary;
        var window = new MainWindow(viewModel);
        void Schedule(Action action)
        {
            if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
                Dispatcher.InvokeAsync(action);
        }

        var memoryDelivery = new LatestValueDispatcher<MemorySnapshot>(Schedule, viewModel.Apply);
        var processDelivery = new LatestValueDispatcher<ProcessRefreshUpdate>(Schedule, viewModel.Processes.Apply);
        _memoryDelivery = memoryDelivery;
        _processDelivery = processDelivery;
        var processRefresh = new ProcessRefreshService(
            new WindowsProcessInventory(SystemClock.Instance), SystemClock.Instance, processDelivery.Publish);
        _processRefresh = processRefresh;

        void ReceiveMemory(MemorySnapshot snapshot) => memoryDelivery.Publish(snapshot);

        var memorySource = new Win32MemorySampler(SystemClock.Instance);
        _memorySource = memorySource;
        var sampler = new PeriodicSampler(memorySource,
            PeriodicSampler.DefaultInterval, ReceiveMemory,
            error => ReceiveMemory(new MemorySnapshot(SystemClock.Instance.UtcNow, null, null,
                [$"Sampling error ({error.GetType().Name}). Refresh will retry automatically."])),
            onPulse: () => processRefresh.TryRefresh());
        _sampler = sampler;
        var wasPaused = true;
        void UpdatePause()
        {
            var paused = window.WindowState == WindowState.Minimized || !window.IsVisible;
            sampler.IsPaused = paused;
            viewModel.SetPaused(paused);
            processRefresh.SetPaused(paused);
            viewModel.Processes.SetPaused(paused);
            if (!paused && wasPaused) processRefresh.TryRefresh(force: true);
            wasPaused = paused;
        }

        window.StateChanged += (_, _) => UpdatePause();
        window.IsVisibleChanged += (_, _) => UpdatePause();
        window.Show();
        sampler.Start();
        _ = viewModel.Startup.LoadAsync(); // Read-only; failures are shown in the status line.
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Workers only publish; they never await the dispatcher, so waiting here cannot deadlock it.
        _summary?.Dispose();
        _memoryDelivery?.Dispose();
        _processDelivery?.Dispose();
        _sampler?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _memorySource?.Dispose(); // After the loop has stopped: closes the page-list counter query.
        _processRefresh?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
