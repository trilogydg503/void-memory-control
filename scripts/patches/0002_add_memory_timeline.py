"""Patch 0002: connect bounded history to the read-only timeline (Phase 1 feature; no BUG).

Validate all exact anchors before writing, preserve BOM and line endings, and skip on re-run.
"""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / "src" / "VoidMemoryControl.App"

EDITS = [
    (APP / "ViewModels" / "MainViewModel.cs",
     '    private MemoryReadout _readout = MemoryReadout.Waiting;',
     '    private MemoryReadout _readout = MemoryReadout.Waiting;\n'
     '    private readonly MemoryHistory _history = new();\n'
     '    public IReadOnlyList<MemoryHistoryPoint> HistoryPoints { get; private set; } = [];'),
    (APP / "ViewModels" / "MainViewModel.cs",
     '    public void Apply(MemorySnapshot snapshot) => Readout = MemoryReadout.From(snapshot);',
     '''    public void Apply(MemorySnapshot snapshot)
    {
        Readout = MemoryReadout.From(snapshot);
        _history.Add(snapshot);
        HistoryPoints = _history.GetPoints();
        OnPropertyChanged(nameof(HistoryPoints));
    }'''),
    (APP / "MainWindow.xaml",
     '        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"',
     '        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"\n'
     '        xmlns:controls="clr-namespace:VoidMemoryControl.App.Controls"'),
    (APP / "MainWindow.xaml",
     'Height="520" Width="820" MinHeight="420"',
     'Height="660" Width="820" MinHeight="600"'),
    (APP / "MainWindow.xaml",
     '        <StackPanel Grid.Row="2" Margin="0,12,0,0">',
     '''        <StackPanel Grid.Row="2" Margin="0,12,0,0">
            <Border Background="#14141C" BorderBrush="#2A2A3A" BorderThickness="1"
                    CornerRadius="6" Padding="12" Margin="0,0,0,12">
                <StackPanel>
                    <DockPanel Margin="0,0,0,8">
                        <TextBlock DockPanel.Dock="Right" Text="0–100% of physical RAM"
                                   Foreground="#A0A0B8" FontSize="12" />
                        <TextBlock Text="IN USE · LAST 5 MINUTES" Foreground="#E6E6F0" FontSize="12" />
                    </DockPanel>
                    <controls:MemorySparkline Height="96" Points="{Binding HistoryPoints}"
                        AutomationProperties.Name="Physical RAM in use history. Current value is shown in the In use card."
                        ToolTip="Total minus available, from GlobalMemoryStatusEx. Fixed scale: 0% at bottom, 100% at top. At most 300 samples; gaps mark unavailable readings or pauses. The newest sample anchors the right edge. No interpolation across gaps." />
                    <DockPanel Margin="0,4,0,0">
                        <TextBlock DockPanel.Dock="Right" Text="Latest sample" Foreground="#A0A0B8" FontSize="11" />
                        <TextBlock Text="5 minutes earlier" Foreground="#A0A0B8" FontSize="11" />
                    </DockPanel>
                </StackPanel>
            </Border>'''),
]


def main():
    pending = []
    for target, old, new in EDITS:
        data = target.read_bytes()
        text = data.decode("utf-8-sig")
        nl = "\r\n" if "\r\n" in text else "\n"
        old, new = (s.replace("\r\n", "\n").replace("\n", nl) for s in (old, new))
        # Stage transformations in memory, since this change has several anchors per file.
        existing = next((p for p in pending if p[0] == target), None)
        if existing:
            text = existing[1]
        if text.count(new) == 1 and (new not in old or text.count(old) == 0):
            print(f"SKIP: {target.relative_to(ROOT)} anchor already applied")
            continue
        if text.count(old) != 1:
            print(f"ABORT: {target.relative_to(ROOT)} anchor matched {text.count(old)} times; nothing written")
            return 1
        out = text.replace(old, new, 1)
        if existing:
            pending.remove(existing)
        pending.append((target, out, data.startswith(b"\xef\xbb\xbf")))

    for target, text, bom in pending:
        target.write_bytes((b"\xef\xbb\xbf" if bom else b"") + text.encode("utf-8"))
        print(f"PATCHED: {target.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
