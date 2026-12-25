"""Patch 0061: keep the full desktop-smoke error in the Sandbox log (BUG-012).

In Windows PowerShell 5.1, redirected native stderr becomes error records. With
ErrorActionPreference Stop, the first line ended the script block, so the log lost the cause and the
real exit code. Only the native call now runs with Continue; its exit code still decides the result.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]

EDITS = [
    (ROOT / "scripts/sandbox/Invoke-VmcOfflineSmoke.ps1",
     "        & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -Mta `\n",
     "        # Stderr lines are log text here; the exit code below decides the result (BUG-012).\n"
     "        $ErrorActionPreference = 'Continue'\n"
     "        & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -Mta `\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
