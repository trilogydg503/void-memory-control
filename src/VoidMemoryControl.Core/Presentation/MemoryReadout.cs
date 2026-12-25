using System.Globalization;
using VoidMemoryControl.Core.Formatting;
using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Core.Presentation;

/// <summary>Display strings for the overview cards. Missing sources read "unavailable", never 0.</summary>
public sealed record MemoryReadout(
    string Total,
    string InUse,
    string Available,
    string Load,
    string CommitUsed,
    string CommitLimit,
    string LastSample,
    string Status)
{
    /// <summary>Checked against Task Manager on 2026-11-23; shared by the In use tooltip and Copy summary.</summary>
    public const string InUseDefinition =
        "In use = total minus available, from GlobalMemoryStatusEx. " +
        "It includes modified pages (changed data waiting to be written to disk before reuse). " +
        "Task Manager shows modified memory separately, so its In use is lower by that amount.";

    /// <summary>Shared by the standby card tooltip and the Copy summary.</summary>
    public const string CacheDefinition =
        "Standby is cached file and program data. Windows counts it as available and reuses it immediately " +
        "when apps need memory, so a small Free value next to a large standby cache is normal use, not a shortage.";

    /// <summary>Names the counters behind the four page-list cards.</summary>
    public const string PageListSource =
        "PDH \\Memory counters: Standby Cache Core + Normal Priority + Reserve Bytes, Modified Page List Bytes, " +
        "Free & Zero Page List Bytes. Read just after GlobalMemoryStatusEx, so standby + free can differ slightly from Available.";

    public CommitCapacityReadout CommitCapacity { get; init; } = CommitCapacityReadout.Waiting;

    /// <summary>Standby + modified (Task Manager's "Cached").</summary>
    public string Cached { get; init; } = Pending;
    public string Standby { get; init; } = Pending;
    public string Modified { get; init; } = Pending;
    public string Free { get; init; } = Pending;

    private const string Pending = "…";

    public static MemoryReadout Waiting { get; } =
        new(Pending, Pending, Pending, Pending, Pending, Pending, "waiting for first sample", string.Empty);

    public static MemoryReadout From(MemorySnapshot snapshot, TimeZoneInfo? zone = null, IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        zone ??= TimeZoneInfo.Local;
        provider ??= CultureInfo.CurrentCulture;

        var physical = snapshot.Physical;
        var commit = snapshot.Commit;
        var lists = snapshot.PageLists;
        var local = TimeZoneInfo.ConvertTime(snapshot.Timestamp, zone);

        return new MemoryReadout(
            Total: ByteFormatter.FormatOrUnavailable(physical?.TotalBytes, provider),
            InUse: ByteFormatter.FormatOrUnavailable(physical?.InUseBytes, provider),
            Available: ByteFormatter.FormatOrUnavailable(physical?.AvailableBytes, provider),
            Load: physical is null ? ByteFormatter.Unavailable : physical.LoadPercent.ToString(provider) + " %",
            CommitUsed: ByteFormatter.FormatOrUnavailable(commit?.UsedBytes, provider),
            CommitLimit: ByteFormatter.FormatOrUnavailable(commit?.LimitBytes, provider),
            LastSample: local.ToString("HH:mm:ss", provider),
            Status: string.Join(Environment.NewLine, snapshot.Issues))
        {
            CommitCapacity = CommitCapacityReadout.From(commit, provider),
            Cached = ByteFormatter.FormatOrUnavailable(lists?.CachedBytes, provider),
            Standby = ByteFormatter.FormatOrUnavailable(lists?.StandbyBytes, provider),
            Modified = ByteFormatter.FormatOrUnavailable(lists?.ModifiedBytes, provider),
            Free = ByteFormatter.FormatOrUnavailable(lists?.FreeBytes, provider),
        };
    }
}
