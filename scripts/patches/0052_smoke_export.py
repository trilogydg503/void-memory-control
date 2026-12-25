"""Patch 0052: desktop smoke drives the opt-in export end to end (ADR 0002 step 5; no BUG).

- Checks that "Include executable paths in process exports" is off at launch (read-only).
- Exports the process list as JSON and the system history as CSV through the real Windows Save
  dialog, driven only by UI Automation patterns (no global input), into a disposable folder under
  %TEMP% that the script creates and deletes afterwards.
- Verifies the JSON format, includesExecutablePaths = false, no executablePath field, VMC's own PID
  listed, and the CSV header plus at least one reading.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SMOKE = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (SMOKE,
     r"""# Read-only: fails if the launched VMC process owns any TCP connection or UDP endpoint.
""",
     r"""# Saves one export through the real Save dialog, driven by UI Automation patterns only.
# $Path must be inside the disposable folder this script created.
function Save-VmcExport([string] $Button, [string] $Title, [string] $Path) {
    Invoke-VmcButton $Button
    $dialogCondition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Title))
    $dialog = Wait-For "the '$Title' Save dialog" {
        $found = $window.FindFirst([System.Windows.Automation.TreeScope]::Children, $dialogCondition)
        if ($null -eq $found) {
            $found = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
                [System.Windows.Automation.TreeScope]::Children, $dialogCondition)
        }
        $found
    }
    $nameBox = Wait-For 'the Save dialog file name box' {
        $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, '1001'))
    }
    $nameBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Path)
    $saveCondition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, '1'),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Button))
    $save = Wait-For 'the Save button' { $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $saveCondition) }
    $save.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    $fileName = Split-Path -Leaf $Path
    Wait-For "the export status for $fileName" {
        $text = Get-Text 'ExportStatus'
        if ($text -like 'Export failed*') { throw "VMC reported: $text" }
        if ($text -like "Saved $fileName (*") { $text }
    }
}

# Read-only: fails if the launched VMC process owns any TCP connection or UDP endpoint.
"""),
    (SMOKE,
     r"""    Select-RamInterval '5'
""",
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

    Select-RamInterval '5'
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
