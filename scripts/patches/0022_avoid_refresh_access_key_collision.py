"""Patch 0022: give system-memory Refresh Alt+M; preserve process Refresh Alt+R (no BUG)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
EDITS = [
    (ROOT / "src/VoidMemoryControl.App/MainWindow.xaml", 'Content="Refresh _RAM"', 'Content="Refresh _memory"'),
    (Path(__file__).with_name("0019_add_manual_ram_refresh.py"), 'Content="Refresh _RAM"', 'Content="Refresh _memory"'),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
