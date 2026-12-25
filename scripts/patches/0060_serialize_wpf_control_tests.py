"""Patch 0060: run the WPF control tests one at a time (BUG-011).

WPF's shared XAML type cache can throw KeyNotFoundException when several STA threads load XAML for
the first time together. The suite runs methods in parallel, so ProcessPanelLayoutTests failed
occasionally. The app loads XAML on one UI thread and is not affected. No assertion changes.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TESTS = ROOT / "tests/VoidMemoryControl.Tests"

EDITS = [
    (TESTS / f"{name}.cs",
     f"[TestClass]\npublic sealed class {name}",
     f"[TestClass]\n[DoNotParallelize] // WPF's shared XAML cache is not safe for parallel first loads (BUG-011).\npublic sealed class {name}")
    for name in ("ProcessPanelLayoutTests", "ProcessSortGlyphTests")
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
