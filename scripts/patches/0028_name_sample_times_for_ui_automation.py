"""Patch 0028: give live system and process readouts stable UI Automation IDs."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
EDITS = [
    (ROOT / "src/VoidMemoryControl.App/MainWindow.xaml",
     """                    <TextBlock VerticalAlignment="Center" Foreground="#A0A0B8" FontSize="12">
                        <Run Text="Last sample: " /><Run Text="{Binding Readout.LastSample, Mode=OneWay}" />
                    </TextBlock>
""",
     """                    <TextBlock VerticalAlignment="Center" Foreground="#A0A0B8" FontSize="12"
                               AutomationProperties.AutomationId="MemorySampleTime">
                        <Run Text="Last sample: " /><Run Text="{Binding Readout.LastSample, Mode=OneWay}" />
                    </TextBlock>
"""),
    (ROOT / "src/VoidMemoryControl.App/Views/ProcessPanel.xaml",
     """                <TextBlock Text="{Binding Summary}" Foreground="#A0A0B8" FontSize="12" Margin="0,6,0,0" TextWrapping="Wrap" />
""",
     """                <TextBlock Text="{Binding Summary}" Foreground="#A0A0B8" FontSize="12" Margin="0,6,0,0"
                           TextWrapping="Wrap" AutomationProperties.AutomationId="ProcessInventorySummary" />
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
