"""Patch 0034: assert in the desktop smoke that VMC owns no network endpoints (Phase 1 verification; no BUG).

Direct evidence for CLAUDE.md §6 gate 6 on a connected host, alongside the source audit and
the offline Sandbox launch: the launched VMC PID must own no TCP connections or UDP endpoints,
checked after live sampling starts and again before close. Read-only queries only.
Uses the shared validate-all-then-write runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
DESKTOP = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (DESKTOP,
     """$launch = [Diagnostics.ProcessStartInfo]::new((Get-Item -LiteralPath $Executable).FullName)
""",
     """# Read-only: fails if the launched VMC process owns any TCP connection or UDP endpoint.
function Assert-NoNetworkEndpoints([string] $When) {
    $null = Get-Command Get-NetTCPConnection, Get-NetUDPEndpoint -ErrorAction Stop
    $tcp = @(Get-NetTCPConnection -OwningProcess $app.Id -ErrorAction SilentlyContinue)
    $udp = @(Get-NetUDPEndpoint -OwningProcess $app.Id -ErrorAction SilentlyContinue)
    if ($tcp.Count -gt 0 -or $udp.Count -gt 0) {
        ($tcp + $udp) | Format-Table -AutoSize | Out-String | Write-Output
        throw "VMC owns network endpoints $When (TCP $($tcp.Count), UDP $($udp.Count))."
    }
    Write-Output "PASS VMC owns no TCP connections or UDP endpoints ($When)."
}

$launch = [Diagnostics.ProcessStartInfo]::new((Get-Item -LiteralPath $Executable).FullName)
"""),
    (DESKTOP,
     """    Write-Output 'PASS Live system samples and populated process inventory.'
""",
     """    Write-Output 'PASS Live system samples and populated process inventory.'
    Assert-NoNetworkEndpoints 'after sampling started'
"""),
    (DESKTOP,
     """    if ($ClipboardAfterExit) {
        Invoke-VmcButton 'Copy system memory summary'
""",
     """    Assert-NoNetworkEndpoints 'before close'

    if ($ClipboardAfterExit) {
        Invoke-VmcButton 'Copy system memory summary'
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
