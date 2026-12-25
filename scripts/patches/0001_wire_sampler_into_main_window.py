"""Patch 0001: wire the read-only PeriodicSampler into the main window (no BUG; Phase 1 feature).

Replaces the Phase 0 placeholder window with the overview cards and makes App the
composition root (StartupUri removed, sampler started in OnStartup, disposed in OnExit).
All anchors are validated before any file is written.
"""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / "src" / "VoidMemoryControl.App"

EDITS = []  # (target, old, new)

# --- App.xaml: drop StartupUri; App.OnStartup creates the window. ---
EDITS.append((APP / "App.xaml",
"""             xmlns:local="clr-namespace:VoidMemoryControl.App"
             StartupUri="MainWindow.xaml">
""",
"""             xmlns:local="clr-namespace:VoidMemoryControl.App">
"""))

# --- App.xaml.cs: composition root. ---
EDITS.append((APP / "App.xaml.cs",
"""using System.Windows;

namespace VoidMemoryControl.App;

public partial class App : Application
{
}
""",
"""using System.Windows;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Time;
using VoidMemoryControl.Windows.Memory;

namespace VoidMemoryControl.App;

/// <summary>Composition root: wires the read-only sampler to the main window.</summary>
public partial class App : Application
{
    private PeriodicSampler? _sampler;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var viewModel = new MainViewModel();
        var window = new MainWindow(viewModel);

        // Callbacks arrive on a thread-pool thread. InvokeAsync posts without blocking, so shutdown can't deadlock.
        var sampler = new PeriodicSampler(
            new Win32MemorySampler(SystemClock.Instance),
            PeriodicSampler.DefaultInterval,
            snapshot => Dispatcher.InvokeAsync(() => viewModel.Apply(snapshot)),
            error => Dispatcher.InvokeAsync(() => viewModel.ApplyError(error)));
        _sampler = sampler;

        window.StateChanged += (_, _) => sampler.IsPaused = window.WindowState == WindowState.Minimized;
        window.Show();
        sampler.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _sampler?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
"""))

# --- MainWindow.xaml.cs: take the view model. ---
EDITS.append((APP / "MainWindow.xaml.cs",
"""using System.Windows;

namespace VoidMemoryControl.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }
}
""",
"""using System.Windows;
using VoidMemoryControl.App.ViewModels;

namespace VoidMemoryControl.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
"""))

# --- MainWindow.xaml: overview cards. ---
EDITS.append((APP / "MainWindow.xaml",
"""        Title="Void Memory Control" Height="450" Width="800"
        Background="#0B0B10" Foreground="#E6E6F0">
    <Grid Margin="24">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto" />
            <RowDefinition Height="*" />
        </Grid.RowDefinitions>

        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
            <TextBlock Text="VOID MEMORY CONTROL" FontSize="20" FontWeight="SemiBold" />
            <Border Margin="16,0,0,0" Padding="8,2" CornerRadius="3"
                    BorderBrush="#5A5A72" BorderThickness="1" VerticalAlignment="Center">
                <TextBlock Text="READ-ONLY" FontSize="11" Foreground="#A0A0B8" />
            </Border>
        </StackPanel>

        <TextBlock Grid.Row="1" Margin="0,24,0,0" Foreground="#A0A0B8" TextWrapping="Wrap"
                   Text="Phase 0 scaffold. No memory metrics are sampled yet." />
    </Grid>
</Window>
""",
"""        Title="Void Memory Control" Height="520" Width="820" MinHeight="420" MinWidth="560"
        Background="#0B0B10" Foreground="#E6E6F0">
    <Window.Resources>
        <Style x:Key="Card" TargetType="Border">
            <Setter Property="Background" Value="#14141C" />
            <Setter Property="BorderBrush" Value="#2A2A3A" />
            <Setter Property="BorderThickness" Value="1" />
            <Setter Property="CornerRadius" Value="6" />
            <Setter Property="Padding" Value="16,12" />
            <Setter Property="Margin" Value="0,0,12,12" />
        </Style>
        <Style x:Key="CardLabel" TargetType="TextBlock">
            <Setter Property="Foreground" Value="#A0A0B8" />
            <Setter Property="FontSize" Value="12" />
        </Style>
        <Style x:Key="CardValue" TargetType="TextBlock">
            <Setter Property="FontSize" Value="24" />
            <Setter Property="FontWeight" Value="SemiBold" />
            <Setter Property="Margin" Value="0,4,0,0" />
        </Style>
    </Window.Resources>

    <Grid Margin="24">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto" />
            <RowDefinition Height="Auto" />
            <RowDefinition Height="*" />
        </Grid.RowDefinitions>

        <DockPanel>
            <TextBlock DockPanel.Dock="Right" VerticalAlignment="Center" Foreground="#A0A0B8" FontSize="12">
                <Run Text="Last sample: " /><Run Text="{Binding Readout.LastSample, Mode=OneWay}" />
            </TextBlock>
            <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
                <TextBlock Text="VOID MEMORY CONTROL" FontSize="20" FontWeight="SemiBold" />
                <Border Margin="16,0,0,0" Padding="8,2" CornerRadius="3"
                        BorderBrush="#5A5A72" BorderThickness="1" VerticalAlignment="Center">
                    <TextBlock Text="READ-ONLY" FontSize="11" Foreground="#A0A0B8" />
                </Border>
            </StackPanel>
        </DockPanel>

        <UniformGrid Grid.Row="1" Columns="3" Margin="0,24,-12,0">
            <Border Style="{StaticResource Card}"
                    ToolTip="Physical RAM usable by Windows (excludes hardware-reserved). Source: GlobalMemoryStatusEx, ullTotalPhys.">
                <StackPanel>
                    <TextBlock Style="{StaticResource CardLabel}" Text="TOTAL PHYSICAL" />
                    <TextBlock Style="{StaticResource CardValue}" Text="{Binding Readout.Total}" />
                </StackPanel>
            </Border>
            <Border Style="{StaticResource Card}"
                    ToolTip="Total minus available. Derived from GlobalMemoryStatusEx. May differ slightly from Task Manager's definition.">
                <StackPanel>
                    <TextBlock Style="{StaticResource CardLabel}" Text="IN USE" />
                    <TextBlock Style="{StaticResource CardValue}" Text="{Binding Readout.InUse}" />
                </StackPanel>
            </Border>
            <Border Style="{StaticResource Card}"
                    ToolTip="Free + zeroed + standby (cache). Windows hands standby back instantly when needed. Source: GlobalMemoryStatusEx, ullAvailPhys.">
                <StackPanel>
                    <TextBlock Style="{StaticResource CardLabel}" Text="AVAILABLE" />
                    <TextBlock Style="{StaticResource CardValue}" Text="{Binding Readout.Available}" />
                </StackPanel>
            </Border>
            <Border Style="{StaticResource Card}"
                    ToolTip="Approximate load as reported by Windows, not recomputed. Source: GlobalMemoryStatusEx, dwMemoryLoad.">
                <StackPanel>
                    <TextBlock Style="{StaticResource CardLabel}" Text="MEMORY LOAD (OS-REPORTED)" />
                    <TextBlock Style="{StaticResource CardValue}" Text="{Binding Readout.Load}" />
                </StackPanel>
            </Border>
            <Border Style="{StaticResource Card}"
                    ToolTip="Memory Windows has promised to back with RAM or the pagefile. Not the same as physical use. Source: GetPerformanceInfo, CommitTotal x PageSize.">
                <StackPanel>
                    <TextBlock Style="{StaticResource CardLabel}" Text="COMMIT USED" />
                    <TextBlock Style="{StaticResource CardValue}" Text="{Binding Readout.CommitUsed}" />
                </StackPanel>
            </Border>
            <Border Style="{StaticResource Card}"
                    ToolTip="Current commit limit (RAM + pagefiles). Can grow if the pagefile expands. Source: GetPerformanceInfo, CommitLimit x PageSize.">
                <StackPanel>
                    <TextBlock Style="{StaticResource CardLabel}" Text="COMMIT LIMIT" />
                    <TextBlock Style="{StaticResource CardValue}" Text="{Binding Readout.CommitLimit}" />
                </StackPanel>
            </Border>
        </UniformGrid>

        <StackPanel Grid.Row="2" Margin="0,12,0,0">
            <TextBlock Text="{Binding Readout.Status}" Foreground="#E0A040" TextWrapping="Wrap" />
            <TextBlock Margin="0,8,0,0" Foreground="#7A7A92" FontSize="12" TextWrapping="Wrap"
                       Text="Available includes standby memory, which Windows uses as cache and gives back instantly when needed. High usage is not a problem by itself. Values refresh every second and pause while the window is minimized. Units are IEC (1 GiB = 1024 MiB)." />
        </StackPanel>
    </Grid>
</Window>
"""))


def load(target: Path):
    data = target.read_bytes()
    bom = data.startswith(b"\xef\xbb\xbf")
    text = data.decode("utf-8-sig")
    nl = "\r\n" if "\r\n" in text else "\n"
    return bom, text, nl


def main() -> int:
    planned = []
    for target, old_raw, new_raw in EDITS:
        rel = target.relative_to(ROOT)
        if not target.exists():
            print(f"ABORT: missing {rel}. Nothing written.")
            return 2
        bom, text, nl = load(target)
        old = old_raw.replace("\r\n", "\n").replace("\n", nl)
        new = new_raw.replace("\r\n", "\n").replace("\n", nl)

        if new not in old and new in text:
            print(f"SKIP: already applied to {rel}")
            continue

        hits = text.count(old)
        if hits != 1:
            print(f"ABORT: anchor in {rel} matched {hits} times (need exactly 1). Nothing written.")
            return 1
        planned.append((target, bom, text.replace(old, new, 1)))

    for target, bom, out_text in planned:
        out = out_text.encode("utf-8")
        if bom:
            out = b"\xef\xbb\xbf" + out
        target.write_bytes(out)
        print(f"PATCHED: {target.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
