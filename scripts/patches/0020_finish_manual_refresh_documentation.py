"""Patch 0020: keep cadence XML documentation on the correct methods (no BUG)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "src/VoidMemoryControl.Core/Memory/SamplingCadence.cs"
EDITS = [
    (TARGET,
     '''    /// <summary>Each call is one delivered timer pulse. Coalesced/missed ticks are never backfilled. Resume produces one reading on the next pulse.</summary>
    /// <summary>Coalesces explicit refresh requests into the next pulse; never samples here.</summary>''',
     '''    /// <summary>Coalesces explicit refresh requests into the next pulse; never samples here.</summary>'''),
    (TARGET, "    public bool TryTakeSample() => TryTakeSample(out _);",
     "    /// <summary>Each call is one delivered timer pulse. Coalesced/missed ticks are never backfilled. Resume produces one reading on the next pulse.</summary>\n    public bool TryTakeSample() => TryTakeSample(out _);"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
