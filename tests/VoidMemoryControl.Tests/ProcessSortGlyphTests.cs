using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.App.Views;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Tests;

/// <summary>Nonvisual WPF DataGrid on a dedicated STA thread (BUG-007). No window is shown.</summary>
[TestClass]
[DoNotParallelize] // WPF's shared XAML cache is not safe for parallel first loads (BUG-011).
public sealed class ProcessSortGlyphTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 23, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void DataGrid_ClearsHeaderArrowWhenRowsAreReplaced() => RunOnSta(() =>
    {
        // Root cause of BUG-007: without tracking, any row replacement removes the arrow.
        var grid = CreateGrid();
        grid.ItemsSource = new object[] { 1 };
        ProcessSortGlyphs.Apply(grid, ProcessSortColumn.WorkingSet, descending: true);

        grid.ItemsSource = new object[] { 2 };

        Assert.IsTrue(grid.Columns.All(column => column.SortDirection is null));
    });

    [TestMethod]
    public void Apply_MarksOnlyTheSortedColumn() => RunOnSta(() =>
    {
        var grid = CreateGrid();

        ProcessSortGlyphs.Apply(grid, ProcessSortColumn.CreationTime, descending: false);

        AssertArrow(grid, nameof(ProcessSortColumn.CreationTime), ListSortDirection.Ascending);
    });

    [TestMethod]
    public void Track_RestoresArrowAfterEachReplacementAndFollowsSortChanges() => RunOnSta(() =>
    {
        var grid = CreateGrid();
        (ProcessSortColumn, bool)? sort = (ProcessSortColumn.WorkingSet, true);
        using var tracking = ProcessSortGlyphs.Track(grid, () => sort);

        grid.ItemsSource = new object[] { 1 };
        grid.ItemsSource = new object[] { 2 };
        AssertArrow(grid, nameof(ProcessSortColumn.WorkingSet), ListSortDirection.Descending);

        sort = (ProcessSortColumn.ExecutableName, false);
        grid.ItemsSource = new object[] { 3 };
        AssertArrow(grid, nameof(ProcessSortColumn.ExecutableName), ListSortDirection.Ascending);
    });

    [TestMethod]
    public void Track_StopsAfterDispose() => RunOnSta(() =>
    {
        var grid = CreateGrid();
        var tracking = ProcessSortGlyphs.Track(grid, () => (ProcessSortColumn.WorkingSet, true));
        grid.ItemsSource = new object[] { 1 };
        tracking.Dispose();
        tracking.Dispose();

        grid.ItemsSource = new object[] { 2 };

        Assert.IsTrue(grid.Columns.All(column => column.SortDirection is null));
    });

    [TestMethod]
    public void BoundViewModel_KeepsArrowAcrossRefreshFilterAndSort() => RunOnSta(() =>
    {
        var model = new ProcessTableViewModel(() => { });
        var grid = CreateGrid();
        grid.DataContext = model;
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(ProcessTableViewModel.Rows)));
        using var tracking = ProcessSortGlyphs.Track(grid, () => (model.SortColumn, model.SortDescending));

        model.Apply(new ProcessRefreshUpdate(Snapshot(), false));
        model.Apply(new ProcessRefreshUpdate(Snapshot(), false));
        AssertArrow(grid, nameof(ProcessSortColumn.WorkingSet), ListSortDirection.Descending);

        model.Filter = "app";
        AssertArrow(grid, nameof(ProcessSortColumn.WorkingSet), ListSortDirection.Descending);

        model.ToggleSort(ProcessSortColumn.ProcessId);
        model.Apply(new ProcessRefreshUpdate(Snapshot(), false));
        AssertArrow(grid, nameof(ProcessSortColumn.ProcessId), ListSortDirection.Ascending);
    });

    private static ProcessInventorySnapshot Snapshot() => new(At,
        [
            new ProcessReading(10, "app-a.exe", 1024, 2048, At, null, []),
            new ProcessReading(20, "app-b.exe", 4096, 1024, At, null, []),
        ], []);

    private static DataGrid CreateGrid()
    {
        var grid = new DataGrid { AutoGenerateColumns = false };
        foreach (var column in Enum.GetNames<ProcessSortColumn>())
        {
            grid.Columns.Add(new DataGridTextColumn { SortMemberPath = column });
        }

        return grid;
    }

    private static void AssertArrow(DataGrid grid, string sortMemberPath, ListSortDirection direction)
    {
        foreach (var column in grid.Columns)
        {
            var expected = column.SortMemberPath == sortMemberPath ? direction : (ListSortDirection?)null;
            Assert.AreEqual(expected, column.SortDirection, $"Column {column.SortMemberPath}");
        }
    }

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
        if (!thread.Join(TimeSpan.FromSeconds(10))) Assert.Fail("The STA test thread did not finish.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
