namespace VoidMemoryControl.Windows.Memory;

/// <summary>Internal native-query seam. Buffers use Win32 units; errors belong to each call.</summary>
internal interface IMemoryQuery
{
    bool TryReadPhysical(ref NativeMethods.MemoryStatusEx status, out int errorCode);
    bool TryReadCommit(ref NativeMethods.PerformanceInformation info, uint size, out int errorCode);
}
