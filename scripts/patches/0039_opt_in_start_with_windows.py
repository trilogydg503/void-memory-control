"""Patch 0039: opt-in Start with Windows (operator request 2026-10-16, go-ahead 2026-11-25; no BUG).

Wires the new IShellIntegration (Core/Shell) and WindowsShellIntegration (Windows/Shell) into
the app: MainViewModel exposes StartupViewModel; App reads the state once after the window is
shown (read-only); MainWindow adds an unchecked-by-default checkbox and status line. The
Startup folder changes only on a checkbox click. Tests link the new view model.
Uses the shared runner from patch 0002 (all anchors validated before any write).
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
VM = ROOT / "src/VoidMemoryControl.App/ViewModels/MainViewModel.cs"
XAML = ROOT / "src/VoidMemoryControl.App/MainWindow.xaml"
APP = ROOT / "src/VoidMemoryControl.App/App.xaml.cs"
TESTS = ROOT / "tests/VoidMemoryControl.Tests/VoidMemoryControl.Tests.csproj"
WINPROJ = ROOT / "src/VoidMemoryControl.Windows/VoidMemoryControl.Windows.csproj"

EDITS = [
    (VM,
     "using VoidMemoryControl.Core.Presentation;\n",
     "using VoidMemoryControl.Core.Presentation;\n"
     "using VoidMemoryControl.Core.Shell;\n"),
    (VM,
     "        Action<TimeSpan>? changeSamplingInterval = null, Func<bool>? refreshMemory = null)\n"
     "    {\n"
     "        Processes = new ProcessTableViewModel(refreshProcesses ?? (() => { }));\n",
     "        Action<TimeSpan>? changeSamplingInterval = null, Func<bool>? refreshMemory = null,\n"
     "        IShellIntegration? shell = null)\n"
     "    {\n"
     "        Processes = new ProcessTableViewModel(refreshProcesses ?? (() => { }));\n"
     "        Startup = new StartupViewModel(shell);\n"),
    (VM,
     "    public MemorySummaryViewModel Summary { get; }\n",
     "    public MemorySummaryViewModel Summary { get; }\n"
     "\n"
     "    /// <summary>Opt-in Start with Windows; off unless the user turns it on.</summary>\n"
     "    public StartupViewModel Startup { get; }\n"),
    (XAML,
     "                           TextWrapping=\"Wrap\" HorizontalAlignment=\"Right\" Margin=\"0,3,0,0\"\n"
     "                           AutomationProperties.LiveSetting=\"Polite\" />\n"
     "            </StackPanel>\n",
     "                           TextWrapping=\"Wrap\" HorizontalAlignment=\"Right\" Margin=\"0,3,0,0\"\n"
     "                           AutomationProperties.LiveSetting=\"Polite\" />\n"
     "                <CheckBox Content=\"Start with _Windows\" HorizontalAlignment=\"Right\" Margin=\"0,8,0,0\"\n"
     "                          Foreground=\"#E6E6F0\" DataContext=\"{Binding Startup}\"\n"
     "                          IsChecked=\"{Binding StartWithWindows, Mode=TwoWay}\" IsEnabled=\"{Binding CanChange}\"\n"
     "                          AutomationProperties.Name=\"Start with Windows\"\n"
     "                          AutomationProperties.HelpText=\"{x:Static presentation:StartupShortcutReadout.Definition}\"\n"
     "                          ToolTipService.ShowOnDisabled=\"True\"\n"
     "                          ToolTip=\"{x:Static presentation:StartupShortcutReadout.Definition}\" />\n"
     "                <TextBlock Text=\"{Binding Startup.Status}\" Foreground=\"#A0A0B8\" FontSize=\"11\" MaxWidth=\"360\"\n"
     "                           AutomationProperties.AutomationId=\"StartupStatus\"\n"
     "                           TextWrapping=\"Wrap\" HorizontalAlignment=\"Right\" Margin=\"0,3,0,0\"\n"
     "                           AutomationProperties.LiveSetting=\"Polite\" />\n"
     "            </StackPanel>\n"),
    (APP,
     "using VoidMemoryControl.Windows.Processes;\n",
     "using VoidMemoryControl.Windows.Processes;\n"
     "using VoidMemoryControl.Windows.Shell;\n"),
    (APP,
     "            refreshMemory: () => _sampler?.RequestRefresh() ?? false);\n",
     "            refreshMemory: () => _sampler?.RequestRefresh() ?? false,\n"
     "            shell: new WindowsShellIntegration());\n"),
    (APP,
     "        window.Show();\n"
     "        sampler.Start();\n",
     "        window.Show();\n"
     "        sampler.Start();\n"
     "        _ = viewModel.Startup.LoadAsync(); // Read-only; failures are shown in the status line.\n"),
    (TESTS,
     "    <Compile Include=\"..\\..\\src\\VoidMemoryControl.App\\ViewModels\\MemorySummaryViewModel.cs\" Link=\"Presentation\\MemorySummaryViewModel.cs\" />\n",
     "    <Compile Include=\"..\\..\\src\\VoidMemoryControl.App\\ViewModels\\MemorySummaryViewModel.cs\" Link=\"Presentation\\MemorySummaryViewModel.cs\" />\n"
     "    <Compile Include=\"..\\..\\src\\VoidMemoryControl.App\\ViewModels\\StartupViewModel.cs\" Link=\"Presentation\\StartupViewModel.cs\" />\n"),
    (WINPROJ,
     "  <!-- Win32 / perf-counter implementations of Core interfaces. Read-only. -->\n",
     "  <!-- Win32 / perf-counter implementations of Core interfaces. Read-only, except Shell/: the opt-in\n"
     "       per-user Startup shortcut, written only when the user turns Start with Windows on or off. -->\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
