using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Tests;

/// <summary>The view model is compiled from its actual source, with no WPF application startup.</summary>
[TestClass]
public sealed class MainViewModelTests
{
    [TestMethod]
    public void Apply_NotifiesAndKeepsHistoryBounded()
    {
        var viewModel = new MainViewModel();
        var notifications = new List<string?>();
        viewModel.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);

        for (var second = 0; second < 400; second++)
        {
            viewModel.Apply(new MemorySnapshot(DateTimeOffset.UnixEpoch.AddSeconds(second),
                new PhysicalMemory(1024, 512, 50), null, []));
        }

        Assert.HasCount(MemoryHistory.DefaultCapacity, viewModel.HistoryPoints);
        Assert.AreEqual(DateTimeOffset.UnixEpoch.AddSeconds(100), viewModel.HistoryPoints[0].Timestamp);
        Assert.AreEqual(400, notifications.Count(n => n == "Readout"));
        Assert.AreEqual(400, notifications.Count(n => n == "HistoryPoints"));
    }

    [TestMethod]
    public void ApplyError_ReplacesStaleCardsWithUnavailableAndAddsGapThenRecovers()
    {
        var viewModel = new MainViewModel();
        var physical = new PhysicalMemory(1024, 512, 50);
        viewModel.Apply(new MemorySnapshot(DateTimeOffset.UnixEpoch, physical, new CommitCharge(0, 1024), []));
        viewModel.ApplyError(new InvalidOperationException("test failure"), DateTimeOffset.UnixEpoch.AddSeconds(1));

        Assert.AreEqual("unavailable", viewModel.Readout.InUse);
        Assert.AreEqual("unavailable", viewModel.Readout.CommitUsed);
        StringAssert.Contains(viewModel.Readout.Status, "test failure");
        Assert.IsNull(viewModel.HistoryPoints[^1].InUseBytes);

        viewModel.Apply(new MemorySnapshot(DateTimeOffset.UnixEpoch.AddSeconds(2), physical, null, []));
        Assert.AreNotEqual("unavailable", viewModel.Readout.InUse);
        Assert.AreEqual(string.Empty, viewModel.Readout.Status);
        Assert.HasCount(3, viewModel.HistoryPoints);
    }
}
