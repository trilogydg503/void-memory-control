"""Patch 0054: confirm the export path in the Save dialog before clicking Save (smoke fix; no BUG).

Windows Sandbox run 2026-11-25: "Timed out waiting for the export status for processes.json".
Likely cause (unconfirmed): on the slower guest the smoke set the file name before the dialog had
filled in its own suggested name, which then replaced ours. A Save click would then write the
default name to the dialog's default folder. On the host that could put a file in the operator's
Documents folder, so the smoke now:
1. waits until the file-name box shows the suggested "vmc-…" name (dialog ready),
2. sets the path and waits until the box shows exactly that path,
3. only then posts the Save click,
4. fails at once if VMC reports saving any other file, and includes the last status on timeout.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SMOKE = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (SMOKE,
     r"""    function Find-DialogWindow([string] $Id, [string] $Class) {
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ClassNameProperty, $Class))
        $element = $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element -and $element.Current.NativeWindowHandle -ne 0) { [IntPtr] $element.Current.NativeWindowHandle }
    }
    $nameBox = Wait-For 'the Save dialog file name box' { Find-DialogWindow '1001' 'Edit' }
    $save = Wait-For 'the Save button' { Find-DialogWindow '1' 'Button' }
    $null = [VmcSmoke.Native]::SendMessageW($nameBox, 0x000C, [IntPtr]::Zero, $Path)          # WM_SETTEXT
    if (-not [VmcSmoke.Native]::PostMessageW($save, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)) { # BM_CLICK
        throw 'Could not post the Save click to the export dialog.'
    }
    $fileName = Split-Path -Leaf $Path
    Wait-For "the export status for $fileName" {
        $text = Get-Text 'ExportStatus'
        if ($text -like 'Export failed*') { throw "VMC reported: $text" }
        if ($text -like "Saved $fileName (*") { $text }
    }
""",
     r"""    function Find-DialogControl([string] $Id, [string] $Class) {
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ClassNameProperty, $Class))
        $element = $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element -and $element.Current.NativeWindowHandle -ne 0) { $element }
    }
    $nameBox = Wait-For 'the Save dialog file name box' { Find-DialogControl '1001' 'Edit' }
    $save = Wait-For 'the Save button' { Find-DialogControl '1' 'Button' }
    # The dialog fills in its suggested name once ready. Set ours only after that, and confirm it,
    # so a late fill-in can never make the click save a default-named file in a default folder.
    $null = Wait-For 'the Save dialog to show the suggested name' { $nameBox.Current.Name -like 'vmc-*' }
    $null = [VmcSmoke.Native]::SendMessageW([IntPtr] $nameBox.Current.NativeWindowHandle, 0x000C, [IntPtr]::Zero, $Path) # WM_SETTEXT
    $null = Wait-For 'the Save dialog to show the export path' { $nameBox.Current.Name -eq $Path }
    if (-not [VmcSmoke.Native]::PostMessageW([IntPtr] $save.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)) { # BM_CLICK
        throw 'Could not post the Save click to the export dialog.'
    }
    $fileName = Split-Path -Leaf $Path
    $script:lastExportStatus = ''
    try {
        Wait-For "the export status for $fileName" {
            $text = Get-Text 'ExportStatus'
            $script:lastExportStatus = $text
            if ($text -like 'Export failed*') { throw "VMC reported: $text" }
            if ($text -like "Saved $fileName (*") { $text }
            elseif ($text -like 'Saved *' -and $text -ne $before) { throw "VMC saved a different file: $text" }
        }
    } catch {
        throw "$($_.Exception.Message) Last export status: '$script:lastExportStatus'."
    }
"""),
    (SMOKE,
     r"""function Save-VmcExport([string] $Button, [string] $Title, [string] $Path) {
    Invoke-VmcButton $Button
""",
     r"""function Save-VmcExport([string] $Button, [string] $Title, [string] $Path) {
    $before = Get-Text 'ExportStatus'
    Invoke-VmcButton $Button
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
