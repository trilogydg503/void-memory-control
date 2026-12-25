using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace VoidMemoryControl.Windows.Memory;

/// <summary>Internal page-list seam. Returns bytes, or false with a short reason that names no user data.</summary>
internal interface IPageListQuery : IDisposable
{
    bool TryRead(out ulong standbyBytes, out ulong modifiedBytes, out ulong freeBytes, out string failure);
}

/// <summary>
/// Reads the local <c>\Memory</c> page-list counters through PDH: one real-time query on this machine,
/// English counter names (locale-independent), opened on first use and kept for the sampler's lifetime.
/// Query-only. Any failure closes the query, so the next reading starts fresh instead of reusing
/// stale handles. Calls are serialized; the sampler never overlaps them anyway.
/// </summary>
internal sealed class PdhPageListQuery : IPageListQuery
{
    internal static readonly IReadOnlyList<string> StandbyCounters =
    [
        @"\Memory\Standby Cache Core Bytes",
        @"\Memory\Standby Cache Normal Priority Bytes",
        @"\Memory\Standby Cache Reserve Bytes",
    ];

    internal const string ModifiedCounter = @"\Memory\Modified Page List Bytes";
    internal const string FreeCounter = @"\Memory\Free & Zero Page List Bytes";

    private readonly object _gate = new();
    private readonly IReadOnlyList<string> _standbyPaths;
    private readonly string _modifiedPath;
    private readonly string _freePath;
    private PdhQueryHandle? _query;
    private nint[] _standby = [];
    private nint _modified;
    private nint _free;
    private bool _disposed;

    public PdhPageListQuery() : this(StandbyCounters, ModifiedCounter, FreeCounter) { }

    /// <summary>Test seam: lets a test name a counter that does not exist to exercise the failure path.</summary>
    internal PdhPageListQuery(IReadOnlyList<string> standbyPaths, string modifiedPath, string freePath)
    {
        ArgumentNullException.ThrowIfNull(standbyPaths);
        ArgumentException.ThrowIfNullOrEmpty(modifiedPath);
        ArgumentException.ThrowIfNullOrEmpty(freePath);
        if (standbyPaths.Count == 0) throw new ArgumentException("At least one standby counter is required.", nameof(standbyPaths));
        _standbyPaths = standbyPaths;
        _modifiedPath = modifiedPath;
        _freePath = freePath;
    }

    /// <summary>True while a query handle is held. For tests of the close-on-failure rule.</summary>
    internal bool IsOpen
    {
        get { lock (_gate) return _query is not null; }
    }

    public bool TryRead(out ulong standbyBytes, out ulong modifiedBytes, out ulong freeBytes, out string failure)
    {
        standbyBytes = modifiedBytes = freeBytes = 0;
        lock (_gate)
        {
            if (_disposed)
            {
                failure = "the counter query is closed.";
                return false;
            }

            if (!TryReadOpen(out var standby, out var modified, out var free, out failure))
            {
                Close();
                return false;
            }

            standbyBytes = standby;
            modifiedBytes = modified;
            freeBytes = free;
            return true;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Close();
        }
    }

    private bool TryReadOpen(out ulong standby, out ulong modified, out ulong free, out string failure)
    {
        standby = modified = free = 0;
        if (_query is null && !TryOpen(out failure)) return false;

        var status = PdhNativeMethods.PdhCollectQueryData(_query!);
        if (status != PdhNativeMethods.ErrorSuccess)
        {
            failure = Describe("PdhCollectQueryData", status);
            return false;
        }

        for (var i = 0; i < _standby.Length; i++)
        {
            if (!TryValue(_standby[i], _standbyPaths[i], out var part, out failure)) return false;
            if (ulong.MaxValue - standby < part)
            {
                failure = "standby counters overflowed.";
                return false;
            }

            standby += part;
        }

        return TryValue(_modified, _modifiedPath, out modified, out failure)
            && TryValue(_free, _freePath, out free, out failure);
    }

    private bool TryOpen(out string failure)
    {
        var status = PdhNativeMethods.PdhOpenQueryW(null, 0, out var query);
        if (status != PdhNativeMethods.ErrorSuccess)
        {
            query.Dispose();
            failure = Describe("PdhOpenQuery", status);
            return false;
        }

        _query = query;
        var standby = new nint[_standbyPaths.Count];
        for (var i = 0; i < standby.Length; i++)
        {
            if (!TryAdd(_standbyPaths[i], out standby[i], out failure)) return false;
        }

        if (!TryAdd(_modifiedPath, out var modified, out failure) || !TryAdd(_freePath, out var free, out failure))
            return false;

        _standby = standby;
        _modified = modified;
        _free = free;
        failure = string.Empty;
        return true;
    }

    private bool TryAdd(string path, out nint counter, out string failure)
    {
        var status = PdhNativeMethods.PdhAddEnglishCounterW(_query!, path, 0, out counter);
        failure = status == PdhNativeMethods.ErrorSuccess ? string.Empty : Describe($"adding {path}", status);
        return status == PdhNativeMethods.ErrorSuccess;
    }

    private static bool TryValue(nint counter, string path, out ulong bytes, out string failure)
    {
        bytes = 0;
        var status = PdhNativeMethods.PdhGetFormattedCounterValue(
            counter, PdhNativeMethods.FormatLarge | PdhNativeMethods.FormatNoScale, out _, out var value);
        if (status != PdhNativeMethods.ErrorSuccess)
        {
            failure = Describe($"reading {path}", status);
            return false;
        }

        if (value.CStatus is not (PdhNativeMethods.CStatusValidData or PdhNativeMethods.CStatusNewData))
        {
            failure = Describe($"reading {path} (counter status)", value.CStatus);
            return false;
        }

        if (value.LargeValue < 0)
        {
            failure = $"{path} reported a negative size.";
            return false;
        }

        bytes = (ulong)value.LargeValue;
        failure = string.Empty;
        return true;
    }

    private void Close()
    {
        _query?.Dispose(); // Closing the query also frees its counters.
        _query = null;
        _standby = [];
        _modified = _free = 0;
    }

    private static string Describe(string step, uint status) => $"{step} returned PDH status 0x{status:X8}.";
}

/// <summary>PDH query handle; <c>PdhCloseQuery</c> releases it and every counter added to it.</summary>
internal sealed class PdhQueryHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    public PdhQueryHandle() : base(ownsHandle: true) { }

    protected override bool ReleaseHandle() => PdhNativeMethods.PdhCloseQuery(handle) == PdhNativeMethods.ErrorSuccess;
}

/// <summary>Read-only PDH calls (pdh.h). No data source means the local machine's real-time data.</summary>
internal static class PdhNativeMethods
{
    internal const uint ErrorSuccess = 0;
    internal const uint CStatusValidData = 0x00000000;
    internal const uint CStatusNewData = 0x00000001;
    internal const uint FormatLarge = 0x00000400;
    internal const uint FormatNoScale = 0x00001000;

    /// <summary>PDH_FMT_COUNTERVALUE: a DWORD status, then an 8-byte-aligned union. Only the LONGLONG member is read.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    internal struct PdhFmtCounterValue
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public long LargeValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern uint PdhOpenQueryW(string? dataSource, nint userData, out PdhQueryHandle query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern uint PdhAddEnglishCounterW(PdhQueryHandle query, string fullCounterPath, nint userData, out nint counter);

    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern uint PdhCollectQueryData(PdhQueryHandle query);

    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern uint PdhGetFormattedCounterValue(nint counter, uint format, out uint type, out PdhFmtCounterValue value);

    [DllImport("pdh.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static extern uint PdhCloseQuery(nint query);
}
