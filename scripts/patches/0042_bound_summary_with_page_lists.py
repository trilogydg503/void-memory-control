"""Patch 0042: raise the Copy summary length bound for the page-list lines (ADR 0002 increment 3a; no BUG).

Patch 0041 adds four values, an availability line, the counter source and the cache explanation,
taking the worst-case summary from under 2000 to about 2040 characters. The test exists to prove
raw diagnostics (a 10,000-character issue) never reach the summary; 2600 still proves that.
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TESTS = ROOT / "tests/VoidMemoryControl.Tests/MemorySummaryTests.cs"

EDITS = [
    (TESTS,
     "        Assert.IsLessThan(2000, text.Length);\n",
     "        // Bounded and far below the 10,000-character issue; page-list lines (patch 0041) need ~2040.\n"
     "        Assert.IsLessThan(2600, text.Length);\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
