"""Patch 0025: add read-only commit capacity to overview and summary; no confirmed bug ID."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
READOUT = ROOT / "src/VoidMemoryControl.Core/Presentation/MemoryReadout.cs"
SUMMARY = ROOT / "src/VoidMemoryControl.Core/Presentation/MemorySummary.cs"
VIEW = ROOT / "src/VoidMemoryControl.App/MainWindow.xaml"
EDITS = [
    (READOUT, '    private const string Pending = "…";',
     '''    public CommitCapacityReadout CommitCapacity { get; init; } = CommitCapacityReadout.Waiting;

    private const string Pending = "…";'''),
    (READOUT, '            Status: string.Join(Environment.NewLine, snapshot.Issues));',
     '''            Status: string.Join(Environment.NewLine, snapshot.Issues))
        {
            CommitCapacity = CommitCapacityReadout.From(commit, provider),
        };'''),
    (SUMMARY, '            $"Commit limit: {values.CommitLimit}",',
     '''            $"Commit limit: {values.CommitLimit}",
            $"Commit utilization (derived): {values.CommitCapacity.Utilization}",
            $"Commit headroom (current limit minus used): {values.CommitCapacity.Headroom}",
            values.CommitCapacity.Status,'''),
    (SUMMARY, '            "Commit is promised backing by RAM or pagefiles, not physical RAM use or actual pagefile occupancy.",',
     '''            "Commit utilization = used / current limit x 100 (rounded to one decimal place).",
            CommitCapacityReadout.PagefileContext,'''),
    (VIEW, '        xmlns:views="clr-namespace:VoidMemoryControl.App.Views"',
     '''        xmlns:views="clr-namespace:VoidMemoryControl.App.Views"
        xmlns:presentation="clr-namespace:VoidMemoryControl.Core.Presentation;assembly=VoidMemoryControl.Core"'''),
    (VIEW, 'ToolTip="Current commit limit (RAM + pagefiles). Can grow if the pagefile expands. Source: GetPerformanceInfo, CommitLimit x PageSize."',
     'ToolTip="Current commit capacity reported by Windows; can change, including when pagefiles grow. Source: GetPerformanceInfo, CommitLimit x PageSize. Pagefile size and occupancy are not collected."'),
    (VIEW, '''        </UniformGrid>

        <StackPanel Margin="0,12,0,0">''',
     '''            <Border Style="{StaticResource Card}"
                    ToolTip="{x:Static presentation:CommitCapacityReadout.UtilizationDefinition}">
                <StackPanel>
                    <TextBlock Style="{StaticResource CardLabel}" Text="COMMIT UTILIZATION" />
                    <TextBlock Style="{StaticResource CardValue}" Text="{Binding Readout.CommitCapacity.Utilization}"
                               AutomationProperties.Name="{Binding Readout.CommitCapacity.Utilization, StringFormat='Commit utilization: {0}'}" />
                </StackPanel>
            </Border>
            <Border Style="{StaticResource Card}"
                    ToolTip="{x:Static presentation:CommitCapacityReadout.HeadroomDefinition}">
                <StackPanel>
                    <TextBlock Style="{StaticResource CardLabel}" Text="COMMIT HEADROOM" />
                    <TextBlock Style="{StaticResource CardValue}" Text="{Binding Readout.CommitCapacity.Headroom}"
                               AutomationProperties.Name="{Binding Readout.CommitCapacity.Headroom, StringFormat='Commit headroom: {0}'}" />
                </StackPanel>
            </Border>
        </UniformGrid>
        <TextBlock Text="{Binding Readout.CommitCapacity.Status}" Foreground="#E0A040" TextWrapping="Wrap" />
        <TextBlock Text="COMMIT &amp; PAGEFILES" Foreground="#E6E6F0" FontSize="12" Margin="0,8,0,4" />
        <TextBlock Text="{x:Static presentation:CommitCapacityReadout.PagefileContext}"
                   Foreground="#A0A0B8" FontSize="12" TextWrapping="Wrap"
                   AutomationProperties.Name="{x:Static presentation:CommitCapacityReadout.PagefileContext}" />

        <StackPanel Margin="0,12,0,0">'''),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
