"""Patch 0012: keep linked summary source entries unique across the new feature's patch chain.

Phase 1 feature tooling follow-up; no BUG. Validate exact anchors before writes; preserve encoding/newlines.
"""
import runpy
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
ASYNC = '    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Commands\\AsyncRelayCommand.cs" Link="Presentation\\AsyncRelayCommand.cs" />'
MODEL = '    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\ViewModels\\MemorySummaryViewModel.cs" Link="Presentation\\MemorySummaryViewModel.cs" />'
SERVICE = '    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Services\\WpfTextClipboard.cs" Link="Presentation\\WpfTextClipboard.cs" />'

runner["main"].__globals__["EDITS"] = [
    (ROOT / "tests" / "VoidMemoryControl.Tests" / "VoidMemoryControl.Tests.csproj",
     "\n".join([ASYNC, MODEL, ASYNC, SERVICE, MODEL]), "\n".join([ASYNC, SERVICE, MODEL])),
    (Path(__file__).with_name("0009_wire_memory_summary.py"),
     "\n".join([ASYNC, MODEL]).replace("\\", "\\\\"),
     "\n".join([ASYNC, SERVICE, MODEL]).replace("\\", "\\\\")),
]

if __name__ == "__main__":
    raise SystemExit(runner["main"]())
