"""Patch 0062: name the Windows policy when the Sandbox blocks VMC (BUG-012).

After a failed smoke the runner logs the Smart App Control state and recent Code Integrity events of
the disposable guest. Read-only: it never changes or works around a policy. Uses the shared runner
from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]

EDITS = [
    (ROOT / "scripts/sandbox/Invoke-VmcOfflineSmoke.ps1",
     "        Write-Output \"Desktop smoke exit code: $script:exitCode\"\n",
     "        Write-Output \"Desktop smoke exit code: $script:exitCode\"\n"
     "        if ($script:exitCode -ne 0) {\n"
     "            # Read-only: says which guest policy blocked an unsigned build, and never changes it.\n"
     "            $policy = Get-ItemProperty 'HKLM:\\SYSTEM\\CurrentControlSet\\Control\\CI\\Policy' -ErrorAction SilentlyContinue\n"
     "            Write-Output \"Smart App Control state (0 off, 1 on, 2 evaluation): $($policy.VerifiedAndReputablePolicyState)\"\n"
     "            Get-WinEvent -LogName 'Microsoft-Windows-CodeIntegrity/Operational' -MaxEvents 40 -ErrorAction SilentlyContinue |\n"
     "                Where-Object { $_.Id -in 3033, 3076, 3077 -and $_.Message -match 'VoidMemoryControl' } | Select-Object -First 3 |\n"
     "                ForEach-Object { \"Code Integrity event $($_.Id): $($_.Message)\" }\n"
     "        }\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
