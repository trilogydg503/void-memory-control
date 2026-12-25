"""Patch 0035: set the Phase 1 release version to 0.1.0 (Phase 1 sign-off; no BUG).

The build verified for "Claude Approved" must be the exact build that is tagged, so the version
changes before the final soak and offline runs. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]

EDITS = [
    (ROOT / "Directory.Build.props",
     "    <Version>0.0.1</Version>",
     "    <Version>0.1.0</Version>"),
    (ROOT / "src/VoidMemoryControl.App/app.manifest",
     '<assemblyIdentity version="0.0.1.0" name="VoidMemoryControl.app" />',
     '<assemblyIdentity version="0.1.0.0" name="VoidMemoryControl.app" />'),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
