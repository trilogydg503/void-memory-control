"""Patch 0047: compile the real ProcessPanel XAML into the test assembly (BUG-010 regression).

The tests link App sources instead of referencing the App exe. Linking ProcessPanel.xaml as a
Page, plus its code-behind and ProcessTrendChart, lets ProcessPanelLayoutTests measure the real
panel layout off-screen. No product code changes. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TESTS = ROOT / "tests/VoidMemoryControl.Tests/VoidMemoryControl.Tests.csproj"

EDITS = [
    (TESTS,
     r"""    <Compile Include="..\..\src\VoidMemoryControl.App\Views\ProcessSortGlyphs.cs" Link="Presentation\ProcessSortGlyphs.cs" />
  </ItemGroup>
""",
     r"""    <Compile Include="..\..\src\VoidMemoryControl.App\Views\ProcessSortGlyphs.cs" Link="Presentation\ProcessSortGlyphs.cs" />
    <!-- The real process panel layout, measured off-screen by ProcessPanelLayoutTests (BUG-010). -->
    <Page Include="..\..\src\VoidMemoryControl.App\Views\ProcessPanel.xaml" Link="Presentation\ProcessPanel.xaml" />
    <Compile Include="..\..\src\VoidMemoryControl.App\Views\ProcessPanel.xaml.cs" Link="Presentation\ProcessPanel.xaml.cs" DependentUpon="ProcessPanel.xaml" />
    <Compile Include="..\..\src\VoidMemoryControl.App\Controls\ProcessTrendChart.cs" Link="Presentation\ProcessTrendChart.cs" />
  </ItemGroup>
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
