"""Patch 0038: desktop smoke checks the insights panel (ADR 0002 increment 2; no BUG).

Right after launch the panel must say it is collecting readings (the run is under 60 s).
A soak of 70 s or more must leave the collecting state: no insight, or listed insights.
Read-only UI Automation; nothing is clicked. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (TARGET,
     "    Write-Output 'PASS Live system samples and populated process inventory.'\n"
     "    Assert-NoNetworkEndpoints 'after sampling started'\n",
     "    Write-Output 'PASS Live system samples and populated process inventory.'\n"
     "    Assert-NoNetworkEndpoints 'after sampling started'\n"
     "\n"
     "    $null = Wait-For 'the insights panel collecting status' {\n"
     "        (Get-Text 'InsightsStatus') -match '^Collecting readings\\. Insights need '\n"
     "    }\n"
     "    Write-Output 'PASS Insights panel reports that it is collecting readings after launch.'\n"),
    (TARGET,
     "        Write-Output \"PASS VMC remained responsive during the $SoakSeconds-second soak. Resource readings are observations.\"\n",
     "        Write-Output \"PASS VMC remained responsive during the $SoakSeconds-second soak. Resource readings are observations.\"\n"
     "        if ($SoakSeconds -ge 70) {\n"
     "            $insightStatus = Wait-For 'the insights panel to finish collecting' {\n"
     "                $text = Get-Text 'InsightsStatus'\n"
     "                if ($text -match '^(No insight right now\\.|\\d+ insights? from this session)') { $text }\n"
     "            }\n"
     "            Write-Output \"PASS Insights panel left the collecting state: $insightStatus\"\n"
     "        }\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
