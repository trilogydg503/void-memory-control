"""Patch 0046: desktop smoke checks the selected-process trend (ADR 0002 step 4a/4b; no BUG).

While the filter shows only the launched VMC instance, the smoke selects that row through UI
Automation and requires the trend summary to report "Private bytes over …", proving the
per-process history kept continuous readings of one identity. Selection changes nothing.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SMOKE = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (SMOKE,
     r"""    $valuePattern.SetValue('')
    Write-Output 'PASS Process filtering and refresh through WPF controls.'
""",
     r"""    $grid = Wait-For 'the process table' { Find-Control 'Read-only process memory inventory' }
    $rowCondition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::DataItem)
    $row = Wait-For 'the filtered VMC row' { $grid.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $rowCondition) }
    $row.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $trend = Wait-For 'the selected process trend' {
        $text = Get-Text 'SelectedProcessTrend'
        if ($text -match '^Private bytes over ') { $text }
    }
    Write-Output "PASS Selected process trend: $trend"
    $valuePattern.SetValue('')
    Write-Output 'PASS Process filtering and refresh through WPF controls.'
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
