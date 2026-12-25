using System.ComponentModel;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Core.Shell;

namespace VoidMemoryControl.Tests;

/// <summary>Fake shell only: nothing here reads or writes a real Startup folder.</summary>
[TestClass]
public sealed class StartupViewModelTests
{
    private sealed class FakeShell(StartupShortcutState initial = StartupShortcutState.Off) : IShellIntegration
    {
        private int _reads, _enables, _disables;
        public StartupShortcutStatus Current { get; set; } = new(initial);
        public ManualResetEventSlim? Gate { get; set; }
        public Exception? Failure { get; set; }
        public int Reads => _reads;
        public int Enables => _enables;
        public int Disables => _disables;

        public StartupShortcutStatus GetStartupStatus()
        {
            Interlocked.Increment(ref _reads);
            return Finish(Current);
        }

        public StartupShortcutStatus EnableStartup()
        {
            Interlocked.Increment(ref _enables);
            return Finish(Current = new StartupShortcutStatus(StartupShortcutState.On, @"C:\vmc\VoidMemoryControl.exe"));
        }

        public StartupShortcutStatus DisableStartup()
        {
            Interlocked.Increment(ref _disables);
            return Finish(Current = new StartupShortcutStatus(StartupShortcutState.Off));
        }

        private StartupShortcutStatus Finish(StartupShortcutStatus status)
        {
            Gate?.Wait(TimeSpan.FromSeconds(10));
            if (Failure is { } failure) throw failure;
            return status;
        }
    }

    [TestMethod]
    public async Task WithoutShell_TheSettingIsUnavailable()
    {
        var viewModel = new StartupViewModel();

        viewModel.StartWithWindows = true;
        await viewModel.LoadAsync();

        Assert.IsFalse(viewModel.StartWithWindows);
        Assert.IsFalse(viewModel.CanChange);
        Assert.AreEqual(StartupShortcutReadout.NotConfigured, viewModel.Status);
    }

    [TestMethod]
    public void BeforeLoading_NothingCanChangeAndTheCheckboxSnapsBack()
    {
        var shell = new FakeShell();
        var viewModel = new StartupViewModel(shell);
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        viewModel.StartWithWindows = true;

        Assert.AreEqual(StartupShortcutReadout.Checking, viewModel.Status);
        Assert.IsFalse(viewModel.CanChange);
        Assert.IsFalse(viewModel.StartWithWindows);
        CollectionAssert.Contains(changed, nameof(StartupViewModel.StartWithWindows));
        Assert.AreEqual(0, shell.Reads + shell.Enables + shell.Disables);
    }

    [TestMethod]
    public async Task Loading_OnlyReads()
    {
        var shell = new FakeShell();
        var viewModel = new MainViewModel(shell: shell).Startup;
        Assert.AreEqual(0, shell.Reads, "Constructing the view model must not touch the Startup folder.");

        await viewModel.LoadAsync();

        Assert.AreEqual(1, shell.Reads);
        Assert.AreEqual(0, shell.Enables + shell.Disables);
        Assert.IsFalse(viewModel.StartWithWindows);
        Assert.IsTrue(viewModel.CanChange);
        Assert.AreEqual("Off. VMC opens only when you start it.", viewModel.Status);
    }

    [TestMethod]
    public async Task TurningOn_ShowsTheRequestWhileBusyThenTheRealState()
    {
        var shell = new FakeShell();
        var viewModel = new StartupViewModel(shell);
        await viewModel.LoadAsync();
        using var gate = new ManualResetEventSlim(false);
        shell.Gate = gate;

        viewModel.StartWithWindows = true;

        Assert.IsTrue(viewModel.StartWithWindows);
        Assert.IsFalse(viewModel.CanChange);
        Assert.AreEqual(StartupShortcutReadout.Updating, viewModel.Status);
        gate.Set();
        await viewModel.Pending;

        Assert.AreEqual(1, shell.Enables);
        Assert.IsTrue(viewModel.StartWithWindows);
        Assert.IsTrue(viewModel.CanChange);
        StringAssert.StartsWith(viewModel.Status, "On. ");
    }

    [TestMethod]
    public async Task TurningOff_RemovesTheShortcut()
    {
        var shell = new FakeShell(StartupShortcutState.On);
        var viewModel = new StartupViewModel(shell);
        await viewModel.LoadAsync();
        Assert.IsTrue(viewModel.StartWithWindows);

        viewModel.StartWithWindows = false;
        await viewModel.Pending;

        Assert.AreEqual(1, shell.Disables);
        Assert.IsFalse(viewModel.StartWithWindows);
    }

    [TestMethod]
    public async Task SettingTheSameValue_DoesNothing()
    {
        var shell = new FakeShell();
        var viewModel = new StartupViewModel(shell);
        await viewModel.LoadAsync();

        viewModel.StartWithWindows = false;
        await viewModel.Pending;

        Assert.AreEqual(0, shell.Enables + shell.Disables);
    }

    [TestMethod]
    [DataRow(StartupShortcutState.Foreign)]
    [DataRow(StartupShortcutState.Unavailable)]
    public async Task ForeignOrUnavailable_CannotBeChanged(StartupShortcutState state)
    {
        var shell = new FakeShell(state);
        var viewModel = new StartupViewModel(shell);
        await viewModel.LoadAsync();

        viewModel.StartWithWindows = true;
        await viewModel.Pending;

        Assert.IsFalse(viewModel.CanChange);
        Assert.IsFalse(viewModel.StartWithWindows);
        Assert.AreEqual(0, shell.Enables + shell.Disables);
    }

    [TestMethod]
    public async Task UnexpectedError_IsShownAndDisablesChanges()
    {
        var shell = new FakeShell();
        var viewModel = new StartupViewModel(shell);
        await viewModel.LoadAsync();
        shell.Failure = new InvalidOperationException("sensitive detail");

        viewModel.StartWithWindows = true;
        await viewModel.Pending;

        Assert.AreEqual("Unavailable. Unexpected error (InvalidOperationException).", viewModel.Status);
        Assert.IsFalse(viewModel.CanChange);
        Assert.IsFalse(viewModel.StartWithWindows);
    }
}
