using System.Runtime.InteropServices;
using System.Windows.Threading;
using VoidMemoryControl.App.Services;
using VoidMemoryControl.Core.Clipboard;

namespace VoidMemoryControl.Tests;

/// <summary>Uses fake write delegates and a nonvisual dispatcher; never calls the system clipboard.</summary>
[TestClass]
public sealed class ClipboardWorkerTests
{
    [TestMethod]
    public async Task Write_RunsOnBackgroundStaAndShutsDispatcherBeforeCompletion()
    {
        var shutdown = false;
        var apartment = ApartmentState.Unknown;
        var background = false;
        string? received = null;
        var clipboard = new WpfTextClipboard(text =>
        {
            apartment = Thread.CurrentThread.GetApartmentState();
            background = Thread.CurrentThread.IsBackground;
            received = text;
            Dispatcher.CurrentDispatcher.ShutdownFinished += (_, _) => shutdown = true;
        });

        var result = await clipboard.WriteTextAsync("test snapshot").WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(ClipboardWriteResult.Copied, result);
        Assert.AreEqual("test snapshot", received);
        Assert.AreEqual(ApartmentState.STA, apartment);
        Assert.IsTrue(background);
        Assert.IsTrue(shutdown);
    }

    [TestMethod]
    public async Task Write_ContentionReportsUnavailableAndStillShutsDispatcher()
    {
        var shutdown = false;
        var clipboard = new WpfTextClipboard(_ =>
        {
            Dispatcher.CurrentDispatcher.ShutdownFinished += (_, _) => shutdown = true;
            throw new ExternalException("synthetic busy clipboard");
        });

        var result = await clipboard.WriteTextAsync("test").WaitAsync(TimeSpan.FromSeconds(5));

        Assert.AreEqual(ClipboardWriteResult.Unavailable, result);
        Assert.IsTrue(shutdown);
    }

    [TestMethod]
    public async Task Write_CancelledRequestDoesNotInvokeWriter()
    {
        var calls = 0;
        var clipboard = new WpfTextClipboard(_ => calls++);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => clipboard.WriteTextAsync("test", cancellation.Token));
        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    public async Task Write_UnexpectedFailurePropagatesAfterDispatcherCleanup()
    {
        var shutdown = false;
        var clipboard = new WpfTextClipboard(_ =>
        {
            Dispatcher.CurrentDispatcher.ShutdownFinished += (_, _) => shutdown = true;
            throw new InvalidOperationException("synthetic failure");
        });

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => clipboard.WriteTextAsync("test").WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.IsTrue(shutdown);
    }
}
