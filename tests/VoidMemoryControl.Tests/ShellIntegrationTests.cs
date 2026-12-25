using VoidMemoryControl.Core.Presentation;
using VoidMemoryControl.Core.Shell;
using VoidMemoryControl.Windows.Shell;

namespace VoidMemoryControl.Tests;

/// <summary>
/// Real ShellLink COM, but only inside a per-test temp folder standing in for the Startup folder.
/// These tests never touch the operator's Startup folder or registry (Startup apps state is injected).
/// </summary>
[TestClass]
public sealed class ShellIntegrationTests
{
    private sealed class Sandbox : IDisposable
    {
        public Sandbox(bool createStartup = true)
        {
            Root = Path.Combine(Path.GetTempPath(), "vmc-shell-tests", Guid.NewGuid().ToString("N"));
            Startup = Path.Combine(Root, "Startup");
            if (createStartup) Directory.CreateDirectory(Startup);
            Executable = CreateFile(Path.Combine(Root, "bin", WindowsShellIntegration.ExecutableFileName));
        }

        public string Root { get; }
        public string Startup { get; }
        public string Executable { get; }
        public string Shortcut => Path.Combine(Startup, WindowsShellIntegration.ShortcutFileName);

        public static string CreateFile(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, []);
            return path;
        }

        public WindowsShellIntegration Shell(bool disabledByWindows = false, IShellLinkFile? links = null,
            string? executable = null) =>
            new(Startup, executable ?? Executable, links ?? new ComShellLinkFile(), _ => disabledByWindows);

        public void WriteLink(string target) =>
            new ComShellLinkFile().Write(Shortcut, target, Path.GetDirectoryName(target)!, "test");

        public void Dispose()
        {
            if (!Directory.Exists(Root)) return;
            foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(Root, recursive: true);
        }
    }

    private sealed class FakeLinks(Action<string>? write = null, string? target = null) : IShellLinkFile
    {
        public string? ReadTarget(string shortcutPath) => target;
        public void Write(string shortcutPath, string targetPath, string workingDirectory, string description) =>
            write?.Invoke(shortcutPath);
    }

    [TestMethod]
    public void EnableThenDisable_CreatesAndRemovesOnlyVmcsShortcut()
    {
        using var sandbox = new Sandbox();
        var shell = sandbox.Shell();

        Assert.AreEqual(new StartupShortcutStatus(StartupShortcutState.Off), shell.GetStartupStatus());

        var enabled = shell.EnableStartup();
        Assert.AreEqual(StartupShortcutState.On, enabled.State);
        Assert.IsNull(enabled.Problem);
        Assert.AreEqual(sandbox.Executable, enabled.TargetPath, ignoreCase: true);
        Assert.AreEqual(sandbox.Executable, new ComShellLinkFile().ReadTarget(sandbox.Shortcut), ignoreCase: true);
        CollectionAssert.AreEqual(new[] { sandbox.Shortcut }, Directory.GetFileSystemEntries(sandbox.Startup));
        Assert.AreEqual(StartupShortcutState.On, sandbox.Shell().GetStartupStatus().State);

        Assert.AreEqual(new StartupShortcutStatus(StartupShortcutState.Off), shell.DisableStartup());
        Assert.IsEmpty(Directory.GetFileSystemEntries(sandbox.Startup));
        Assert.AreEqual(new StartupShortcutStatus(StartupShortcutState.Off), shell.DisableStartup());
    }

    [TestMethod]
    public void EnableWhenAlreadyOn_DoesNotRewriteTheShortcut()
    {
        using var sandbox = new Sandbox();
        var shell = sandbox.Shell();
        shell.EnableStartup();
        var written = File.GetLastWriteTimeUtc(sandbox.Shortcut);
        var bytes = File.ReadAllBytes(sandbox.Shortcut);

        Assert.AreEqual(StartupShortcutState.On, shell.EnableStartup().State);

        Assert.AreEqual(written, File.GetLastWriteTimeUtc(sandbox.Shortcut));
        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(sandbox.Shortcut));
    }

    [TestMethod]
    public void ForeignShortcutWithVmcsName_IsNeverChanged()
    {
        using var sandbox = new Sandbox();
        sandbox.WriteLink(Sandbox.CreateFile(Path.Combine(sandbox.Root, "other", "notvmc.exe")));
        var before = File.ReadAllBytes(sandbox.Shortcut);
        var shell = sandbox.Shell();

        Assert.AreEqual(new StartupShortcutStatus(StartupShortcutState.Foreign), shell.GetStartupStatus());
        Assert.AreEqual(StartupShortcutState.Foreign, shell.EnableStartup().State);
        Assert.AreEqual(StartupShortcutState.Foreign, shell.DisableStartup().State);

        CollectionAssert.AreEqual(before, File.ReadAllBytes(sandbox.Shortcut));
        Assert.IsFalse(shell.GetStartupStatus().CanChange);
    }

    [TestMethod]
    public void UnreadableFileWithVmcsName_IsForeignAndUntouched()
    {
        using var sandbox = new Sandbox();
        byte[] junk = [1, 2, 3, 4, 5];
        File.WriteAllBytes(sandbox.Shortcut, junk);
        var shell = sandbox.Shell();

        Assert.AreEqual(StartupShortcutState.Foreign, shell.GetStartupStatus().State);
        Assert.AreEqual(StartupShortcutState.Foreign, shell.EnableStartup().State);
        Assert.AreEqual(StartupShortcutState.Foreign, shell.DisableStartup().State);

        CollectionAssert.AreEqual(junk, File.ReadAllBytes(sandbox.Shortcut));
    }

    [TestMethod]
    public void FolderWithVmcsShortcutName_IsForeignAndUntouched()
    {
        using var sandbox = new Sandbox();
        Directory.CreateDirectory(sandbox.Shortcut);
        var shell = sandbox.Shell();

        Assert.AreEqual(StartupShortcutState.Foreign, shell.EnableStartup().State);
        Assert.AreEqual(StartupShortcutState.Foreign, shell.DisableStartup().State);
        Assert.IsTrue(Directory.Exists(sandbox.Shortcut));
    }

    [TestMethod]
    public void ShortcutToAnotherVmcCopy_IsReportedAndCanBeRepointedOrRemoved()
    {
        using var sandbox = new Sandbox();
        var other = Sandbox.CreateFile(Path.Combine(sandbox.Root, "old", WindowsShellIntegration.ExecutableFileName));
        sandbox.WriteLink(other);
        var shell = sandbox.Shell();

        var status = shell.GetStartupStatus();
        Assert.AreEqual(StartupShortcutState.OnOtherCopy, status.State);
        Assert.AreEqual(other, status.TargetPath, ignoreCase: true);
        Assert.IsTrue(status.ShortcutPresent);
        StringAssert.Contains(StartupShortcutReadout.Describe(status), other);

        var repointed = shell.EnableStartup();
        Assert.AreEqual(StartupShortcutState.On, repointed.State);
        Assert.AreEqual(sandbox.Executable, repointed.TargetPath, ignoreCase: true);

        sandbox.WriteLink(other);
        Assert.AreEqual(StartupShortcutState.Off, shell.DisableStartup().State);
        Assert.IsFalse(File.Exists(sandbox.Shortcut));
    }

    [TestMethod]
    public void DisabledInTaskManager_IsNotReportedAsOnAndCanStillBeRemoved()
    {
        using var sandbox = new Sandbox();
        sandbox.WriteLink(sandbox.Executable);
        var shell = sandbox.Shell(disabledByWindows: true);
        var bytes = File.ReadAllBytes(sandbox.Shortcut);

        var status = shell.GetStartupStatus();
        Assert.AreEqual(StartupShortcutState.DisabledInTaskManager, status.State);
        Assert.IsTrue(status.ShortcutPresent);
        Assert.IsTrue(status.CanChange);

        Assert.AreEqual(StartupShortcutState.DisabledInTaskManager, shell.EnableStartup().State);
        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(sandbox.Shortcut)); // VMC cannot override Windows' choice.

        Assert.AreEqual(StartupShortcutState.Off, shell.DisableStartup().State);
    }

    [TestMethod]
    public void MissingStartupFolder_IsUnavailableAndIsNeverCreated()
    {
        using var sandbox = new Sandbox(createStartup: false);
        var shell = sandbox.Shell();

        var status = shell.EnableStartup();

        Assert.AreEqual(StartupShortcutState.Unavailable, status.State);
        Assert.AreEqual("Your Startup folder could not be found.", status.Problem);
        Assert.IsFalse(Directory.Exists(sandbox.Startup));
        Assert.AreEqual(StartupShortcutState.Unavailable, shell.DisableStartup().State);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("other.exe")]
    [DataRow("missing")]
    public void UnknownOwnExecutable_IsUnavailableAndWritesNothing(string? executable)
    {
        using var sandbox = new Sandbox();
        var path = executable switch
        {
            "other.exe" => Sandbox.CreateFile(Path.Combine(sandbox.Root, "bin", "other.exe")),
            "missing" => Path.Combine(sandbox.Root, "gone", WindowsShellIntegration.ExecutableFileName),
            _ => executable,
        };
        var shell = new WindowsShellIntegration(sandbox.Startup, path, new ComShellLinkFile(), _ => false);

        var status = shell.EnableStartup();

        Assert.AreEqual(StartupShortcutState.Unavailable, status.State);
        Assert.AreEqual("VMC could not determine its own executable.", status.Problem);
        Assert.IsEmpty(Directory.GetFileSystemEntries(sandbox.Startup));
    }

    [TestMethod]
    public void WriteFailure_ReportsTheProblemAndTheRealState()
    {
        using var sandbox = new Sandbox();
        var shell = sandbox.Shell(links: new FakeLinks(write: _ => throw new UnauthorizedAccessException("secret path")));

        var status = shell.EnableStartup();

        Assert.AreEqual(StartupShortcutState.Off, status.State);
        Assert.AreEqual("The shortcut could not be created (UnauthorizedAccessException).", status.Problem);
    }

    [TestMethod]
    public void WrittenShortcutThatDoesNotStartThisCopy_IsReported()
    {
        using var sandbox = new Sandbox();
        var shell = sandbox.Shell(links: new FakeLinks(
            write: path => File.WriteAllBytes(path, [1]), target: @"C:\Elsewhere\notvmc.exe"));

        var status = shell.EnableStartup();

        Assert.AreEqual(StartupShortcutState.Foreign, status.State);
        Assert.AreEqual("The shortcut was written but does not start this copy of VMC.", status.Problem);
    }

    [TestMethod]
    public void DeleteFailure_ReportsTheProblemAndKeepsTheRealState()
    {
        using var sandbox = new Sandbox();
        var shell = sandbox.Shell();
        shell.EnableStartup();
        File.SetAttributes(sandbox.Shortcut, FileAttributes.ReadOnly);

        var status = shell.DisableStartup();

        Assert.AreEqual(StartupShortcutState.On, status.State);
        Assert.AreEqual("The shortcut could not be removed (UnauthorizedAccessException).", status.Problem);
        Assert.IsTrue(File.Exists(sandbox.Shortcut));
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow(new byte[0], false)]
    [DataRow(new byte[] { 2, 0, 0, 0 }, false)]
    [DataRow(new byte[] { 6, 0, 0, 0 }, false)]
    [DataRow(new byte[] { 3, 0, 0, 0 }, true)]
    [DataRow(new byte[] { 7, 0, 0, 0 }, true)]
    public void StartupAppsValue_OddFirstByteMeansDisabled(byte[]? value, bool disabled)
    {
        Assert.AreEqual(disabled, WindowsShellIntegration.IsDisabledValue(value));
    }

    [TestMethod]
    [DataRow(StartupShortcutState.Off, "Off. VMC opens only when you start it.")]
    [DataRow(StartupShortcutState.On, "On. VMC opens a normal window when you sign in.")]
    [DataRow(StartupShortcutState.OnOtherCopy, "On, but the shortcut points at another VMC location (C:\\old\\VoidMemoryControl.exe).")]
    [DataRow(StartupShortcutState.DisabledInTaskManager, "The shortcut is present, but Task Manager > Startup apps has it disabled")]
    [DataRow(StartupShortcutState.Foreign, "A different shortcut named \"Void Memory Control\"")]
    [DataRow(StartupShortcutState.Unavailable, "Unavailable. Problem text.")]
    public void Readout_DescribesEveryState(StartupShortcutState state, string expectedStart)
    {
        var status = new StartupShortcutStatus(state, @"C:\old\VoidMemoryControl.exe",
            state == StartupShortcutState.Unavailable ? "Problem text." : null);

        StringAssert.StartsWith(StartupShortcutReadout.Describe(status), expectedStart);
        StringAssert.EndsWith(StartupShortcutReadout.Describe(status with { Problem = "Failed (X)." }), " Failed (X).");
    }
}
