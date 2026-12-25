"""Patch 0031: run the read-only memory source comparison in Test-Vmc.ps1 (Phase 1 feature; no BUG).

Each verification run checks that GlobalMemoryStatusEx / GetPerformanceInfo agree with the local
Windows memory counters behind Task Manager. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "scripts/Test-Vmc.ps1"

EDITS = [
    (SCRIPT,
     """    Write-Output 'PASS Read-only source audit.'
""",
     """    Write-Output 'PASS Read-only source audit.'

    & (Join-Path $PSScriptRoot 'Compare-VmcMemory.ps1') -Samples 1
    if ($LASTEXITCODE -ne 0) { throw "Memory source comparison failed (exit code $LASTEXITCODE)." }
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
