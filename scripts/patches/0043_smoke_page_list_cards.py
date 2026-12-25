"""Patch 0043: desktop smoke checks the page-list cards (ADR 0002 increment 3a; no BUG).

After launch, the Cached, Standby, Modified and Free cards must each show an IEC byte value
read from the real PDH counters, not "unavailable" or the waiting placeholder. Read-only.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SMOKE = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (SMOKE,
     "    $chartNames = @(\n",
     "    $pageListCards = [ordered]@{ CachedValue = 'Cached'; StandbyValue = 'Standby'; ModifiedValue = 'Modified'; FreeValue = 'Free' }\n"
     "    $pageListText = Wait-For 'the Cached, Standby, Modified and Free cards to show readings' {\n"
     "        $values = foreach ($id in $pageListCards.Keys) { Get-Text $id }\n"
     "        $ready = @($values | Where-Object { $_ -match '^\\d+([.,]\\d)? (B|KiB|MiB|GiB|TiB)$' })\n"
     "        if ($ready.Count -eq $pageListCards.Count) {\n"
     "            $i = 0\n"
     "            ($pageListCards.Values | ForEach-Object { '{0} {1}' -f $_, $values[$i++] }) -join ', '\n"
     "        }\n"
     "    }\n"
     "    Write-Output \"PASS Page-list cards read from PDH counters: $pageListText.\"\n"
     "\n"
     "    $chartNames = @(\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
