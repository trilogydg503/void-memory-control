"""Patch 0029: publish both chart names and roles through a WPF peer (BUG-006)."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
CONTROL = ROOT / "src/VoidMemoryControl.App/Controls/MemorySparkline.cs"

EDITS = [
    (CONTROL,
     "using System.Windows;\nusing System.Windows.Media;",
     "using System.Windows;\nusing System.Windows.Automation.Peers;\nusing System.Windows.Media;"),
    (CONTROL,
     """    private static Pen CreatePen(Color color, double thickness)
""",
     """    protected override AutomationPeer OnCreateAutomationPeer() => new SparklineAutomationPeer(this);

    private sealed class SparklineAutomationPeer(MemorySparkline owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetClassNameCore() => nameof(MemorySparkline);
    }

    private static Pen CreatePen(Color color, double thickness)
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
