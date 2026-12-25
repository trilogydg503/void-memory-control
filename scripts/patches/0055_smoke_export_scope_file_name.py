"""Patch 0055: find the Save dialog's file-name edit under FileNameControlHost (smoke fix; no BUG).

Windows Sandbox rerun 2026-11-25 (guest 10.0.26100): the smoke confirmed that the first Edit with
AutomationId 1001 showed the export path, yet VMC reported "Saved vmc-processes-…csv": the dialog
saved its own suggested name, so that Edit was not the file-name box the dialog reads. The smoke
now searches only under the "File name" host (AutomationId FileNameControlHost), requires exactly
one Edit there, and logs how many id-1001 Edits the dialog has, to confirm the cause.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SMOKE = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (SMOKE,
     r"""    $nameBox = Wait-For 'the Save dialog file name box' { Find-DialogControl '1001' 'Edit' }
""",
     r"""    $editCondition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ClassNameProperty, 'Edit')
    $nameBox = Wait-For 'the Save dialog file name box' {
        $hostElement = $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::AutomationIdProperty, 'FileNameControlHost'))
        if ($null -ne $hostElement) {
            $edits = @($hostElement.FindAll([System.Windows.Automation.TreeScope]::Descendants, $editCondition))
            if ($edits.Count -gt 1) { throw "The file name host has $($edits.Count) Edit controls; expected one." }
            if ($edits.Count -eq 1 -and $edits[0].Current.NativeWindowHandle -ne 0) { $edits[0] }
        }
    }
    $sameId = @($dialog.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, '1001'),
        $editCondition))).Count
    # Write-Host: the caller captures this function's output as the export status.
    Write-Host "INFO Save dialog has $sameId Edit control(s) with id 1001; using the one under the File name host."
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
