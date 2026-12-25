"""Patch 0059: set the Phase 2 release candidate version to 0.2.0 (no BUG).

The approved build must be the exact build that was checked, so the version changes before the
ship-gate runs. Setting it approves nothing. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]

EDITS = [
    (ROOT / "Directory.Build.props",
     "    <Version>0.1.0</Version>",
     "    <Version>0.2.0</Version>"),
    (ROOT / "src/VoidMemoryControl.App/app.manifest",
     '<assemblyIdentity version="0.1.0.0" name="VoidMemoryControl.app" />',
     '<assemblyIdentity version="0.2.0.0" name="VoidMemoryControl.app" />'),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
