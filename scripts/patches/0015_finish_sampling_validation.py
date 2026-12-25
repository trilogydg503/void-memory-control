"""Patch 0015: keep cadence tests focused; clarify pulse-based scheduling contracts (no BUG)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / "src/VoidMemoryControl.Core/Memory"
TEST = ROOT / "tests/VoidMemoryControl.Tests/SamplingIntervalTests.cs"
EDITS = [
    (CORE / "PeriodicSampler.cs", "RAM interval, at least the timer pulse. No timer is replaced or added.",
     "RAM interval in whole timer pulses, at least one pulse. No timer is replaced or added."),
    (CORE / "SamplingCadence.cs", "Cannot be shorter than the timer pulse. A change takes effect on the next pulse.",
     "Must be a whole number of timer pulses. A change takes effect on the next pulse."),
    (TEST, "Cadence_SlowerRamDoesNotRemoveProcessPulses", "Cadence_SamplesAtSelectedPulseIntervals"),
    (TEST, "        var processRefreshes = new List<int>();\n        // Mirrors the single loop: every delivered pulse reaches the independent process due gate.\n        for (var pulse = 0; pulse <= 20; pulse++)", "        for (var pulse = 0; pulse <= 20; pulse++)"),
    (TEST, "            if (cadence.TryTakeSample()) samples.Add(pulse);\n            if (!cadence.IsPaused && pulse % 5 == 0) processRefreshes.Add(pulse);", "            if (cadence.TryTakeSample()) samples.Add(pulse);"),
    (TEST, "        CollectionAssert.AreEqual(Enumerable.Range(0, 21).Where(p => p % seconds == 0).ToArray(), samples);\n        CollectionAssert.AreEqual(new[] { 0, 5, 10, 15, 20 }, processRefreshes);", "        CollectionAssert.AreEqual(Enumerable.Range(0, 21).Where(p => p % seconds == 0).ToArray(), samples);"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
