using System.Runtime.InteropServices;

namespace VoidMemoryControl.Windows.Memory;

/// <summary>Query-only adapter; capture the native error immediately after the failed call.</summary>
internal sealed class Win32MemoryQuery : IMemoryQuery
{
    public bool TryReadPhysical(ref NativeMethods.MemoryStatusEx status, out int errorCode)
    {
        var success = NativeMethods.GlobalMemoryStatusEx(ref status);
        errorCode = success ? 0 : Marshal.GetLastPInvokeError();
        return success;
    }

    public bool TryReadCommit(ref NativeMethods.PerformanceInformation info, uint size, out int errorCode)
    {
        var success = NativeMethods.GetPerformanceInfo(ref info, size);
        errorCode = success ? 0 : Marshal.GetLastPInvokeError();
        return success;
    }
}
