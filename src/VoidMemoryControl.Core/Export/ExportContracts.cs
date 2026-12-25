namespace VoidMemoryControl.Core.Export;

/// <summary>File format of an export, chosen by the user in the Save dialog.</summary>
public enum ExportFormat
{
    Csv,
    Json,
}

/// <summary>The file the user chose. VMC writes only here, and only after that explicit choice.</summary>
public sealed record ExportDestination(string Path, ExportFormat Format);

/// <summary>Asks the user where to save. Returns null when the user cancels. Implemented by the UI shell.</summary>
public interface IExportDestinationPicker
{
    ExportDestination? Choose(string title, string suggestedFileName);
}

/// <summary>
/// Writes one export to the chosen path, replacing it only after the new content is fully written.
/// Implemented outside Core; tests use fakes.
/// </summary>
public interface IExportFileWriter
{
    Task WriteAsync(ExportDestination destination, string content, CancellationToken cancellationToken = default);
}
