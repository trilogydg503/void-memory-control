using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using VoidMemoryControl.Core.Shell;

namespace VoidMemoryControl.Windows.Shell;

/// <summary>
/// Opt-in start with Windows through one shortcut in the current user's Startup folder
/// (<see cref="Environment.SpecialFolder.Startup"/>). Per-user only: never the all-users folder. It never
/// creates folders and never edits or deletes a file it did not identify as VMC's own: a file with
/// <see cref="ShortcutFileName"/> whose target is a <see cref="ExecutableFileName"/>. Task Manager's
/// Startup apps choice is read (never written) from HKCU so "On" is not claimed when Windows will skip it.
/// </summary>
public sealed class WindowsShellIntegration : IShellIntegration
{
    public const string ShortcutFileName = "Void Memory Control.lnk";
    public const string ExecutableFileName = "VoidMemoryControl.exe";
    public const string ShortcutDescription =
        "Void Memory Control (opt-in start with Windows). Turn it off in VMC or in Task Manager > Startup apps.";

    private const string StartupApprovedKey =
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

    private readonly string? _startupFolder;
    private readonly string? _executablePath;
    private readonly IShellLinkFile _links;
    private readonly Func<string, bool> _isDisabledByWindows;

    /// <summary>The current user's Startup folder and this process's executable.</summary>
    public WindowsShellIntegration()
        : this(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Environment.ProcessPath,
            new ComShellLinkFile(), IsDisabledInStartupApps)
    {
    }

    internal WindowsShellIntegration(string? startupFolder, string? executablePath, IShellLinkFile links,
        Func<string, bool> isDisabledByWindows)
    {
        _startupFolder = startupFolder;
        _executablePath = executablePath;
        _links = links ?? throw new ArgumentNullException(nameof(links));
        _isDisabledByWindows = isDisabledByWindows ?? throw new ArgumentNullException(nameof(isDisabledByWindows));
    }

    public StartupShortcutStatus GetStartupStatus() =>
        TryGetPaths(out var shortcut, out var executable, out var unavailable) ? Inspect(shortcut, executable) : unavailable;

    public StartupShortcutStatus EnableStartup()
    {
        if (!TryGetPaths(out var shortcut, out var executable, out var unavailable)) return unavailable;
        var current = Inspect(shortcut, executable);
        if (!current.CanChange || current.State is StartupShortcutState.On or StartupShortcutState.DisabledInTaskManager)
        {
            return current;
        }

        try
        {
            _links.Write(shortcut, executable, Path.GetDirectoryName(executable)!, ShortcutDescription);
        }
        catch (Exception error) when (IsExpected(error))
        {
            return Inspect(shortcut, executable) with
            {
                Problem = $"The shortcut could not be created ({error.GetType().Name}).",
            };
        }

        var result = Inspect(shortcut, executable);
        return result.State is StartupShortcutState.On or StartupShortcutState.DisabledInTaskManager
            ? result
            : result with { Problem = "The shortcut was written but does not start this copy of VMC." };
    }

    public StartupShortcutStatus DisableStartup()
    {
        if (!TryGetPaths(out var shortcut, out var executable, out var unavailable)) return unavailable;
        var current = Inspect(shortcut, executable);
        if (!current.ShortcutPresent) return current;

        try
        {
            File.Delete(shortcut);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Inspect(shortcut, executable) with
            {
                Problem = $"The shortcut could not be removed ({error.GetType().Name}).",
            };
        }

        return Inspect(shortcut, executable);
    }

    /// <summary>
    /// Startup apps stores a binary value per Startup-folder file name. An odd first byte means the user
    /// disabled it (Explorer writes 0x02/0x06 for enabled, 0x03/0x07 for disabled). Missing means enabled.
    /// </summary>
    internal static bool IsDisabledValue(byte[]? value) => value is { Length: > 0 } && (value[0] & 1) == 1;

    private static bool IsDisabledInStartupApps(string shortcutFileName)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupApprovedKey, writable: false);
            return IsDisabledValue(key?.GetValue(shortcutFileName) as byte[]);
        }
        catch (Exception error) when (error is SecurityException or IOException or UnauthorizedAccessException)
        {
            return false; // Unreadable: no claim either way beyond what the folder shows.
        }
    }

    private static bool IsExpected(Exception error) =>
        error is COMException or IOException or UnauthorizedAccessException or ArgumentException;

    private bool TryGetPaths(out string shortcut, out string executable, out StartupShortcutStatus unavailable)
    {
        shortcut = executable = string.Empty;
        unavailable = new StartupShortcutStatus(StartupShortcutState.Unavailable);
        if (string.IsNullOrWhiteSpace(_startupFolder) || !Directory.Exists(_startupFolder))
        {
            unavailable = unavailable with { Problem = "Your Startup folder could not be found." };
            return false;
        }

        if (string.IsNullOrWhiteSpace(_executablePath) ||
            !string.Equals(Path.GetFileName(_executablePath), ExecutableFileName, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(_executablePath))
        {
            unavailable = unavailable with { Problem = "VMC could not determine its own executable." };
            return false;
        }

        shortcut = Path.Combine(_startupFolder, ShortcutFileName);
        executable = Path.GetFullPath(_executablePath);
        return true;
    }

    private StartupShortcutStatus Inspect(string shortcut, string executable)
    {
        if (Directory.Exists(shortcut)) return new StartupShortcutStatus(StartupShortcutState.Foreign);
        if (!File.Exists(shortcut)) return new StartupShortcutStatus(StartupShortcutState.Off);

        string? target;
        try
        {
            target = _links.ReadTarget(shortcut);
        }
        catch (Exception error) when (IsExpected(error))
        {
            return new StartupShortcutStatus(StartupShortcutState.Foreign);
        }

        if (string.IsNullOrWhiteSpace(target) ||
            !string.Equals(Path.GetFileName(target), ExecutableFileName, StringComparison.OrdinalIgnoreCase))
        {
            return new StartupShortcutStatus(StartupShortcutState.Foreign);
        }

        if (_isDisabledByWindows(ShortcutFileName))
        {
            return new StartupShortcutStatus(StartupShortcutState.DisabledInTaskManager, target);
        }

        return string.Equals(SafeFullPath(target), executable, StringComparison.OrdinalIgnoreCase)
            ? new StartupShortcutStatus(StartupShortcutState.On, target)
            : new StartupShortcutStatus(StartupShortcutState.OnOtherCopy, target);
    }

    private static string SafeFullPath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}
