"""Patch 0048: keep process rows visible when the selected trend is shown (BUG-010).

The DataGrid sat in the only star row; every other row was Auto. Selected-process details
(up to 260 DIP with the trend chart) plus a taller Insights panel left the table its header only.
Now the table row is 3* with MinHeight 120 and the details row is 2*, capped by code-behind at
the details' own content height (at most the scroller's 260 + border chrome). A short panel
scrolls the details; a tall panel still shows them in full and gives the table the rest.
Layout only. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
XAML = ROOT / "src/VoidMemoryControl.App/Views/ProcessPanel.xaml"
CODE = ROOT / "src/VoidMemoryControl.App/Views/ProcessPanel.xaml.cs"

EDITS = [
    (XAML,
     r"""                <RowDefinition Height="*" />
                <RowDefinition Height="Auto" />
                <RowDefinition Height="Auto" />
            </Grid.RowDefinitions>
""",
     r"""                <!-- The table keeps at least a few rows; the details share leftover height and scroll (BUG-010). -->
                <RowDefinition Height="3*" MinHeight="120" />
                <RowDefinition Height="Auto" />
                <RowDefinition x:Name="DetailsRow" Height="2*" />
            </Grid.RowDefinitions>
"""),
    (XAML,
     r"""            <Border Grid.Row="5" BorderBrush="#2A2A3A" BorderThickness="0,1,0,0" Padding="0,10,0,0">
                <ScrollViewer MaxHeight="260" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
                    <StackPanel>
                        <TextBlock Text="SELECTED PROCESS · DETAILS" Foreground="#C4C4D8" FontSize="12" />
""",
     r"""            <Border x:Name="DetailsBorder" Grid.Row="5" BorderBrush="#2A2A3A" BorderThickness="0,1,0,0" Padding="0,10,0,0">
                <ScrollViewer x:Name="DetailsScroller" MaxHeight="260" VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
                    <!-- Top alignment keeps ActualHeight equal to the content's own height. -->
                    <StackPanel x:Name="DetailsContent" VerticalAlignment="Top">
                        <TextBlock Text="SELECTED PROCESS · DETAILS" Foreground="#C4C4D8" FontSize="12" />
"""),
    (CODE,
     r"""        _ = ProcessSortGlyphs.Track(ProcessGrid,
            () => DataContext is ProcessTableViewModel model ? (model.SortColumn, model.SortDescending) : null);
    }
""",
     r"""        _ = ProcessSortGlyphs.Track(ProcessGrid,
            () => DataContext is ProcessTableViewModel model ? (model.SortColumn, model.SortDescending) : null);
        DetailsContent.SizeChanged += (_, _) => FitDetailsRow();
    }

    // The details row is a 2* share of the leftover height, but never taller than its content
    // (capped by the scroller), so a tall panel gives the table the rest and a short panel
    // scrolls the details instead of squeezing the table to its header (BUG-010).
    private void FitDetailsRow()
    {
        var chrome = DetailsBorder.BorderThickness.Top + DetailsBorder.BorderThickness.Bottom +
                     DetailsBorder.Padding.Top + DetailsBorder.Padding.Bottom;
        var height = Math.Min(DetailsContent.ActualHeight, DetailsScroller.MaxHeight) + chrome;
        if (!height.Equals(DetailsRow.MaxHeight)) DetailsRow.MaxHeight = height;
    }
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
