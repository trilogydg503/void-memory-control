"""Patch 0010: close the clipboard worker dispatcher and verify it without writing the real clipboard.

Phase 1 Copy summary feature; no BUG. Preserve encoding/newlines and validate all anchors first.
"""
import runpy
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
SERVICE = ROOT / "src" / "VoidMemoryControl.App" / "Services" / "WpfTextClipboard.cs"
runner["main"].__globals__["EDITS"] = [
    (ROOT / "tests" / "VoidMemoryControl.Tests" / "MemorySummaryTests.cs", 'Assert.IsTrue(text.Length < 2000);',
     'Assert.IsLessThan(2000, text.Length);'),
    (ROOT / "src" / "VoidMemoryControl.Core" / "Presentation" / "MemorySummary.cs",
     'var values = MemoryReadout.From(snapshot, TimeZoneInfo.Utc, CultureInfo.InvariantCulture);',
     '''// Do not even format raw diagnostic strings as part of a copied summary.
        var values = MemoryReadout.From(snapshot with { Issues = [] }, TimeZoneInfo.Utc, CultureInfo.InvariantCulture);'''),
    (SERVICE, 'using System.Windows;', 'using System.Windows;\nusing System.Windows.Threading;'),
    (SERVICE, '''public sealed class WpfTextClipboard : ITextClipboard
{''',
     '''public sealed class WpfTextClipboard : ITextClipboard
{
    private readonly Action<string> _write;
    public WpfTextClipboard() : this(WriteToSystemClipboard) { }
    internal WpfTextClipboard(Action<string> write) => _write = write;

    private static void WriteToSystemClipboard(string text)
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text, autoConvert: false);
        System.Windows.Clipboard.SetDataObject(data, copy: true);
    }'''),
    (SERVICE, '''            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var data = new DataObject();
                data.SetData(DataFormats.UnicodeText, text, autoConvert: false);
                System.Windows.Clipboard.SetDataObject(data, copy: true);
                completion.TrySetResult(ClipboardWriteResult.Copied);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                completion.TrySetCanceled(cancellationToken);
            }
            catch (ExternalException)
            {
                completion.TrySetResult(ClipboardWriteResult.Unavailable);
            }
            catch (Exception error)
            {
                completion.TrySetException(error);
            }''',
     '''            var result = ClipboardWriteResult.Unavailable;
            Exception? failure = null;
            var cancelled = false;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                _write(text);
                result = ClipboardWriteResult.Copied;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
            }
            catch (ExternalException) { }
            catch (Exception error) { failure = error; }
            finally
            {
                // WPF's OLE context uninitializes on this dispatcher's ShutdownFinished event.
                try { Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
                catch (Exception error) { failure ??= error; }
            }

            if (cancelled) completion.TrySetCanceled(cancellationToken);
            else if (failure is not null) completion.TrySetException(failure);
            else completion.TrySetResult(result);'''),
    (ROOT / "tests" / "VoidMemoryControl.Tests" / "VoidMemoryControl.Tests.csproj",
     '    <TargetFramework>net10.0-windows</TargetFramework>',
     '    <TargetFramework>net10.0-windows</TargetFramework>\n    <UseWPF>true</UseWPF>'),
    (ROOT / "tests" / "VoidMemoryControl.Tests" / "VoidMemoryControl.Tests.csproj",
     '    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Commands\\AsyncRelayCommand.cs" Link="Presentation\\AsyncRelayCommand.cs" />',
     '''    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Commands\\AsyncRelayCommand.cs" Link="Presentation\\AsyncRelayCommand.cs" />
    <Compile Include="..\\..\\src\\VoidMemoryControl.App\\Services\\WpfTextClipboard.cs" Link="Presentation\\WpfTextClipboard.cs" />'''),
]

if __name__ == "__main__":
    raise SystemExit(runner["main"]())
