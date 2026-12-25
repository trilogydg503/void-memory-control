"""Patch 0036: timelines use the shared HistoryContinuity rule (Phase 2 insights; no BUG).

The segment rule moves unchanged into Core/Memory/HistoryContinuity.cs (new file, Write tool) so
the insight evaluator and both charts agree on what "continuous" means. Behavior is unchanged;
the existing timeline tests guard it. Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "src/VoidMemoryControl.Core/Presentation/MemoryTimeline.cs"

EDITS = [
    (TARGET,
     "    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);\n"
     "    private const double MaximumGapIntervals = 2.5;\n",
     "    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);\n"),
    (TARGET,
     "    // Clock reversals, missing sources, explicit boundaries and gaps over 2.5 configured intervals break the line.\n",
     "    // Missing or inconsistent sources break the line; HistoryContinuity decides time breaks (shared with insights).\n"),
    (TARGET,
     "            var gap = previous.HasValue ? point.Timestamp - previous.Value : TimeSpan.Zero;\n"
     "            var interval = point.SamplingInterval ?? PeriodicSampler.DefaultInterval;\n"
     "            var startsSegment = point.BreakBefore || !previous.HasValue || gap <= TimeSpan.Zero ||\n"
     "                interval <= TimeSpan.Zero || gap.TotalSeconds > interval.TotalSeconds * MaximumGapIntervals;\n",
     "            var startsSegment = HistoryContinuity.StartsSegment(previous, point);\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
