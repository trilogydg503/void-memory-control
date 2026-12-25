"""Patch 0058: the publish check accepts GitHub's own no-reply address (tooling fix; no BUG).

Publish-Vmc.ps1 names that address in its author check, so it blocked itself. Any other address at
that domain is still blocked. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]

EDITS = [
    (ROOT / "scripts/Publish-Vmc.ps1",
     r"$allowed = '^(noreply@anthropic\.com|",
     r"$allowed = '^(noreply@(anthropic|github)\.com|"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
