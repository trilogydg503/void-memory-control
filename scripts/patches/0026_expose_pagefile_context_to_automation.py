"""Patch 0026: expose the full pagefile explanation as its automation name; no confirmed bug ID."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
OLD = 'AutomationProperties.Name="Commit and pagefile context"'
NEW = 'AutomationProperties.Name="{x:Static presentation:CommitCapacityReadout.PagefileContext}"'
EDITS = [(ROOT / path, OLD, NEW) for path in (
    "src/VoidMemoryControl.App/MainWindow.xaml",
    "scripts/patches/0025_add_commit_capacity_readout.py",
)]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
