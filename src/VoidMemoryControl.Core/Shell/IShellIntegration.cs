namespace VoidMemoryControl.Core.Shell;

/// <summary>What VMC finds in the current user's Startup folder.</summary>
public enum StartupShortcutState
{
    /// <summary>No shortcut with VMC's name. Nothing starts with Windows.</summary>
    Off,
    /// <summary>VMC's shortcut starts this copy of VMC, and Windows has not disabled it.</summary>
    On,
    /// <summary>VMC's shortcut starts another <c>VoidMemoryControl.exe</c> location (another build or a moved copy).</summary>
    OnOtherCopy,
    /// <summary>VMC's shortcut exists, but Task Manager's Startup apps has it disabled, so Windows will not open it.</summary>
    DisabledInTaskManager,
    /// <summary>Something with VMC's shortcut name exists but does not start VMC, or cannot be read. VMC never changes it.</summary>
    Foreign,
    /// <summary>The Startup folder or VMC's own executable cannot be determined.</summary>
    Unavailable,
}

/// <summary>
/// Result of a read or change. <see cref="Problem"/> explains a failed change or an unavailable state;
/// the state is always re-read from disk afterwards, never assumed.
/// </summary>
public sealed record StartupShortcutStatus(StartupShortcutState State, string? TargetPath = null, string? Problem = null)
{
    /// <summary>VMC's own shortcut is present (whether or not Windows will start it).</summary>
    public bool ShortcutPresent => State is StartupShortcutState.On or StartupShortcutState.OnOtherCopy
        or StartupShortcutState.DisabledInTaskManager;

    /// <summary>VMC may create or delete its shortcut. Never for a foreign file or an unknown location.</summary>
    public bool CanChange => State is StartupShortcutState.Off || ShortcutPresent;
}

/// <summary>
/// Opt-in "start with Windows" (ARCHITECTURE §6): one shortcut in the current user's Startup folder.
/// This is the only boundary that writes outside the app's own folder, and it writes only when the
/// user explicitly turns the option on or off. It requires no admin rights and adds no scheduled task,
/// service or tray process. Implementations do synchronous file and COM work: call them off the UI thread.
/// </summary>
public interface IShellIntegration
{
    StartupShortcutStatus GetStartupStatus();

    /// <summary>Creates or replaces VMC's own shortcut so it starts this copy. Refuses a foreign file.</summary>
    StartupShortcutStatus EnableStartup();

    /// <summary>Deletes VMC's own shortcut only. Refuses a foreign file.</summary>
    StartupShortcutStatus DisableStartup();
}
