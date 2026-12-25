using System.Windows.Controls;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Presentation;

namespace VoidMemoryControl.App.Views;

public partial class ProcessPanel : UserControl
{
    public ProcessPanel()
    {
        InitializeComponent();
        // Replacing Rows clears DataGrid header arrows; restore them from the view model (BUG-007).
        // The subscription lasts as long as this panel's grid.
        _ = ProcessSortGlyphs.Track(ProcessGrid,
            () => DataContext is ProcessTableViewModel model ? (model.SortColumn, model.SortDescending) : null);
        DetailsContent.SizeChanged += (_, _) => FitDetailsRow();
    }

    // The details row is a 2* share of the leftover height, but never taller than its content
    // (capped by the scroller), so a tall panel gives the table the rest and a short panel
    // scrolls the details instead of squeezing the table to its header (BUG-010).
    private void FitDetailsRow()
    {
        var chrome = DetailsBorder.BorderThickness.Top + DetailsBorder.BorderThickness.Bottom +
                     DetailsBorder.Padding.Top + DetailsBorder.Padding.Bottom;
        var height = Math.Min(DetailsContent.ActualHeight, DetailsScroller.MaxHeight) + chrome;
        if (!height.Equals(DetailsRow.MaxHeight)) DetailsRow.MaxHeight = height;
    }

    private void OnSorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not ProcessTableViewModel model ||
            !Enum.TryParse<ProcessSortColumn>(e.Column.SortMemberPath, out var column)) return;

        model.ToggleSort(column);
        ProcessSortGlyphs.Apply(ProcessGrid, model.SortColumn, model.SortDescending);
    }
}
