using System.Globalization;
using VoidMemoryControl.Core.Formatting;
using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Core.Presentation;

/// <summary>Capacity derived from one commit reading; no thresholds, history or OS access.</summary>
public sealed record CommitCapacityReadout(string Utilization, string Headroom, string Status)
{
    public const string UtilizationDefinition =
        "Commit used / current commit limit x 100, rounded to one decimal place. " +
        "Source: GetPerformanceInfo (CommitTotal / CommitLimit).";

    public const string HeadroomDefinition =
        "Current commit limit minus commit used, in IEC units. " +
        "Source: GetPerformanceInfo ((CommitLimit - CommitTotal) x PageSize). " +
        "This is commit capacity, not available physical RAM.";

    public const string PagefileContext =
        "Commit is memory Windows promises to back with RAM or pagefiles. " +
        "The current limit can change, including when pagefiles grow. " +
        "Headroom is capacity below that limit, not available physical RAM. " +
        "Pagefile size and occupancy are not collected.";

    public static CommitCapacityReadout Waiting { get; } = new("…", "…", string.Empty);

    public static CommitCapacityReadout From(CommitCharge? commit, IFormatProvider? provider = null)
    {
        if (commit is null)
            return new(ByteFormatter.Unavailable, ByteFormatter.Unavailable,
                "Commit capacity unavailable: no commit reading for this sample.");

        // Preserve the original used/limit cards. Do not clamp, wrap or invent capacity
        // when a changing/invalid source reports used above its current limit.
        if (commit.UsedBytes > commit.LimitBytes)
            return new(ByteFormatter.Unavailable, ByteFormatter.Unavailable,
                "Commit capacity unavailable: used exceeds the current limit in this sample.");

        provider ??= CultureInfo.CurrentCulture;
        // Decimal arithmetic preserves all ulong bytes and avoids integer multiplication overflow.
        var utilization = (decimal)commit.UsedBytes * 100m / commit.LimitBytes;
        var headroom = commit.LimitBytes - commit.UsedBytes;
        return new(utilization.ToString("0.0", provider) + " %",
            ByteFormatter.Format(headroom, provider), string.Empty);
    }
}
