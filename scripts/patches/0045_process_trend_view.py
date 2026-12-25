"""Patch 0045: per-process history and selected-process trend view (ADR 0002 step 4a/4b; no BUG).

ProcessTableViewModel feeds each new inventory snapshot into a bounded ProcessHistory (keyed by
PID + creation time) and exposes SelectedTrend, a ProcessTrend readout for the selected identity.
ProcessPanel's details area shows an auto-scaled private-bytes chart with printed low/high
labels, a text summary (AutomationId SelectedProcessTrend) and a caption that auto-scaling
exaggerates small changes and growth alone does not mean a leak. Read-only; no process action.
Uses the shared runner from patch 0002 (all anchors validated before any write).
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
VM = ROOT / "src/VoidMemoryControl.App/ViewModels/ProcessTableViewModel.cs"
PANEL = ROOT / "src/VoidMemoryControl.App/Views/ProcessPanel.xaml"

EDITS = [
    # --- View model ----------------------------------------------------------------------------
    (VM,
     r"""    private bool _paused;
""",
     r"""    private bool _paused;
    private readonly ProcessHistory _history = new();
"""),
    (VM,
     r"""        set { _selectedRow = value; Changed(); Changed(nameof(SelectionHint)); }
    }
""",
     r"""        set { _selectedRow = value; Changed(); Changed(nameof(SelectionHint)); UpdateTrend(); }
    }

    /// <summary>Private-bytes trend of the selected identity (PID + creation time) from this session's captures.</summary>
    public ProcessTrendReadout SelectedTrend { get; private set; } = ProcessTrendReadout.None;

    /// <summary>Identities retained in the bounded per-process history.</summary>
    public int TrackedProcesses => _history.TrackedCount;

    private void UpdateTrend()
    {
        SelectedTrend = SelectedRow is null ? ProcessTrendReadout.None
            : SelectedRow.Reading.Identity is { } identity ? ProcessTrend.From(_history.GetPoints(identity))
            : ProcessTrend.NoIdentity;
        Changed(nameof(SelectedTrend));
    }
"""),
    (VM,
     r"""            _snapshot = snapshot;
            Rebuild();
""",
     r"""            _snapshot = snapshot;
            _history.Add(snapshot);
            Rebuild();
"""),

    # --- Details pane --------------------------------------------------------------------------
    (PANEL,
     r"""             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <UserControl.Resources>
""",
     r"""             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:controls="clr-namespace:VoidMemoryControl.App.Controls"
             xmlns:presentation="clr-namespace:VoidMemoryControl.Core.Presentation;assembly=VoidMemoryControl.Core">
    <UserControl.Resources>
        <BooleanToVisibilityConverter x:Key="ShowWhenTrue" />
"""),
    (PANEL,
     r"""                <ScrollViewer MaxHeight="150" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
""",
     r"""                <ScrollViewer MaxHeight="260" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
"""),
    (PANEL,
     r"""                            <Run Text="Created: " /><Run Text="{Binding SelectedRow.CreationTime, Mode=OneWay, TargetNullValue=unavailable}" />
                        </TextBlock>
""",
     r"""                            <Run Text="Created: " /><Run Text="{Binding SelectedRow.CreationTime, Mode=OneWay, TargetNullValue=unavailable}" />
                        </TextBlock>
                        <StackPanel Margin="0,10,0,0"
                                    Visibility="{Binding SelectedTrend.IsShown, Converter={StaticResource ShowWhenTrue}}">
                            <TextBlock Text="PRIVATE BYTES · THIS PROCESS · LAST 5 MINUTES" Foreground="#C4C4D8" FontSize="12" />
                            <DockPanel Margin="0,4,0,0" Height="56">
                                <Grid DockPanel.Dock="Right" Margin="8,0,0,0" MinWidth="70">
                                    <TextBlock Text="{Binding SelectedTrend.ScaleHigh}" VerticalAlignment="Top"
                                               Foreground="#A0A0B8" FontSize="11" />
                                    <TextBlock Text="{Binding SelectedTrend.ScaleLow}" VerticalAlignment="Bottom"
                                               Foreground="#A0A0B8" FontSize="11" />
                                </Grid>
                                <controls:ProcessTrendChart Vertices="{Binding SelectedTrend.Vertices}"
                                    AutomationProperties.Name="Private bytes trend for the selected process. Values are in the text below the chart."
                                    ToolTip="Private bytes (GetProcessMemoryInfo: PrivateUsage) of this process identity, PID plus creation time, at each 5-second inventory refresh. Auto-scaled between the printed low and high values. Gaps mark missing readings or breaks longer than 12.5 s. Session only; nothing is saved." />
                            </DockPanel>
                            <TextBlock Text="{Binding SelectedTrend.Summary}" Foreground="#E6E6F0" FontSize="12"
                                       TextWrapping="Wrap" Margin="0,4,0,0"
                                       AutomationProperties.AutomationId="SelectedProcessTrend" />
                            <TextBlock Text="{x:Static presentation:ProcessTrend.Caption}" Foreground="#8C8CA4" FontSize="11"
                                       TextWrapping="Wrap" Margin="0,2,0,0" />
                        </StackPanel>
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
