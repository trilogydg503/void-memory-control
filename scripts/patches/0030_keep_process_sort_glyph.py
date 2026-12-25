"""Patch 0030: keep the process table sort arrow after row replacement (BUG-007).

WPF DataGrid clears column SortDirection whenever ItemsSource is replaced. The panel now
re-applies the view model's sort through ProcessSortGlyphs, and the tests link that helper.
Uses the shared validate-all-then-write runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
PANEL = ROOT / "src/VoidMemoryControl.App/Views/ProcessPanel.xaml.cs"
TESTS = ROOT / "tests/VoidMemoryControl.Tests/VoidMemoryControl.Tests.csproj"

EDITS = [
    (PANEL,
     """    public ProcessPanel() => InitializeComponent();
""",
     """    public ProcessPanel()
    {
        InitializeComponent();
        // Replacing Rows clears DataGrid header arrows; restore them from the view model (BUG-007).
        // The subscription lasts as long as this panel's grid.
        _ = ProcessSortGlyphs.Track(ProcessGrid,
            () => DataContext is ProcessTableViewModel model ? (model.SortColumn, model.SortDescending) : null);
    }
"""),
    (PANEL,
     """        model.ToggleSort(column);
        foreach (var header in ProcessGrid.Columns) header.SortDirection = null;
        e.Column.SortDirection = model.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
""",
     """        model.ToggleSort(column);
        ProcessSortGlyphs.Apply(ProcessGrid, model.SortColumn, model.SortDescending);
"""),
    (PANEL,
     "using System.ComponentModel;\nusing System.Windows.Controls;",
     "using System.Windows.Controls;"),
    (TESTS,
     """    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\ViewModels\\MemorySummaryViewModel.cs" Link="Presentation\\MemorySummaryViewModel.cs" />
""",
     """    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\ViewModels\\MemorySummaryViewModel.cs" Link="Presentation\\MemorySummaryViewModel.cs" />
    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Views\\ProcessSortGlyphs.cs" Link="Presentation\\ProcessSortGlyphs.cs" />
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
