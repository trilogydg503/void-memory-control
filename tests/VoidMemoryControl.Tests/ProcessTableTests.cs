using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Tests;

[TestClass]
public sealed class ProcessTableTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch;
    private static ProcessReading Row(uint pid, string? name = "app.exe", ulong? bytes = 1024, DateTimeOffset? created = null) =>
        new(pid, name, bytes, bytes, created, name is null ? null : @"C:\Local\" + name, []);
    private static ProcessRefreshUpdate Update(params ProcessReading[] rows) => new(new(At, rows, []), false);

    [TestMethod]
    public void Build_SortsBytesNumericallyAcrossUnitBoundaries()
    {
        ProcessReading[] rows = [Row(1, bytes: 2UL << 20), Row(2, bytes: 900UL << 10), Row(3, bytes: 10UL << 30)];

        CollectionAssert.AreEqual(new uint[] { 3, 1, 2 },
            ProcessTable.Build(rows, "", ProcessSortColumn.WorkingSet, true).Select(r => r.ProcessId).ToArray());
        CollectionAssert.AreEqual(new uint[] { 2, 1, 3 },
            ProcessTable.Build(rows, "", ProcessSortColumn.PrivateBytes, false).Select(r => r.ProcessId).ToArray());
    }

    [TestMethod]
    public void Build_UnknownValuesSortLastInBothDirections()
    {
        ProcessReading[] rows = [Row(1, null, null), Row(2, created: At), Row(3, created: At.AddSeconds(1))];
        foreach (var column in new[] { ProcessSortColumn.ExecutableName, ProcessSortColumn.WorkingSet,
                     ProcessSortColumn.PrivateBytes, ProcessSortColumn.CreationTime })
        foreach (var descending in new[] { false, true })
        {
            Assert.AreEqual(1u, ProcessTable.Build(rows, "", column, descending)[^1].ProcessId);
        }
    }

    [TestMethod]
    public void Build_FilterUsesNameOrPidWithoutTreatingUnavailableAsAName()
    {
        ProcessReading[] rows = [Row(12, "Audio.EXE"), Row(123, "other.exe"), Row(9, null)];

        Assert.HasCount(1, ProcessTable.Build(rows, "  audio  ", ProcessSortColumn.ProcessId, false));
        Assert.HasCount(2, ProcessTable.Build(rows, "12", ProcessSortColumn.ProcessId, false));
        Assert.IsEmpty(ProcessTable.Build(rows, "unavailable", ProcessSortColumn.ProcessId, false));
        Assert.IsEmpty(ProcessTable.Build(rows, "missing", ProcessSortColumn.ProcessId, false));
    }

    [TestMethod]
    public void Build_TiesUseAscendingPidAndTimesUseTheirActualInstant()
    {
        ProcessReading[] rows = [Row(3, "same.exe", created: At), Row(1, "SAME.EXE", created: At.ToOffset(TimeSpan.FromHours(2)))];

        foreach (var column in new[] { ProcessSortColumn.ExecutableName, ProcessSortColumn.WorkingSet, ProcessSortColumn.CreationTime })
        {
            CollectionAssert.AreEqual(new uint[] { 1, 3 },
                ProcessTable.Build(rows, "", column, true).Select(r => r.ProcessId).ToArray());
        }
        Assert.AreEqual(3u, ProcessTable.Build(rows, "", ProcessSortColumn.ProcessId, true)[0].ProcessId);
    }

    [TestMethod]
    public void Readout_UnknownIsUnavailableAndZeroRemainsZero()
    {
        var missing = new ProcessRowReadout(Row(1, null, null));
        var zero = new ProcessRowReadout(Row(2, bytes: 0));

        Assert.AreEqual("unavailable", missing.ExecutableName);
        Assert.AreEqual("unavailable", missing.ExecutablePath);
        Assert.AreEqual("unavailable", missing.WorkingSet);
        Assert.AreEqual("unavailable", missing.PrivateBytes);
        Assert.AreEqual("unavailable", missing.CreationTime);
        Assert.AreEqual("0 B", zero.WorkingSet);
    }

    [TestMethod]
    public void ViewModel_SelectionSurvivesRefreshOnlyForSamePidAndCreationTime()
    {
        var model = new ProcessTableViewModel(() => { });
        model.Apply(Update(Row(1, created: At)));
        model.SelectedRow = model.Rows[0];
        // WPF clears SelectedItem while replacing ItemsSource; restore by saved identity afterward.
        model.PropertyChanged += (_, e) => { if (e.PropertyName == "Rows") model.SelectedRow = null; };
        model.Apply(Update(Row(1, bytes: 2048, created: At)));
        Assert.IsNotNull(model.SelectedRow);
        Assert.AreEqual((ulong?)2048, model.SelectedRow.Reading.WorkingSetBytes);

        model.Apply(Update(Row(1, "reused.exe", created: At.AddSeconds(1))));
        Assert.IsNull(model.SelectedRow);
    }

    [TestMethod]
    public void ViewModel_UnreadableIdentityAndExitedSelectionAreCleared()
    {
        var model = new ProcessTableViewModel(() => { });
        model.Apply(Update(Row(1)));
        model.SelectedRow = model.Rows[0];
        model.Apply(Update(Row(1)));
        Assert.IsNull(model.SelectedRow);

        model.Apply(Update(Row(2, created: At)));
        model.SelectedRow = model.Rows[0];
        model.Apply(Update());
        Assert.IsNull(model.SelectedRow);
        StringAssert.Contains(model.SelectionHint, "Select a process");
    }

    [TestMethod]
    public void ViewModel_FilterSortAndNewCapturesKeepCurrentQuery()
    {
        var model = new ProcessTableViewModel(() => { });
        model.Apply(Update(Row(1, "audio.exe", 1024, At), Row(2, "audio.exe", 2048, At), Row(3, "other.exe", 4096, At)));
        model.Filter = "audio";
        model.ToggleSort(ProcessSortColumn.WorkingSet);
        Assert.AreEqual(1u, model.Rows[0].ProcessId);
        model.SelectedRow = model.Rows[0];
        model.Apply(Update(Row(1, "audio.exe", 8192, At), Row(2, "audio.exe", 2048, At)));
        Assert.AreEqual(2u, model.Rows[0].ProcessId);
        Assert.AreEqual(1u, model.SelectedRow?.ProcessId);
        model.Filter = "no matches";
        Assert.IsEmpty(model.Rows);
        Assert.IsNull(model.SelectedRow);
        StringAssert.Contains(model.Summary, "Showing 0 of 2");
    }

    [TestMethod]
    public void ViewModel_RefreshCommandHonorsBusyAndPauseStates()
    {
        var calls = 0;
        var model = new ProcessTableViewModel(() => calls++);
        model.RefreshCommand.Execute(null);
        model.Apply(new(null, true));
        Assert.IsFalse(model.RefreshCommand.CanExecute(null));
        model.RefreshCommand.Execute(null);
        model.Apply(new(null, false));
        model.SetPaused(true);
        Assert.IsFalse(model.RefreshCommand.CanExecute(null));
        model.RefreshCommand.Execute(null);
        model.SetPaused(false);
        model.RefreshCommand.Execute(null);
        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public void ViewModel_PartialOrFailedCaptureShowsIssuesAndDoesNotRetainOldRows()
    {
        var model = new ProcessTableViewModel(() => { });
        model.Apply(Update(Row(1)));
        model.Apply(new(new(At, [], ["Process list unavailable (Win32 error 5)."]), false));

        Assert.IsEmpty(model.Rows);
        StringAssert.Contains(model.Status, "unavailable");
        model.Apply(new(new(At, [Row(2)], ["Partial capture"]), false));
        Assert.HasCount(1, model.Rows);
        StringAssert.Contains(model.Status, "Partial capture");
    }
}
