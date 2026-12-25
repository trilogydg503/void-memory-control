using VoidMemoryControl.Core.Shell;

namespace VoidMemoryControl.Core.Presentation;

/// <summary>Plain-language text for the opt-in Start with Windows setting.</summary>
public static class StartupShortcutReadout
{
    public const string Checking = "Checking your Startup folder…";
    public const string Updating = "Updating your Startup folder…";
    public const string NotConfigured = "Start with Windows is not available in this build.";

    public const string Definition =
        "Adds or removes one shortcut named \"Void Memory Control\" in your own Startup folder (shell:startup). " +
        "Off unless you turn it on. No admin rights, scheduled task, service or tray process: Windows opens a normal " +
        "VMC window when you sign in. Task Manager > Startup apps lists it too.";

    public static string Describe(StartupShortcutStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        var text = status.State switch
        {
            StartupShortcutState.Off => "Off. VMC opens only when you start it.",
            StartupShortcutState.On =>
                "On. VMC opens a normal window when you sign in. You can also turn it off in Task Manager > Startup apps.",
            StartupShortcutState.OnOtherCopy =>
                $"On, but the shortcut points at another VMC location ({status.TargetPath}). " +
                "Turn it off and on again to start this copy.",
            StartupShortcutState.DisabledInTaskManager =>
                "The shortcut is present, but Task Manager > Startup apps has it disabled, so Windows will not open VMC " +
                "at sign-in. Enable it there, or turn this off to remove the shortcut.",
            StartupShortcutState.Foreign =>
                "A different shortcut named \"Void Memory Control\" is in your Startup folder, so VMC will not change it.",
            StartupShortcutState.Unavailable => "Unavailable.",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status.State, "Unknown startup state."),
        };
        return status.Problem is { Length: > 0 } problem ? $"{text} {problem}" : text;
    }
}
