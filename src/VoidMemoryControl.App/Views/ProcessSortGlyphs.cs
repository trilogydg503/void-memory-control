using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Controls;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.App.Views;

/// <summary>
/// Keeps the DataGrid header arrow on the view model's sort column (BUG-007). WPF DataGrid clears every
/// column's SortDirection whenever ItemsSource is replaced, and the process table replaces its rows on each
/// refresh, filter change and sort. The view model remains the only source of row order; this only draws it.
/// </summary>
public static class ProcessSortGlyphs
{
    /// <summary>Marks the column whose SortMemberPath names <paramref name="column"/> and clears the others.</summary>
    public static void Apply(DataGrid grid, ProcessSortColumn column, bool descending)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var path = column.ToString();
        foreach (var header in grid.Columns)
        {
            header.SortDirection = header.SortMemberPath == path
                ? descending ? ListSortDirection.Descending : ListSortDirection.Ascending
                : null;
        }
    }

    /// <summary>
    /// Re-applies the current sort whenever the grid's item collection resets, which follows every
    /// ItemsSource replacement (after DataGrid has cleared the arrows). The subscription is held by this
    /// grid only; no process-wide property-descriptor table is used. A null sort leaves headers unchanged.
    /// </summary>
    public static IDisposable Track(DataGrid grid, Func<(ProcessSortColumn Column, bool Descending)?> currentSort)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(currentSort);
        INotifyCollectionChanged items = grid.Items;
        NotifyCollectionChangedEventHandler handler = (_, change) =>
        {
            if (change.Action == NotifyCollectionChangedAction.Reset && currentSort() is { } sort)
                Apply(grid, sort.Column, sort.Descending);
        };
        items.CollectionChanged += handler;
        return new Subscription(() => items.CollectionChanged -= handler);
    }

    private sealed class Subscription(Action remove) : IDisposable
    {
        private Action? _remove = remove;

        public void Dispose() => Interlocked.Exchange(ref _remove, null)?.Invoke();
    }
}
