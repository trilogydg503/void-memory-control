using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace VoidMemoryControl.Windows.Shell;

/// <summary>Reads and writes one .lnk file. Internal seam so tests can inject failures.</summary>
internal interface IShellLinkFile
{
    /// <summary>The shortcut's target path with environment variables expanded, or null when it has none.</summary>
    string? ReadTarget(string shortcutPath);

    void Write(string shortcutPath, string targetPath, string workingDirectory, string description);
}

/// <summary>
/// Documented shell COM objects: <c>ShellLink</c> with <c>IShellLinkW</c> and <c>IPersistFile</c>.
/// <c>IShellLinkW::Resolve</c> is never called, so reading a shortcut never searches the disk or shows UI.
/// </summary>
internal sealed class ComShellLinkFile : IShellLinkFile
{
    private const int StgmRead = 0;
    private const uint SlgpRawPath = 0x4;
    private const int MaxPath = 32768;

    public string? ReadTarget(string shortcutPath)
    {
        var link = (IShellLinkW)new ShellLinkCoClass();
        try
        {
            ((IPersistFile)link).Load(shortcutPath, StgmRead);
            var buffer = new StringBuilder(MaxPath);
            link.GetPath(buffer, buffer.Capacity, IntPtr.Zero, SlgpRawPath);
            var raw = buffer.ToString();
            return raw.Length == 0 ? null : Environment.ExpandEnvironmentVariables(raw);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    public void Write(string shortcutPath, string targetPath, string workingDirectory, string description)
    {
        var link = (IShellLinkW)new ShellLinkCoClass();
        try
        {
            link.SetPath(targetPath);
            link.SetWorkingDirectory(workingDirectory);
            link.SetDescription(description);
            link.SetIconLocation(targetPath, 0);
            ((IPersistFile)link).Save(shortcutPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLinkCoClass
    {
    }

    // Vtable order from ShObjIdl_core.h. Every method must be declared, in order.
    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int maxPath, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int maxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int maxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int maxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCommand);
        void SetShowCmd(int showCommand);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int maxIconPath, out int iconIndex);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relativePath, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
