"""Patch 0027: project and display commit history from the existing memory samples."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / "src/VoidMemoryControl.Core/Presentation/MemoryTimeline.cs"
CONTROL = ROOT / "src/VoidMemoryControl.App/Controls/MemorySparkline.cs"
WINDOW = ROOT / "src/VoidMemoryControl.App/MainWindow.xaml"

EDITS = [
    (CORE,
     """    /// Clock reversals, missing sources, explicit boundaries and gaps over 2.5 configured intervals break the line.
    /// </summary>
    public static TimelineVertex[] Project(IReadOnlyList<MemoryHistoryPoint> points)
""",
     """    /// </summary>
    public static TimelineVertex[] Project(IReadOnlyList<MemoryHistoryPoint> points) =>
        Project(points, static point => (point.InUseBytes, point.TotalPhysicalBytes));

    /// <summary>
    /// Projects commit used against each sample's own commit limit (bottom=0%, top=100%).
    /// Uses the same time window and segment rules as the physical timeline.
    /// </summary>
    public static TimelineVertex[] ProjectCommit(IReadOnlyList<MemoryHistoryPoint> points) =>
        Project(points, static point => (point.CommitUsedBytes, point.CommitLimitBytes));

    // Clock reversals, missing sources, explicit boundaries and gaps over 2.5 configured intervals break the line.
    private static TimelineVertex[] Project(IReadOnlyList<MemoryHistoryPoint> points,
        Func<MemoryHistoryPoint, (ulong? Used, ulong? Limit)> selectBytes)
"""),
    (CORE,
     """            var age = end - point.Timestamp;
            if (age < TimeSpan.Zero || age > Window ||
                point.InUseBytes is not { } used || point.TotalPhysicalBytes is not { } total ||
                total == 0 || used > total)
""",
     """            var age = end - point.Timestamp;
            var (usedBytes, limitBytes) = selectBytes(point);
            if (age < TimeSpan.Zero || age > Window ||
                usedBytes is not { } used || limitBytes is not { } limit ||
                limit == 0 || used > limit)
"""),
    (CORE, "1 - (double)used / total,", "1 - (double)used / limit,"),
    (CONTROL,
     """    protected override void OnRender(DrawingContext drawingContext)
""",
     """    public static readonly DependencyProperty ShowCommitUtilizationProperty = DependencyProperty.Register(
        nameof(ShowCommitUtilization), typeof(bool), typeof(MemorySparkline),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public bool ShowCommitUtilization
    {
        get => (bool)GetValue(ShowCommitUtilizationProperty);
        set => SetValue(ShowCommitUtilizationProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
"""),
    (CONTROL,
     """        foreach (var vertex in MemoryTimeline.Project(points))
""",
     """        var vertices = ShowCommitUtilization ? MemoryTimeline.ProjectCommit(points) : MemoryTimeline.Project(points);
        foreach (var vertex in vertices)
"""),
    (WINDOW,
     """            <TextBlock Text="{Binding Readout.Status}" Foreground="#E0A040" TextWrapping="Wrap" />
""",
     """            <Border Background="#14141C" BorderBrush="#2A2A3A" BorderThickness="1"
                    CornerRadius="6" Padding="12" Margin="0,0,0,12">
                <StackPanel>
                    <StackPanel Margin="0,0,0,8">
                        <TextBlock Text="COMMIT UTILIZATION · LAST 5 MINUTES" Foreground="#E6E6F0" FontSize="12"
                                   TextWrapping="Wrap" />
                        <TextBlock Text="0–100% of each sample’s commit limit" Foreground="#A0A0B8" FontSize="12"
                                   Margin="0,4,0,0" TextWrapping="Wrap" />
                    </StackPanel>
                    <controls:MemorySparkline Height="96" Points="{Binding HistoryPoints}" ShowCommitUtilization="True"
                        AutomationProperties.Name="Commit utilization history, last five minutes. Current value is shown in the Commit utilization card."
                        ToolTip="CommitTotal divided by CommitLimit from GetPerformanceInfo at each sample. Fixed scale: 0% at bottom, 100% at top. Gaps mark missing or inconsistent readings and breaks in sampling. The newest sample anchors the right edge." />
                    <DockPanel Margin="0,4,0,0">
                        <TextBlock DockPanel.Dock="Right" Text="Latest sample" Foreground="#A0A0B8" FontSize="11" />
                        <TextBlock Text="5 minutes earlier" Foreground="#A0A0B8" FontSize="11" />
                    </DockPanel>
                </StackPanel>
            </Border>
            <TextBlock Text="{Binding Readout.Status}" Foreground="#E0A040" TextWrapping="Wrap" />
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
