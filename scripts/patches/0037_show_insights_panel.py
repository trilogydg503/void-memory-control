"""Patch 0037: show the Phase 2 insights panel (ADR 0002 increment 2; no BUG).

MainViewModel evaluates InsightPanel.From on the history copy it already publishes for the
charts, once per applied reading. MainWindow gains a bottom row with a read-only insights
strip (status line plus a capped, scrollable list). No new timers, workers or settings.
Uses the shared runner from patch 0002 (all anchors validated before any write).
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
VM = ROOT / "src/VoidMemoryControl.App/ViewModels/MainViewModel.cs"
XAML = ROOT / "src/VoidMemoryControl.App/MainWindow.xaml"

EDITS = [
    (VM,
     "    public IReadOnlyList<MemoryHistoryPoint> HistoryPoints { get; private set; } = [];\n",
     "    public IReadOnlyList<MemoryHistoryPoint> HistoryPoints { get; private set; } = [];\n"
     "\n"
     "    /// <summary>Insights evaluated from the same history copy as the charts (ADR 0002).</summary>\n"
     "    public InsightPanelReadout Insights { get; private set; } = InsightPanelReadout.Waiting;\n"),
    (VM,
     "        HistoryPoints = _history.GetPoints();\n"
     "        OnPropertyChanged(nameof(HistoryPoints));\n",
     "        HistoryPoints = _history.GetPoints();\n"
     "        OnPropertyChanged(nameof(HistoryPoints));\n"
     "        Insights = InsightPanel.From(HistoryPoints);\n"
     "        OnPropertyChanged(nameof(Insights));\n"),
    (XAML,
     "            <RowDefinition Height=\"Auto\" />\n"
     "            <RowDefinition Height=\"*\" />\n"
     "        </Grid.RowDefinitions>\n",
     "            <RowDefinition Height=\"Auto\" />\n"
     "            <RowDefinition Height=\"*\" />\n"
     "            <RowDefinition Height=\"Auto\" />\n"
     "        </Grid.RowDefinitions>\n"),
    (XAML,
     "            <views:ProcessPanel Grid.Column=\"2\" DataContext=\"{Binding Processes}\" />\n"
     "        </Grid>\n"
     "    </Grid>\n",
     "            <views:ProcessPanel Grid.Column=\"2\" DataContext=\"{Binding Processes}\" />\n"
     "        </Grid>\n"
     "\n"
     "        <Border Grid.Row=\"2\" Margin=\"0,12,0,0\" Background=\"#14141C\" BorderBrush=\"#2A2A3A\" BorderThickness=\"1\"\n"
     "                CornerRadius=\"6\" Padding=\"12,10\"\n"
     "                ToolTip=\"Evidence-based observations from this session's readings, using the same history as the charts. Thresholds are VMC heuristics, not Windows limits. Insights never close, trim or change anything.\">\n"
     "            <DockPanel>\n"
     "                <StackPanel DockPanel.Dock=\"Top\">\n"
     "                    <TextBlock Text=\"INSIGHTS · THIS SESSION\" Foreground=\"#E6E6F0\" FontSize=\"12\" />\n"
     "                    <TextBlock Text=\"{Binding Insights.Status}\" Foreground=\"#A0A0B8\" FontSize=\"12\"\n"
     "                               TextWrapping=\"Wrap\" Margin=\"0,4,0,0\"\n"
     "                               AutomationProperties.AutomationId=\"InsightsStatus\" />\n"
     "                </StackPanel>\n"
     "                <ScrollViewer MaxHeight=\"160\" VerticalScrollBarVisibility=\"Auto\" HorizontalScrollBarVisibility=\"Disabled\">\n"
     "                    <ItemsControl ItemsSource=\"{Binding Insights.Items}\" AutomationProperties.Name=\"Memory insights\"\n"
     "                                  AutomationProperties.AutomationId=\"InsightsList\" Focusable=\"False\">\n"
     "                        <ItemsControl.ItemTemplate>\n"
     "                            <DataTemplate>\n"
     "                                <Border BorderBrush=\"#E0A040\" BorderThickness=\"3,0,0,0\" Padding=\"10,4\" Margin=\"0,8,0,0\"\n"
     "                                        Background=\"Transparent\" ToolTip=\"{Binding SourceTooltip}\">\n"
     "                                    <StackPanel>\n"
     "                                        <TextBlock Text=\"{Binding Title}\" FontWeight=\"SemiBold\" TextWrapping=\"Wrap\" />\n"
     "                                        <TextBlock Text=\"{Binding Evidence}\" FontSize=\"12\" TextWrapping=\"Wrap\" Margin=\"0,2,0,0\" />\n"
     "                                        <TextBlock Text=\"{Binding Explanation}\" Foreground=\"#A0A0B8\" FontSize=\"12\"\n"
     "                                                   TextWrapping=\"Wrap\" Margin=\"0,2,0,0\" />\n"
     "                                        <TextBlock Text=\"{Binding Uncertainty}\" Foreground=\"#8C8CA4\" FontSize=\"12\"\n"
     "                                                   TextWrapping=\"Wrap\" Margin=\"0,2,0,0\" />\n"
     "                                    </StackPanel>\n"
     "                                </Border>\n"
     "                            </DataTemplate>\n"
     "                        </ItemsControl.ItemTemplate>\n"
     "                    </ItemsControl>\n"
     "                </ScrollViewer>\n"
     "            </DockPanel>\n"
     "        </Border>\n"
     "    </Grid>\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
