"""Patch 0040: desktop smoke checks Start with Windows read-only (opt-in autostart; no BUG).

Finds the checkbox, waits for the status to finish loading and, when the current user's
Startup folder has no VMC shortcut, requires the checkbox to be off with an "Off." status.
It never toggles the setting, so a test run can never add or remove autostart.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (TARGET,
     "    Write-Output 'PASS Insights panel reports that it is collecting readings after launch.'\n",
     "    Write-Output 'PASS Insights panel reports that it is collecting readings after launch.'\n"
     "\n"
     "    # Read-only: never toggled, so the smoke test cannot add or remove autostart.\n"
     "    $startup = Wait-For 'the Start with Windows checkbox' { Find-Control 'Start with Windows' }\n"
     "    if ($startup.Current.ControlType -ne [System.Windows.Automation.ControlType]::CheckBox) {\n"
     "        throw 'Start with Windows is not exposed as a check box.'\n"
     "    }\n"
     "    $startupStatus = Wait-For 'the Start with Windows status' {\n"
     "        $text = Get-Text 'StartupStatus'\n"
     "        if ($text -and $text -notmatch '^(Checking|Updating) ') { $text }\n"
     "    }\n"
     "    $startupShortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'Void Memory Control.lnk'\n"
     "    $toggle = $startup.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState\n"
     "    if (-not (Test-Path -LiteralPath $startupShortcut)) {\n"
     "        if ($toggle -ne [System.Windows.Automation.ToggleState]::Off -or $startupStatus -notmatch '^Off\\. ') {\n"
     "            throw \"Start with Windows must be off without a shortcut (toggle $toggle, status '$startupStatus').\"\n"
     "        }\n"
     "        Write-Output 'PASS Start with Windows is off by default with no Startup shortcut (read-only; not toggled).'\n"
     "    } else {\n"
     "        Write-Output \"INFO A Startup shortcut exists; VMC reports: $startupStatus (not toggled).\"\n"
     "    }\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
