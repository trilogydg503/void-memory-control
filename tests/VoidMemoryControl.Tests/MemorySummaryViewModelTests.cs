using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Clipboard;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class MemorySummaryViewModelTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 16, 11, 22, 54, TimeSpan.Zero);
    private static MemorySnapshot Snapshot(DateTimeOffset? at = null) => new(at ?? At, new PhysicalMemory(1024, 512, 50), new CommitCharge(0, 2048), []);

    [TestMethod]
    public async Task Copy_RequiresFirstSampleAndExplicitGestureAndExcludesProcessInventory()
    {
        var clipboard = new FakeClipboard();
        var model = new MainViewModel(clipboard: clipboard);
        using var summary = model.Summary;
        Assert.IsFalse(summary.CopyCommand.CanExecute(null));
        await summary.CopyCommand.ExecuteAsync();
        Assert.IsEmpty(clipboard.Writes);
        model.Apply(Snapshot());
        model.Apply(Snapshot(At.AddSeconds(1)));
        model.Processes.Apply(new(new(At, [new ProcessReading(900123, "sensitive-app.exe", 1024, 2048, At,
            @"C:\Private\sensitive-app.exe", [])], []), false));
        model.Processes.SelectedRow = model.Processes.Rows[0];
        Assert.IsEmpty(clipboard.Writes);

        await summary.CopyCommand.ExecuteAsync();

        Assert.HasCount(1, clipboard.Writes);
        StringAssert.Contains(clipboard.Writes[0], "2026-10-16T11:22:55.0000000+00:00");
        Assert.IsFalse(clipboard.Writes[0].Contains("sensitive-app", StringComparison.Ordinal));
        Assert.IsFalse(clipboard.Writes[0].Contains("900123", StringComparison.Ordinal));
        StringAssert.Contains(summary.Status, "Copied sample from");
    }

    [TestMethod]
    public async Task Copy_InFlightUsesCapturedSnapshotRejectsOverlapAndAllowsLaterRetry()
    {
        var completion = new TaskCompletionSource<ClipboardWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = new FakeClipboard { Write = (_, _) => completion.Task };
        using var summary = new MemorySummaryViewModel(clipboard);
        summary.Apply(Snapshot());
        var first = summary.CopyCommand.ExecuteAsync();
        Assert.IsFalse(summary.CopyCommand.CanExecute(null));
        summary.Apply(Snapshot(At.AddHours(1)));
        await summary.CopyCommand.ExecuteAsync();
        Assert.HasCount(1, clipboard.Writes);
        completion.SetResult(ClipboardWriteResult.Copied);
        await first;
        StringAssert.Contains(clipboard.Writes[0], "2026-10-16T11:22:54.0000000+00:00");
        StringAssert.Contains(summary.Status, At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz"));
        Assert.IsTrue(summary.CopyCommand.CanExecute(null));
        clipboard.Write = (_, _) => Task.FromResult(ClipboardWriteResult.Copied);
        await summary.CopyCommand.ExecuteAsync();
        Assert.HasCount(2, clipboard.Writes);
        StringAssert.Contains(clipboard.Writes[1], "2026-10-16T12:22:54.0000000+00:00");
    }

    [TestMethod]
    public async Task Copy_UnavailableClipboardShowsFailureAndNextClickCanRecover()
    {
        var clipboard = new FakeClipboard { Write = (_, _) => Task.FromResult(ClipboardWriteResult.Unavailable) };
        using var summary = new MemorySummaryViewModel(clipboard);
        summary.Apply(Snapshot());
        await summary.CopyCommand.ExecuteAsync();
        StringAssert.StartsWith(summary.Status, "Clipboard unavailable");
        Assert.IsTrue(summary.CopyCommand.CanExecute(null));
        clipboard.Write = (_, _) => Task.FromResult(ClipboardWriteResult.Copied);
        await summary.CopyCommand.ExecuteAsync();
        StringAssert.StartsWith(summary.Status, "Copied sample from");
    }

    [TestMethod]
    public async Task Copy_UnexpectedErrorIsVisibleWithoutSensitiveMessage()
    {
        var clipboard = new FakeClipboard { Write = (_, _) => throw new InvalidOperationException(@"C:\Private\secret.exe") };
        using var summary = new MemorySummaryViewModel(clipboard);
        summary.Apply(Snapshot());
        await summary.CopyCommand.ExecuteAsync();

        StringAssert.Contains(summary.Status, "InvalidOperationException");
        Assert.IsFalse(summary.Status.Contains("secret.exe", StringComparison.Ordinal));
        Assert.IsTrue(summary.CopyCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task Dispose_CancelsPendingCopySuppressesLaterStatusAndPreventsNewWrites()
    {
        var completion = new TaskCompletionSource<ClipboardWriteResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken observed = default;
        var clipboard = new FakeClipboard { Write = (_, token) => { observed = token; return completion.Task; } };
        var summary = new MemorySummaryViewModel(clipboard);
        summary.Apply(Snapshot());
        var copying = summary.CopyCommand.ExecuteAsync();
        var status = summary.Status;
        summary.Dispose();
        Assert.IsTrue(observed.IsCancellationRequested);
        completion.SetCanceled(observed);
        await copying;
        Assert.AreEqual(status, summary.Status);
        Assert.IsFalse(summary.CopyCommand.CanExecute(null));
        await summary.CopyCommand.ExecuteAsync();
        Assert.HasCount(1, clipboard.Writes);
    }

    [TestMethod]
    public async Task Copy_AllUnavailableReadingCanBeCopiedHonestly()
    {
        var clipboard = new FakeClipboard();
        using var summary = new MemorySummaryViewModel(clipboard);
        summary.Apply(new(At, null, null, ["sources unavailable"]));
        await summary.CopyCommand.ExecuteAsync();

        StringAssert.Contains(clipboard.Writes.Single(), "Total physical: unavailable");
    }

    private sealed class FakeClipboard : ITextClipboard
    {
        public List<string> Writes { get; } = [];
        public Func<string, CancellationToken, Task<ClipboardWriteResult>> Write { get; set; } =
            (_, _) => Task.FromResult(ClipboardWriteResult.Copied);

        public Task<ClipboardWriteResult> WriteTextAsync(string text, CancellationToken cancellationToken = default)
        {
            Writes.Add(text);
            return Write(text, cancellationToken);
        }
    }
}
