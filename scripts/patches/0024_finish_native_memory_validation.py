"""Patch 0024: finish x64 boundary tests and sampler spacing; no confirmed bug ID."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TEST = ROOT / "tests/VoidMemoryControl.Tests/MemorySourceFailureTests.cs"
EDITS = [
    (TEST, "Assert.AreEqual((physicalOk ? 0 : 1) + (commitOk ? 0 : 1), snapshot.Issues.Count);",
     "Assert.HasCount((physicalOk ? 0 : 1) + (commitOk ? 0 : 1), snapshot.Issues);"),
    (TEST, "(nuint)(1UL << 32)", "nuint.CreateChecked(1UL << 32)"),
    (TEST, "(nuint)(1UL << 33)", "nuint.CreateChecked(1UL << 33)"),
    (ROOT / "src/VoidMemoryControl.Windows/Memory/Win32MemorySampler.cs",
     "    }\n    public MemorySnapshot Sample()", "    }\n\n    public MemorySnapshot Sample()"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
