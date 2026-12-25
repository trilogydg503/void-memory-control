namespace VoidMemoryControl.Windows.Processes;

/// <summary>Internal native boundary, replaced with fakes in inventory tests.</summary>
internal interface IProcessQuery
{
    IReadOnlyList<uint> EnumerateIds(CancellationToken cancellationToken);
    IProcessQueryHandle Open(uint processId);
}

/// <summary>All fields must refer to this single opened process instance, never reopen by PID.</summary>
internal interface IProcessQueryHandle : IDisposable
{
    DateTimeOffset ReadCreationTime();
    ProcessMemoryUsage ReadMemory();
    string ReadExecutablePath();
}

internal readonly record struct ProcessMemoryUsage(ulong WorkingSetBytes, ulong PrivateBytes);
