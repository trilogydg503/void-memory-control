"""Patch 0017: keep BUG-004 assertions visible; BUG-005 has its own disposal test."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
EDITS = [
    (ROOT / "tests/VoidMemoryControl.Tests/SamplerShutdownTests.cs",
     "            await sampler.DisposeAsync();\n        }\n    }\n\n    [TestMethod]",
     "            try { await sampler.DisposeAsync(); }\n            catch (ObjectDisposedException) { /* BUG-005 is asserted separately. */ }\n        }\n    }\n\n    [TestMethod]"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
