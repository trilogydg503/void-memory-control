"""Patch 0011: retain the test project's IO import after enabling nonvisual WPF worker tests.

Phase 1 feature build follow-up; no BUG. WPF changes the SDK's implicit using set.
"""
import runpy
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
runner["main"].__globals__["EDITS"] = [
    (ROOT / "tests" / "VoidMemoryControl.Tests" / "VoidMemoryControl.Tests.csproj",
     '    <Using Include="Microsoft.VisualStudio.TestTools.UnitTesting" />',
     '    <Using Include="Microsoft.VisualStudio.TestTools.UnitTesting" />\n    <Using Include="System.IO" />'),
]

if __name__ == "__main__":
    raise SystemExit(runner["main"]())
