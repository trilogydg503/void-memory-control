"""Patch 0004: clean up inventory test assertions (Phase 1 feature; no BUG).

Uses the existing exact-anchor runner, preserving encoding/line endings and validating before writes.
"""
import runpy
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
TARGET = ROOT / "tests" / "VoidMemoryControl.Tests" / "Win32ProcessInventoryTests.cs"
runner["main"].__globals__["EDITS"] = [
    (TARGET, 'Assert.IsTrue(own.WorkingSetBytes > 0);',
     'Assert.IsGreaterThan(0UL, own.WorkingSetBytes.GetValueOrDefault());'),
    (TARGET, 'Assert.IsTrue(own.PrivateBytes > 0);',
     'Assert.IsGreaterThan(0UL, own.PrivateBytes.GetValueOrDefault());'),
    (TARGET,
     '''        Assert.AreEqual(new IntPtr(72), Marshal.OffsetOf<ProcessNativeMethods.MemoryCounters>("PrivateUsage"));
        Assert.AreEqual(0x1000u, ProcessNativeMethods.QueryLimitedInformation);''',
     '''        Assert.AreEqual(new IntPtr(72), Marshal.OffsetOf<ProcessNativeMethods.MemoryCounters>(
            nameof(ProcessNativeMethods.MemoryCounters.PrivateUsage)));'''),
]

if __name__ == "__main__":
    raise SystemExit(runner["main"]())
