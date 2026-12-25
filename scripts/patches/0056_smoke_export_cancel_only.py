"""Patch 0056: the desktop smoke opens and cancels the export dialogs; it never saves (smoke fix; no BUG).

Third attempt (0053-0055) fought back: in Windows Sandbox (guest 10.0.26100) the common Save dialog
saved its own suggested name although its only file-name Edit showed the export path set with
WM_SETTEXT. A smoke step that can save a default-named file could put a stray export into the
operator's Documents on a future Windows build, so per CLAUDE.md §5 it takes the smaller safe step:
- the paths checkbox must be off at launch (unchanged),
- each Export button must open a Save dialog with its own title, owned by the test instance,
- the smoke posts BM_CLICK to that dialog's Cancel button (AutomationId 2, class Button) only,
- VMC must then report "Export canceled. Nothing was written." and the dialog must be gone.
File content and the atomic write stay covered by ExportTests with real files in a temp folder.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SMOKE = ROOT / "scripts/Test-VmcDesktop.ps1"

OLD_FUNCTION_START = r"""# Saves one export through the real Save dialog. The dialog's Win32 controls have no UI Automation
# patterns in this client, so the file name (WM_SETTEXT) and the Save click (BM_CLICK) are sent to
# those two windows of the test instance only. $Path must be inside the disposable folder created here.
function Save-VmcExport([string] $Button, [string] $Title, [string] $Path) {
    $before = Get-Text 'ExportStatus'
    Invoke-VmcButton $Button
"""

OLD_FUNCTION_TAIL = r"""    function Find-DialogControl([string] $Id, [string] $Class) {
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ClassNameProperty, $Class))
        $element = $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element -and $element.Current.NativeWindowHandle -ne 0) { $element }
    }
    $editCondition = [System.Windows.Automation.PropertyCondition]::new(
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
}
"""

EDITS = [
    (SMOKE,
     r"""# Window messages for the Save dialog's own Edit and Button only (see Save-VmcExport). No global input.
Add-Type -Namespace VmcSmoke -Name Native -MemberDefinition '[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr wParam, string lParam); [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);'
""",
     r"""# One window message, to the export Save dialog's own Cancel button only (see Close-VmcExportDialog). No global input.
Add-Type -Namespace VmcSmoke -Name Native -MemberDefinition '[DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);'
"""),
    (SMOKE,
     OLD_FUNCTION_START,
     r"""# Opens one export's Save dialog and cancels it. Never saves: in Windows Sandbox the common dialog
# ignored a programmatically set file name, so a scripted Save could write a default-named file to a
# default folder (patch 0056). The dialog's Win32 Cancel button has no UI Automation pattern in this
# client, so BM_CLICK is posted to that one button of the test instance's dialog.
function Close-VmcExportDialog([string] $Button, [string] $Title) {
    Invoke-VmcButton $Button
"""),
    (SMOKE,
     OLD_FUNCTION_TAIL,
     r"""    $cancelCondition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, '2'),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'Button'))
    $cancel = Wait-For "the '$Title' Cancel button" {
        $element = $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cancelCondition)
        if ($null -ne $element -and $element.Current.NativeWindowHandle -ne 0) { $element }
    }
    if (-not [VmcSmoke.Native]::PostMessageW([IntPtr] $cancel.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)) { # BM_CLICK
        throw "Could not post the Cancel click to the '$Title' dialog."
    }
    $status = Wait-For "the '$Title' cancel status" {
        $text = Get-Text 'ExportStatus'
        if ($text -like 'Saved *' -or $text -like 'Export failed*') { throw "Cancel must not write; VMC reported: $text" }
        if ($text -eq 'Export canceled. Nothing was written.') { $text }
    }
    $null = Wait-For "the '$Title' dialog to close" {
        $null -eq $window.FindFirst([System.Windows.Automation.TreeScope]::Children, $dialogCondition) -and
        $null -eq [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Children, $dialogCondition)
    }
    $status
}
"""),
    (SMOKE,
     r"""    # Opt-in export (ADR 0002 step 5). Writes only into a disposable folder created here, then deletes it.
    $pathsBox = Wait-For 'the include-paths checkbox' { Find-Control 'Include executable paths in process exports' }
    $pathsState = $pathsBox.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
    if ($pathsState -ne [System.Windows.Automation.ToggleState]::Off) {
        throw "Include executable paths must be off at launch (state $pathsState)."
    }
    $exportFolder = Join-Path ([IO.Path]::GetTempPath()) ('vmc-smoke-export-' + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $exportFolder
    try {
        $processFile = Join-Path $exportFolder 'processes.json'
        $processStatus = Save-VmcExport 'Export process list' 'Export process list' $processFile
        $export = Get-Content -LiteralPath $processFile -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($export.format -ne 'vmc-processes' -or $export.includesExecutablePaths -ne $false) {
            throw "Unexpected process export header (format '$($export.format)', paths '$($export.includesExecutablePaths)')."
        }
        if (@($export.processes | Where-Object { $_.PSObject.Properties.Name -contains 'executablePath' }).Count -gt 0) {
            throw 'The process export contains executable paths although the box is off.'
        }
        if (-not (@($export.processes | Where-Object { $_.pid -eq $app.Id }).Count -eq 1)) {
            throw "The process export does not list the VMC test instance (PID $($app.Id))."
        }
        Write-Output "PASS Process export without paths: $processStatus"

        $historyFile = Join-Path $exportFolder 'history.csv'
        $historyStatus = Save-VmcExport 'Export system memory history' 'Export system memory history' $historyFile
        $lines = @(Get-Content -LiteralPath $historyFile -Encoding UTF8)
        if ($lines.Count -lt 2 -or $lines[0] -notlike 'timestamp,total_physical_bytes,in_use_bytes,available_bytes,*') {
            throw "Unexpected history CSV ($($lines.Count) lines, header '$($lines[0])')."
        }
        Write-Output "PASS System history export: $historyStatus"
    } finally {
        Remove-Item -LiteralPath $exportFolder -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $exportFolder) { throw "Could not remove the disposable export folder $exportFolder." }
""",
     r"""    # Opt-in export (ADR 0002 step 5). Opens and cancels each Save dialog; never writes a file.
    $pathsBox = Wait-For 'the include-paths checkbox' { Find-Control 'Include executable paths in process exports' }
    $pathsState = $pathsBox.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
    if ($pathsState -ne [System.Windows.Automation.ToggleState]::Off) {
        throw "Include executable paths must be off at launch (state $pathsState)."
    }
    foreach ($exportButton in 'Export process list', 'Export system memory history') {
        $canceled = Close-VmcExportDialog $exportButton $exportButton
        Write-Output "PASS '$exportButton' opens its Save dialog; Cancel writes nothing: $canceled"
    }
    Write-Output 'PASS Include executable paths is off at launch (read-only; not toggled).'
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
