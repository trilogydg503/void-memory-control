"""Patch 0005: wire the read-only process table and bounded background delivery (Phase 1; no BUG).

Validates exact anchors for every existing file before writing and preserves BOM/newlines.
"""
import runpy
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / "src" / "VoidMemoryControl.App"
runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))

OLD_APP = '''using System.Windows;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Time;
using VoidMemoryControl.Windows.Memory;

namespace VoidMemoryControl.App;

/// <summary>Composition root: wires the read-only sampler to the main window.</summary>
public partial class App : Application
{
    private PeriodicSampler? _sampler;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var viewModel = new MainViewModel();
        var window = new MainWindow(viewModel);

        // Callbacks arrive on a thread-pool thread. InvokeAsync posts without blocking, so shutdown can't deadlock.
        var sampler = new PeriodicSampler(
            new Win32MemorySampler(SystemClock.Instance),
            PeriodicSampler.DefaultInterval,
            snapshot => Dispatcher.InvokeAsync(() => viewModel.Apply(snapshot)),
            error => Dispatcher.InvokeAsync(() => viewModel.ApplyError(error, SystemClock.Instance.UtcNow)));
        _sampler = sampler;

        window.StateChanged += (_, _) => sampler.IsPaused = window.WindowState == WindowState.Minimized;
        window.Show();
        sampler.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _sampler?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
'''
NEW_APP = '''using System.Windows;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Processes;
using VoidMemoryControl.Core.Threading;
using VoidMemoryControl.Core.Time;
using VoidMemoryControl.Windows.Memory;
using VoidMemoryControl.Windows.Processes;

namespace VoidMemoryControl.App;

/// <summary>Composition root: query-only sources, bounded UI delivery and cancellation on exit.</summary>
public partial class App : Application
{
    private PeriodicSampler? _sampler;
    private ProcessRefreshService? _processRefresh;
    private LatestValueDispatcher<MemorySnapshot>? _memoryDelivery;
    private LatestValueDispatcher<ProcessRefreshUpdate>? _processDelivery;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var viewModel = new MainViewModel(() => _processRefresh?.TryRefresh(force: true));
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

        void ReceiveMemory(MemorySnapshot snapshot)
        {
            memoryDelivery.Publish(snapshot);
            processRefresh.TryRefresh();
        }

        var sampler = new PeriodicSampler(new Win32MemorySampler(SystemClock.Instance),
            PeriodicSampler.DefaultInterval, ReceiveMemory,
            error => ReceiveMemory(new MemorySnapshot(SystemClock.Instance.UtcNow, null, null,
                [$"Sampling error ({error.GetType().Name}). Refresh will retry automatically."])));
        _sampler = sampler;
        var wasPaused = true;
        void UpdatePause()
        {
            var paused = window.WindowState == WindowState.Minimized || !window.IsVisible;
            sampler.IsPaused = paused;
            processRefresh.SetPaused(paused);
            viewModel.Processes.SetPaused(paused);
            if (!paused && wasPaused) processRefresh.TryRefresh(force: true);
            wasPaused = paused;
        }

        window.StateChanged += (_, _) => UpdatePause();
        window.IsVisibleChanged += (_, _) => UpdatePause();
        window.Show();
        sampler.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Workers only publish; they never await the dispatcher, so waiting here cannot deadlock it.
        _memoryDelivery?.Dispose();
        _processDelivery?.Dispose();
        _sampler?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _processRefresh?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
'''

runner["main"].__globals__["EDITS"] = [
    (APP / "App.xaml.cs", OLD_APP, NEW_APP),
    (APP / "ViewModels" / "MainViewModel.cs",
     '    private MemoryReadout _readout = MemoryReadout.Waiting;',
     '''    public MainViewModel(Action? refreshProcesses = null) =>
        Processes = new ProcessTableViewModel(refreshProcesses ?? (() => { }));

    public ProcessTableViewModel Processes { get; }
    private MemoryReadout _readout = MemoryReadout.Waiting;'''),
    (APP / "MainWindow.xaml",
     '        xmlns:controls="clr-namespace:VoidMemoryControl.App.Controls"',
     '        xmlns:controls="clr-namespace:VoidMemoryControl.App.Controls"\n'
     '        xmlns:views="clr-namespace:VoidMemoryControl.App.Views"'),
    (APP / "MainWindow.xaml", 'Height="660" Width="820" MinHeight="600" MinWidth="560"',
     'Height="740" Width="1180" MinHeight="480" MinWidth="840"'),
    (APP / "MainWindow.xaml", '<Setter Property="FontSize" Value="12" />',
     '<Setter Property="FontSize" Value="12" />\n            <Setter Property="TextWrapping" Value="Wrap" />'),
    (APP / "MainWindow.xaml",
     '''            <RowDefinition Height="Auto" />
            <RowDefinition Height="Auto" />
            <RowDefinition Height="*" />''',
     '''            <RowDefinition Height="Auto" />
            <RowDefinition Height="*" />'''),
    (APP / "MainWindow.xaml", '        <UniformGrid Grid.Row="1" Columns="3" Margin="0,24,-12,0">',
     '''        <Grid Grid.Row="1" Margin="0,20,0,0">
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="380" />
                <ColumnDefinition Width="18" />
                <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <ScrollViewer Grid.Column="0" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
                <StackPanel>
        <UniformGrid Columns="2" Margin="0,0,-12,0">'''),
    (APP / "MainWindow.xaml", '        <StackPanel Grid.Row="2" Margin="0,12,0,0">',
     '        <StackPanel Margin="0,12,0,0">'),
    (APP / "MainWindow.xaml", '        </StackPanel>\n    </Grid>\n</Window>',
     '''        </StackPanel>
                </StackPanel>
            </ScrollViewer>
            <views:ProcessPanel Grid.Column="2" DataContext="{Binding Processes}" />
        </Grid>
    </Grid>
</Window>'''),
    (ROOT / "tests" / "VoidMemoryControl.Tests" / "VoidMemoryControl.Tests.csproj",
     '    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\ViewModels\\MainViewModel.cs" Link="Presentation\\MainViewModel.cs" />',
     '''    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\ViewModels\\MainViewModel.cs" Link="Presentation\\MainViewModel.cs" />
    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\ViewModels\\ProcessTableViewModel.cs" Link="Presentation\\ProcessTableViewModel.cs" />
    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Commands\\RelayCommand.cs" Link="Presentation\\RelayCommand.cs" />'''),
]

if __name__ == "__main__":
    raise SystemExit(runner["main"]())
