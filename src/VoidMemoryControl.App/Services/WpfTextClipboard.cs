using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using VoidMemoryControl.Core.Clipboard;

namespace VoidMemoryControl.App.Services;

/// <summary>One short-lived STA worker per user copy, so OLE clipboard contention never blocks the UI.</summary>
public sealed class WpfTextClipboard : ITextClipboard
{
    private readonly Action<string> _write;
    public WpfTextClipboard() : this(WriteToSystemClipboard) { }
    internal WpfTextClipboard(Action<string> write) => _write = write;

    private static void WriteToSystemClipboard(string text)
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text, autoConvert: false);
        System.Windows.Clipboard.SetDataObject(data, copy: true);
    }
    public Task<ClipboardWriteResult> WriteTextAsync(string text, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<ClipboardWriteResult>(cancellationToken);

        var completion = new TaskCompletionSource<ClipboardWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            var result = ClipboardWriteResult.Unavailable;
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
            else completion.TrySetResult(result);
        }) { IsBackground = true, Name = "VMC clipboard copy" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return completion.Task;
    }
}
