using System.ComponentModel;
using System.Runtime.InteropServices;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Time;

namespace VoidMemoryControl.Windows.Memory;

/// <summary>
/// Reads system memory via <c>GlobalMemoryStatusEx</c> (physical), <c>GetPerformanceInfo</c> (commit)
/// and the PDH <c>\Memory</c> page-list counters (standby/modified/free).
/// Read-only. Each source fails independently and is reported as an issue, not as zero.
/// Dispose it after its last <see cref="Sample"/> to close the counter query.
/// </summary>
public sealed class Win32MemorySampler : IMemorySampler, IDisposable
{
    internal const string PageListsIssuePrefix = "Cached memory unavailable (PDH \\Memory page-list counters): ";

    private readonly IClock _clock;
    private readonly IMemoryQuery _query;
    private readonly IPageListQuery? _pageLists;

    public Win32MemorySampler(IClock clock) : this(clock, new Win32MemoryQuery(), new PdhPageListQuery()) { }

    /// <summary>Test seam without page lists: <see cref="MemorySnapshot.PageLists"/> stays null and no issue is added.</summary>
    internal Win32MemorySampler(IClock clock, IMemoryQuery query) : this(clock, query, null) { }

    internal Win32MemorySampler(IClock clock, IMemoryQuery query, IPageListQuery? pageLists)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(query);
        _clock = clock;
        _query = query;
        _pageLists = pageLists;
    }

    public void Dispose() => _pageLists?.Dispose();

    public MemorySnapshot Sample()
    {
        var timestamp = _clock.UtcNow;
        var issues = new List<string>();

        PhysicalMemory? physical = null;
        try
        {
            physical = ReadPhysical();
        }
        catch (Exception ex) when (IsSourceFailure(ex))
        {
            issues.Add($"Physical memory unavailable (GlobalMemoryStatusEx): {ex.Message}");
        }

        CommitCharge? commit = null;
        try
        {
            commit = ReadCommit();
        }
        catch (Exception ex) when (IsSourceFailure(ex))
        {
            issues.Add($"Commit charge unavailable (GetPerformanceInfo): {ex.Message}");
        }

        // Read after the other two, so a slow counter query cannot delay or skew them.
        var pageLists = ReadPageLists(issues);

        return new MemorySnapshot(timestamp, physical, commit, issues) { PageLists = pageLists };
    }

    private MemoryPageLists? ReadPageLists(List<string> issues)
    {
        if (_pageLists is null) return null;
        try
        {
            if (_pageLists.TryRead(out var standby, out var modified, out var free, out var failure))
                return new MemoryPageLists(standby, modified, free);
            issues.Add(PageListsIssuePrefix + failure);
        }
        catch (Exception ex) when (IsSourceFailure(ex))
        {
            issues.Add(PageListsIssuePrefix + ex.Message);
        }

        return null;
    }

    private PhysicalMemory ReadPhysical()
    {
        var status = new NativeMethods.MemoryStatusEx
        {
            Length = (uint)Marshal.SizeOf<NativeMethods.MemoryStatusEx>(),
        };

        if (!_query.TryReadPhysical(ref status, out var errorCode))
        {
            throw new Win32Exception(errorCode);
        }

        return new PhysicalMemory(status.TotalPhys, status.AvailPhys, status.MemoryLoad);
    }

    private CommitCharge ReadCommit()
    {
        var size = (uint)Marshal.SizeOf<NativeMethods.PerformanceInformation>();
        var info = new NativeMethods.PerformanceInformation { Size = size };

        if (!_query.TryReadCommit(ref info, size, out var errorCode))
        {
            throw new Win32Exception(errorCode);
        }

        return CommitCharge.FromPages(info.CommitTotal, info.CommitLimit, info.PageSize);
    }

    private static bool IsSourceFailure(Exception ex) =>
        ex is Win32Exception
            or ArgumentException
            or OverflowException
            or DllNotFoundException
            or EntryPointNotFoundException;
}
