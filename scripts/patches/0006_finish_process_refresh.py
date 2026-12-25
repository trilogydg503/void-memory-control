"""Patch 0006: finish refresh lifecycle validation and compact timeline labels (Phase 1; no BUG).

Exact anchors are validated before writes; reruns skip, BOM/newlines are preserved.
"""
import runpy
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
SERVICE = ROOT / "src" / "VoidMemoryControl.Core" / "Processes" / "ProcessRefreshService.cs"
DISPATCH = ROOT / "src" / "VoidMemoryControl.Core" / "Threading" / "LatestValueDispatcher.cs"
WINDOW = ROOT / "src" / "VoidMemoryControl.App" / "MainWindow.xaml"
runner["main"].__globals__["EDITS"] = [
    (SERVICE, '        _inventory = inventory;\n        _clock = clock;\n        _publish = publish;',
     '''        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(publish);
        _inventory = inventory;
        _clock = clock;
        _publish = publish;'''),
    (SERVICE, '''            _publish(new ProcessRefreshUpdate(_latest, true));
            _active = Task.Run(() => Capture(cancellation));''',
     '''            try
            {
                _publish(new ProcessRefreshUpdate(_latest, true));
                _active = Task.Run(() => Capture(cancellation));
            }
            catch
            {
                _capture = null;
                _lastStarted = null;
                cancellation.Dispose();
                throw;
            }'''),
    (SERVICE, '            _paused = paused;\n            if (paused)',
     '            if (_paused == paused) return;\n            _paused = paused;\n            if (paused)'),
    (DISPATCH, '    private readonly object _gate = new();',
     '''    private readonly Action<Action> _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
    private readonly Action<T> _consume = consume ?? throw new ArgumentNullException(nameof(consume));
    private readonly object _gate = new();'''),
    (DISPATCH, '            schedule(Deliver);', '            _schedule(Deliver);'),
    (DISPATCH, '        consume(value);', '        _consume(value);'),
    (WINDOW, '''                    <DockPanel Margin="0,0,0,8">
                        <TextBlock DockPanel.Dock="Right" Text="0–100% of physical RAM"
                                   Foreground="#A0A0B8" FontSize="12" />
                        <TextBlock Text="IN USE · LAST 5 MINUTES" Foreground="#E6E6F0" FontSize="12" />
                    </DockPanel>''',
     '''                    <StackPanel Margin="0,0,0,8">
                        <TextBlock Text="IN USE · LAST 5 MINUTES" Foreground="#E6E6F0" FontSize="12" />
                        <TextBlock Text="0–100% of physical RAM" Foreground="#A0A0B8" FontSize="12" Margin="0,4,0,0" />
                    </StackPanel>'''),
]

if __name__ == "__main__":
    raise SystemExit(runner["main"]())
