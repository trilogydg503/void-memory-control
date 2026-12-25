using System.Text;
using VoidMemoryControl.Core.Export;

namespace VoidMemoryControl.Windows.Export;

/// <summary>
/// Writes an export to the path the user chose (ADR 0002 step 5). The content goes to a temporary
/// file in the same folder first, which then replaces the target, so a failed write never leaves a
/// half-written export or damages an existing file. CSV gets a UTF-8 byte order mark so spreadsheets
/// read non-ASCII names correctly; JSON is plain UTF-8. Writes nothing anywhere else.
/// </summary>
public sealed class FileExportWriter : IExportFileWriter
{
    public async Task WriteAsync(ExportDestination destination, string content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(content);
        var target = Path.GetFullPath(destination.Path);
        var folder = Path.GetDirectoryName(target)
            ?? throw new ArgumentException("The export path has no folder.", nameof(destination));
        var temporary = Path.Combine(folder, $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.tmp");
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: destination.Format == ExportFormat.Csv);

        try
        {
            await File.WriteAllTextAsync(temporary, content, encoding, cancellationToken).ConfigureAwait(false);
            File.Move(temporary, target, overwrite: true);
        }
        catch
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}
