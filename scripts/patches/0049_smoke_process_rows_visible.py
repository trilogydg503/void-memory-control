"""Patch 0049: desktop smoke requires the process table to stay usable with a trend shown (BUG-010).

Before selecting the launched VMC row, the smoke records that row's on-screen height. After the
trend summary appears, the table's bounding rectangle must be at least three row heights tall
(header plus about two rows), so the details pane cannot squeeze the table to its header again.
DPI-independent: both heights come from the same UI Automation tree. Read-only.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SMOKE = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (SMOKE,
     r"""    $row = Wait-For 'the filtered VMC row' { $grid.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $rowCondition) }
    $row.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $trend = Wait-For 'the selected process trend' {
        $text = Get-Text 'SelectedProcessTrend'
        if ($text -match '^Private bytes over ') { $text }
    }
    Write-Output "PASS Selected process trend: $trend"
""",
     r"""    $row = Wait-For 'the filtered VMC row' { $grid.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $rowCondition) }
    $rowHeight = $row.Current.BoundingRectangle.Height
    if (-not ($rowHeight -gt 0)) { throw "The filtered VMC row has no on-screen height ($rowHeight)." }
    $row.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $trend = Wait-For 'the selected process trend' {
        $text = Get-Text 'SelectedProcessTrend'
        if ($text -match '^Private bytes over ') { $text }
    }
    Write-Output "PASS Selected process trend: $trend"
    # BUG-010: the details pane must not squeeze the table down to its header.
    $gridHeight = Wait-For 'the process table to keep room for rows' {
        $height = $grid.Current.BoundingRectangle.Height
        if ($height -ge 3 * $rowHeight) { $height }
    } 3000
    Write-Output ('PASS Process table keeps {0:F0} px for rows with the trend shown (row {1:F0} px).' -f $gridHeight, $rowHeight)
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
