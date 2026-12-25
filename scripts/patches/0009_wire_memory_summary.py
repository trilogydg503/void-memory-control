"""Patch 0009: wire the explicit system-only Copy summary command (Phase 1 feature; no BUG).

All anchors validate before writes; preserve BOM/newlines; reruns skip.
"""
import runpy
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / "src" / "VoidMemoryControl.App"
runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
runner["main"].__globals__["EDITS"] = [
    (APP / "ViewModels" / "MainViewModel.cs", 'using System.Runtime.CompilerServices;',
     'using System.Runtime.CompilerServices;\nusing VoidMemoryControl.Core.Clipboard;'),
    (APP / "ViewModels" / "MainViewModel.cs",
     '''    public MainViewModel(Action? refreshProcesses = null) =>
        Processes = new ProcessTableViewModel(refreshProcesses ?? (() => { }));''',
     '''    public MainViewModel(Action? refreshProcesses = null, ITextClipboard? clipboard = null)
    {
        Processes = new ProcessTableViewModel(refreshProcesses ?? (() => { }));
        Summary = new MemorySummaryViewModel(clipboard);
    }

    public MemorySummaryViewModel Summary { get; }'''),
    (APP / "ViewModels" / "MainViewModel.cs", '        Readout = MemoryReadout.From(snapshot);',
     '        Readout = MemoryReadout.From(snapshot);\n        Summary.Apply(snapshot);'),
    (APP / "App.xaml.cs", 'using VoidMemoryControl.App.ViewModels;',
     'using VoidMemoryControl.App.ViewModels;\nusing VoidMemoryControl.App.Services;'),
    (APP / "App.xaml.cs", '    private PeriodicSampler? _sampler;',
     '    private PeriodicSampler? _sampler;\n    private MemorySummaryViewModel? _summary;'),
    (APP / "App.xaml.cs", '        var viewModel = new MainViewModel(() => _processRefresh?.TryRefresh(force: true));',
     '''        var viewModel = new MainViewModel(() => _processRefresh?.TryRefresh(force: true), new WpfTextClipboard());
        _summary = viewModel.Summary;'''),
    (APP / "App.xaml.cs", '        _memoryDelivery?.Dispose();',
     '        _summary?.Dispose();\n        _memoryDelivery?.Dispose();'),
    (APP / "MainWindow.xaml",
     '''            <TextBlock DockPanel.Dock="Right" VerticalAlignment="Center" Foreground="#A0A0B8" FontSize="12">
                <Run Text="Last sample: " /><Run Text="{Binding Readout.LastSample, Mode=OneWay}" />
            </TextBlock>''',
     '''            <StackPanel DockPanel.Dock="Right" VerticalAlignment="Center">
                <StackPanel Orientation="Horizontal" HorizontalAlignment="Right">
                    <Button Content="_Copy summary" Command="{Binding Summary.CopyCommand}" Padding="10,5" Margin="0,0,12,0"
                            AutomationProperties.Name="Copy system memory summary"
                            ToolTip="Copies the last displayed system RAM/commit reading, sample timestamp and definitions. No process inventory is included. Copying does not refresh the sample." />
                    <TextBlock VerticalAlignment="Center" Foreground="#A0A0B8" FontSize="12">
                        <Run Text="Last sample: " /><Run Text="{Binding Readout.LastSample, Mode=OneWay}" />
                    </TextBlock>
                </StackPanel>
                <TextBlock Text="{Binding Summary.Status}" Foreground="#A0A0B8" FontSize="11" MaxWidth="360"
                           TextWrapping="Wrap" HorizontalAlignment="Right" Margin="0,3,0,0"
                           AutomationProperties.LiveSetting="Polite" />
            </StackPanel>'''),
    (ROOT / "tests" / "VoidMemoryControl.Tests" / "VoidMemoryControl.Tests.csproj",
     '    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Commands\\RelayCommand.cs" Link="Presentation\\RelayCommand.cs" />',
     '''    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Commands\\RelayCommand.cs" Link="Presentation\\RelayCommand.cs" />
    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Commands\\AsyncRelayCommand.cs" Link="Presentation\\AsyncRelayCommand.cs" />
    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Services\\WpfTextClipboard.cs" Link="Presentation\\WpfTextClipboard.cs" />
    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\ViewModels\\MemorySummaryViewModel.cs" Link="Presentation\\MemorySummaryViewModel.cs" />'''),
]

if __name__ == "__main__":
    raise SystemExit(runner["main"]())
