"""Patch 0023: inject native memory responses for failure coverage; no confirmed bug ID."""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "src/VoidMemoryControl.Windows/Memory/Win32MemorySampler.cs"
EDITS = [
    (TARGET, "public sealed class Win32MemorySampler(IClock clock) : IMemorySampler\n{",
     """public sealed class Win32MemorySampler : IMemorySampler
{
    private readonly IClock _clock;
    private readonly IMemoryQuery _query;

    public Win32MemorySampler(IClock clock) : this(clock, new Win32MemoryQuery()) { }

    internal Win32MemorySampler(IClock clock, IMemoryQuery query)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(query);
        _clock = clock;
        _query = query;
    }"""),
    (TARGET, "var timestamp = clock.UtcNow;", "var timestamp = _clock.UtcNow;"),
    (TARGET, "private static PhysicalMemory ReadPhysical()", "private PhysicalMemory ReadPhysical()"),
    (TARGET, "private static CommitCharge ReadCommit()", "private CommitCharge ReadCommit()"),
    (TARGET, """        if (!NativeMethods.GlobalMemoryStatusEx(ref status))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }""", """        if (!_query.TryReadPhysical(ref status, out var errorCode))
        {
            throw new Win32Exception(errorCode);
        }"""),
    (TARGET, """        if (!NativeMethods.GetPerformanceInfo(ref info, size))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }""", """        if (!_query.TryReadCommit(ref info, size, out var errorCode))
        {
            throw new Win32Exception(errorCode);
        }"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
