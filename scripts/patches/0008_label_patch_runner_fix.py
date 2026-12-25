"""Patch 0008: attach the verified tooling bug ID to the patch-runner fix (BUG-003)."""
import runpy
from pathlib import Path

runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
runner["main"].__globals__["EDITS"] = [
    (Path(__file__).with_name("0007_support_deletion_reruns.py"),
     "Phase 1 patch tooling follow-up; no product BUG. Existing addition/replacement checks are preserved.",
     "BUG-003 (tooling): existing addition/replacement checks are preserved."),
]

if __name__ == "__main__":
    raise SystemExit(runner["main"]())
