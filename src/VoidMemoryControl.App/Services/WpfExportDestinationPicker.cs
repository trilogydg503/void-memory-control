using System.IO;
using System.Windows;
using Microsoft.Win32;
using VoidMemoryControl.Core.Export;

namespace VoidMemoryControl.App.Services;

/// <summary>
/// The standard Windows Save dialog (WPF). The user picks folder, name and CSV or JSON; Windows asks
/// before replacing an existing file. A typed .csv or .json extension decides the format, otherwise
/// the selected filter does. Nothing is remembered by VMC.
/// </summary>
public sealed class WpfExportDestinationPicker(Func<Window?> owner) : IExportDestinationPicker
{
    public ExportDestination? Choose(string title, string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = suggestedFileName,
            Filter = "CSV, comma-separated (*.csv)|*.csv|JSON (*.json)|*.json",
            FilterIndex = 1,
            DefaultExt = ".csv",
            AddExtension = true,
            OverwritePrompt = true,
            CheckPathExists = true,
        };
        var window = owner();
        var chosen = window is null ? dialog.ShowDialog() : dialog.ShowDialog(window);
        if (chosen != true) return null;

        var extension = Path.GetExtension(dialog.FileName);
        var format = extension.Equals(".json", StringComparison.OrdinalIgnoreCase) ? ExportFormat.Json
            : extension.Equals(".csv", StringComparison.OrdinalIgnoreCase) ? ExportFormat.Csv
            : dialog.FilterIndex == 2 ? ExportFormat.Json : ExportFormat.Csv;
        return new ExportDestination(dialog.FileName, format);
    }
}
