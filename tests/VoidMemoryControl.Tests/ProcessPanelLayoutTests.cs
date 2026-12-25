using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.App.Views;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Tests;

/// <summary>
/// BUG-010: the selected-process details (with the trend chart) must never squeeze the process
/// table down to its header. Real ProcessPanel XAML, measured off-screen on a dedicated STA thread.
/// </summary>
[TestClass]
[DoNotParallelize] // WPF's shared XAML cache is not safe for parallel first loads (BUG-011).
public sealed class ProcessPanelLayoutTests
{
    private const double Width = 760;
    private const double GridMinimum = 120; // header plus about three rows at the default font
    private static readonly DateTimeOffset At = new(2026, 11, 25, 9, 30, 0, TimeSpan.Zero);

    [TestMethod]
    public void ShortPanel_SelectedTrendKeepsProcessRowsVisible() => RunOnSta(() =>
    {
        // About the height the operator's maximized window gave the panel with an insight shown.
        var (panel, model) = Host(height: 520);
        Select(model);
        Layout(panel, 520);

        var grid = Grid(panel);
        Assert.IsGreaterThanOrEqualTo(GridMinimum, grid.ActualHeight, $"Process table height {grid.ActualHeight:F0}");
        var details = Details(panel);
        Assert.IsGreaterThan(0, details.ActualHeight, "Details stay visible and scroll instead.");
        Assert.IsGreaterThan(0, details.ScrollableHeight, "The squeezed details scroll rather than push the table out.");
    });

    [TestMethod]
    public void ShortPanel_SelectionDoesNotShrinkTableBelowMinimum() => RunOnSta(() =>
    {
        var (panel, model) = Host(height: 480);
        var before = Grid(panel).ActualHeight;
        Select(model);
        Layout(panel, 480);

        Assert.IsGreaterThanOrEqualTo(Math.Min(before, GridMinimum), Grid(panel).ActualHeight);
    });

    [TestMethod]
    public void TallPanel_DetailsHugTheirContent() => RunOnSta(() =>
    {
        var (panel, model) = Host(height: 1000);
        var unselectedDetails = Details(panel).ActualHeight;
        var unselectedGrid = Grid(panel).ActualHeight;
        // A plain 2* share of a 1000 DIP panel would be about 300 DIP; hugging means no slack.
        Assert.AreEqual(Content(panel).ActualHeight, unselectedDetails, 0.5, "Unselected details take only their content's height.");

        Select(model);
        Layout(panel, 1000);
        var details = Details(panel);
        Assert.AreEqual(0, details.ScrollableHeight, 0.5, "A tall panel shows the whole trend without scrolling.");
        Assert.AreEqual(Content(panel).ActualHeight, details.ActualHeight, 0.5, "Selected details take only their content's height.");
        Assert.IsGreaterThan(unselectedDetails, details.ActualHeight);
        Assert.IsGreaterThanOrEqualTo(unselectedGrid - (details.ActualHeight - unselectedDetails) - 1, Grid(panel).ActualHeight);
    });

    private static (ProcessPanel Panel, ProcessTableViewModel Model) Host(double height)
    {
        var model = new ProcessTableViewModel(() => { });
        model.Apply(new ProcessRefreshUpdate(Snapshot(0, 100), false));
        var panel = new ProcessPanel { DataContext = model };
        Layout(panel, height);
        return (panel, model);
    }

    private static void Select(ProcessTableViewModel model)
    {
        model.SelectedRow = model.Rows.First();
        model.Apply(new ProcessRefreshUpdate(Snapshot(5, 104), false));
        Assert.IsTrue(model.SelectedTrend.IsShown, "Two readings show the trend.");
    }

    private static void Layout(FrameworkElement panel, double height)
    {
        panel.Measure(new Size(Width, height));
        panel.Arrange(new Rect(0, 0, Width, height));
        panel.UpdateLayout();
        // Let size-driven adjustments run, then lay out again.
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        panel.UpdateLayout();
    }

    private static DataGrid Grid(FrameworkElement panel) => (DataGrid)panel.FindName("ProcessGrid");

    private static ScrollViewer Details(FrameworkElement panel) => (ScrollViewer)panel.FindName("DetailsScroller");

    private static FrameworkElement Content(FrameworkElement panel) => (FrameworkElement)panel.FindName("DetailsContent");

    private static ProcessInventorySnapshot Snapshot(int second, ulong privateMiB) => new(At.AddSeconds(second),
        Enumerable.Range(1, 40).Select(i => new ProcessReading((uint)(i * 4), $"app-{i}.exe",
            (ulong)i * 1024 * 1024 * 8, (i == 1 ? privateMiB : (ulong)i) * 1024 * 1024, At, null, [])).ToArray(), []);

    private static void RunOnSta(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { body(); }
            catch (Exception error) { failure = error; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(20))) Assert.Fail("The STA test thread did not finish.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
