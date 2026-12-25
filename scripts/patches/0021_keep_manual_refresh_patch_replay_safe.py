"""Patch 0021: align patch 0019 with the final XML comments so it remains replay-safe (no BUG)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TARGET = Path(__file__).with_name("0019_add_manual_ram_refresh.py")
EDITS = [
    (TARGET,
     '    (CORE / "SamplingCadence.cs", "    public bool TryTakeSample() => TryTakeSample(out _);",',
     '    (CORE / "SamplingCadence.cs", "    /// <summary>Each call is one delivered timer pulse. Coalesced/missed ticks are never backfilled. Resume produces one reading on the next pulse.</summary>\\n    public bool TryTakeSample() => TryTakeSample(out _);",'),
    (TARGET,
     "    public bool TryTakeSample() => TryTakeSample(out _);'''),",
     "    /// <summary>Each call is one delivered timer pulse. Coalesced/missed ticks are never backfilled. Resume produces one reading on the next pulse.</summary>\n    public bool TryTakeSample() => TryTakeSample(out _);'''),"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
