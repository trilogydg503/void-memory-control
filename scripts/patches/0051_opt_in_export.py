"""Patch 0051: opt-in CSV/JSON export of system history and the process list (ADR 0002 step 5; no BUG).

Operator decision 2026-11-25: "both, csv and json, paths off by default".
- ProcessTableViewModel exposes the latest capture (read-only) for export.
- MainViewModel owns ExportViewModel (new) and takes an optional picker and writer; App wires the
  WPF Save dialog (new WpfExportDestinationPicker) and FileExportWriter (new, Windows project).
- MainWindow gets an Export card at the bottom of the scrolling left column: privacy notice,
  "Include executable paths" (off), two export buttons and a status line.
- Tests link ExportViewModel.cs, like the other view models.
Nothing is written without a click and a chosen file. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TABLE = ROOT / "src/VoidMemoryControl.App/ViewModels/ProcessTableViewModel.cs"
MAIN = ROOT / "src/VoidMemoryControl.App/ViewModels/MainViewModel.cs"
APP = ROOT / "src/VoidMemoryControl.App/App.xaml.cs"
WINDOW = ROOT / "src/VoidMemoryControl.App/MainWindow.xaml"
TESTS = ROOT / "tests/VoidMemoryControl.Tests/VoidMemoryControl.Tests.csproj"

EDITS = [
    (TABLE,
     r"""    /// <summary>Processes whose private bytes rose quickly, evaluated after each new capture (ADR 0002 step 4c).</summary>
""",
     r"""    /// <summary>The latest capture, for opt-in export. Null before the first capture.</summary>
    public ProcessInventorySnapshot? Snapshot => _snapshot;

    /// <summary>Processes whose private bytes rose quickly, evaluated after each new capture (ADR 0002 step 4c).</summary>
"""),
    (MAIN,
     r"""using VoidMemoryControl.Core.Clipboard;
""",
     r"""using VoidMemoryControl.Core.Clipboard;
using VoidMemoryControl.Core.Export;
"""),
    (MAIN,
     r"""        IShellIntegration? shell = null)
    {
        Processes = new ProcessTableViewModel(refreshProcesses ?? (() => { }));
""",
     r"""        IShellIntegration? shell = null, IExportDestinationPicker? exportPicker = null,
        IExportFileWriter? exportWriter = null)
    {
        Processes = new ProcessTableViewModel(refreshProcesses ?? (() => { }));
        Export = new ExportViewModel(() => HistoryPoints, () => Processes.Snapshot, exportPicker, exportWriter);
"""),
    (MAIN,
     r"""    public ProcessTableViewModel Processes { get; }
""",
     r"""    public ProcessTableViewModel Processes { get; }

    /// <summary>Opt-in CSV/JSON export of the system history and the latest process capture (ADR 0002 step 5).</summary>
    public ExportViewModel Export { get; }
"""),
    (APP,
     r"""using VoidMemoryControl.Windows.Memory;
""",
     r"""using VoidMemoryControl.Windows.Export;
using VoidMemoryControl.Windows.Memory;
"""),
    (APP,
     r"""            shell: new WindowsShellIntegration());
""",
     r"""            shell: new WindowsShellIntegration(),
            exportPicker: new WpfExportDestinationPicker(() => Current?.MainWindow),
            exportWriter: new FileExportWriter());
"""),
    (WINDOW,
     r"""            <TextBlock Text="{Binding SamplingDescription}" Margin="0,8,0,0" Foreground="#A0A0B8" FontSize="12" TextWrapping="Wrap" />
        </StackPanel>
""",
     r"""            <TextBlock Text="{Binding SamplingDescription}" Margin="0,8,0,0" Foreground="#A0A0B8" FontSize="12" TextWrapping="Wrap" />
        </StackPanel>

        <!-- Opt-in export (ADR 0002 step 5): nothing is written without a click and a chosen file. -->
        <Border Background="#14141C" BorderBrush="#2A2A3A" BorderThickness="1" CornerRadius="6" Padding="12"
                Margin="0,12,0,0" DataContext="{Binding Export}">
            <StackPanel>
                <TextBlock Text="EXPORT · THIS SESSION" Foreground="#E6E6F0" FontSize="12" />
                <TextBlock Text="{Binding PrivacyNotice, Mode=OneWay}" Foreground="#A0A0B8" FontSize="12"
                           TextWrapping="Wrap" Margin="0,4,0,0" AutomationProperties.AutomationId="ExportPrivacyNotice" />
                <CheckBox Content="Include executable p_aths in process exports" Margin="0,8,0,0" Foreground="#E6E6F0"
                          IsChecked="{Binding IncludePaths, Mode=TwoWay}"
                          AutomationProperties.Name="Include executable paths in process exports"
                          ToolTip="Off by default and at every launch. Paths can include your user name. System history never includes process data." />
                <WrapPanel Margin="0,8,0,0">
                    <Button Content="Export system _history…" Command="{Binding ExportHistoryCommand}"
                            Padding="10,5" Margin="0,0,8,8" AutomationProperties.Name="Export system memory history"
                            ToolTip="Save this session's system RAM and commit readings (up to 300) as CSV or JSON. No process data." />
                    <Button Content="Export pr_ocesses…" Command="{Binding ExportProcessesCommand}"
                            Padding="10,5" Margin="0,0,8,8" AutomationProperties.Name="Export process list"
                            ToolTip="Save every process in the latest capture (not only the filtered rows) as CSV or JSON: PID, name, working set, private bytes, creation time and issues. Paths only if checked." />
                </WrapPanel>
                <TextBlock Text="{Binding Status}" Foreground="#A0A0B8" FontSize="12" TextWrapping="Wrap"
                           AutomationProperties.AutomationId="ExportStatus" AutomationProperties.LiveSetting="Polite" />
            </StackPanel>
        </Border>
"""),
    (TESTS,
     r"""    <Compile Include="..\..\src\VoidMemoryControl.App\ViewModels\StartupViewModel.cs" Link="Presentation\StartupViewModel.cs" />
""",
     r"""    <Compile Include="..\..\src\VoidMemoryControl.App\ViewModels\StartupViewModel.cs" Link="Presentation\StartupViewModel.cs" />
    <Compile Include="..\..\src\VoidMemoryControl.App\ViewModels\ExportViewModel.cs" Link="Presentation\ExportViewModel.cs" />
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
