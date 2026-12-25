"""Patch 0003: use collection assertions and show unexpected sampling failures as timeline gaps.

Phase 1 feature follow-up; no BUG. Reuses the validated, encoding-preserving patch runner.
"""
import runpy
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
TESTS = ROOT / "tests" / "VoidMemoryControl.Tests"
APP = ROOT / "src" / "VoidMemoryControl.App"
runner["main"].__globals__["EDITS"] = [
    (TESTS / "MemoryHistoryTests.cs", 'Assert.AreEqual(0, history.GetPoints().Length);',
     'Assert.IsEmpty(history.GetPoints());'),
    (TESTS / "MemoryHistoryTests.cs", 'Assert.AreEqual(history.Capacity, points.Length);',
     'Assert.HasCount(history.Capacity, points);'),
    (TESTS / "MemoryTimelineTests.cs", 'Assert.AreEqual(0, MemoryTimeline.Project([]).Length);',
     'Assert.IsEmpty(MemoryTimeline.Project([]));'),
    (TESTS / "MemoryTimelineTests.cs", 'Assert.AreEqual(5, vertices.Length);',
     'Assert.HasCount(5, vertices);'),
    (TESTS / "MemoryTimelineTests.cs", 'Assert.AreEqual(1, vertices.Length);',
     'Assert.HasCount(1, vertices);'),
    (APP / "App.xaml.cs", 'viewModel.ApplyError(error)',
     'viewModel.ApplyError(error, SystemClock.Instance.UtcNow)'),
    (APP / "ViewModels" / "MainViewModel.cs",
     '''    public void ApplyError(Exception error) =>
        Readout = Readout with { Status = $"Sampling error ({error.GetType().Name}): {error.Message}" };''',
     '''    public void ApplyError(Exception error, DateTimeOffset timestamp) =>
        Apply(new MemorySnapshot(timestamp, null, null,
            [$"Sampling error ({error.GetType().Name}): {error.Message}"]));'''),
    (TESTS / "VoidMemoryControl.Tests.csproj",
     '    <Using Include="Microsoft.VisualStudio.TestTools.UnitTesting" />',
     '''    <Using Include="Microsoft.VisualStudio.TestTools.UnitTesting" />
    <!-- Exercise the UI-independent view model without loading the WPF application. -->
    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\ViewModels\\MainViewModel.cs" Link="Presentation\\MainViewModel.cs" />'''),
]

if __name__ == "__main__":
    raise SystemExit(runner["main"]())
