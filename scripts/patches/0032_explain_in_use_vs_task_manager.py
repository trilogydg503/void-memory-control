"""Patch 0032: state how VMC In use and Total relate to Task Manager (Phase 1 feature; no BUG).

Operator confirmed the Task Manager side-by-side on 2026-11-23 (docs/audits/2026-11-23-task-manager-comparison.md).
In use = total - available includes the modified page list, which Task Manager shows separately;
VMC Total is usable RAM, below Task Manager's installed total by hardware-reserved memory.
One Core constant feeds the In use tooltip and the Copy summary. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
READOUT = ROOT / "src/VoidMemoryControl.Core/Presentation/MemoryReadout.cs"
SUMMARY = ROOT / "src/VoidMemoryControl.Core/Presentation/MemorySummary.cs"
WINDOW = ROOT / "src/VoidMemoryControl.App/MainWindow.xaml"
TESTS = ROOT / "tests/VoidMemoryControl.Tests/MemorySummaryTests.cs"

EDITS = [
    (READOUT,
     """    public CommitCapacityReadout CommitCapacity { get; init; } = CommitCapacityReadout.Waiting;
""",
     """    /// <summary>Checked against Task Manager on 2026-11-23; shared by the In use tooltip and Copy summary.</summary>
    public const string InUseDefinition =
        "In use = total minus available, from GlobalMemoryStatusEx. " +
        "It includes modified pages (changed data waiting to be written to disk before reuse). " +
        "Task Manager shows modified memory separately, so its In use is lower by that amount.";

    public CommitCapacityReadout CommitCapacity { get; init; } = CommitCapacityReadout.Waiting;
"""),
    (SUMMARY,
     """            "In use is derived and may differ from Task Manager's definition.",
""",
     """            MemoryReadout.InUseDefinition,
"""),
    (WINDOW,
     """ToolTip="Physical RAM usable by Windows (excludes hardware-reserved). Source: GlobalMemoryStatusEx, ullTotalPhys.">""",
     """ToolTip="Physical RAM usable by Windows. Source: GlobalMemoryStatusEx, ullTotalPhys. Excludes hardware-reserved memory, so it is lower than the installed total in Task Manager's top right.">"""),
    (WINDOW,
     """ToolTip="Total minus available. Derived from GlobalMemoryStatusEx. May differ slightly from Task Manager's definition.">""",
     """ToolTip="{x:Static presentation:MemoryReadout.InUseDefinition}">"""),
    (TESTS,
     """        StringAssert.Contains(text, "High RAM usage alone");
    }
""",
     """        StringAssert.Contains(text, "High RAM usage alone");
        StringAssert.Contains(text, MemoryReadout.InUseDefinition);
        Assert.IsFalse(text.Contains("may differ from Task Manager", StringComparison.Ordinal));
    }

    [TestMethod]
    public void InUseDefinition_NamesFormulaSourceAndModifiedPageDifference()
    {
        StringAssert.Contains(MemoryReadout.InUseDefinition, "total minus available");
        StringAssert.Contains(MemoryReadout.InUseDefinition, "GlobalMemoryStatusEx");
        StringAssert.Contains(MemoryReadout.InUseDefinition, "modified pages");
        StringAssert.Contains(MemoryReadout.InUseDefinition, "Task Manager");
    }
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
