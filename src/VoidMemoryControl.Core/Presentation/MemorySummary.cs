using System.Globalization;
using VoidMemoryControl.Core.Memory;

namespace VoidMemoryControl.Core.Presentation;

/// <summary>System-only, bounded text summary. No process inventory or raw diagnostic messages are accepted.</summary>
public static class MemorySummary
{
    public static string Format(MemorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        // Do not even format raw diagnostic strings as part of a copied summary.
        var values = MemoryReadout.From(snapshot with { Issues = [] }, TimeZoneInfo.Utc, CultureInfo.InvariantCulture);
        return string.Join(Environment.NewLine,
            "VOID MEMORY CONTROL — system memory snapshot (read-only)",
            $"Sample time (UTC): {snapshot.Timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)}",
            "Values are the last displayed sample; copying does not take a fresh reading.",
            "Units: IEC (1 GiB = 1024 MiB).",
            "",
            $"Total physical: {values.Total}",
            $"In use (total minus available): {values.InUse}",
            $"Available: {values.Available}",
            $"Memory load (OS-reported): {values.Load}",
            $"Cached (standby + modified): {values.Cached}",
            $"Standby (cache): {values.Standby}",
            $"Modified: {values.Modified}",
            $"Free (free + zeroed): {values.Free}",
            $"Commit used: {values.CommitUsed}",
            $"Commit limit: {values.CommitLimit}",
            $"Commit utilization (derived): {values.CommitCapacity.Utilization}",
            $"Commit headroom (current limit minus used): {values.CommitCapacity.Headroom}",
            values.CommitCapacity.Status,
            $"Source availability: physical {(snapshot.Physical is null ? "unavailable" : "available")}; commit {(snapshot.Commit is null ? "unavailable" : "available")}.",
            $"Page lists: {(snapshot.PageLists is null ? "unavailable" : "available")}.",
            "",
            "Physical/load source: GlobalMemoryStatusEx (ullTotalPhys, ullAvailPhys, dwMemoryLoad).",
            "Commit source: GetPerformanceInfo (CommitTotal and CommitLimit multiplied by PageSize).",
            "Page-list source: " + MemoryReadout.PageListSource,
            MemoryReadout.CacheDefinition,
            MemoryReadout.InUseDefinition,
            "Commit utilization = used / current limit x 100 (rounded to one decimal place).",
            CommitCapacityReadout.PagefileContext,
            "High RAM usage alone does not establish a performance problem.");
    }
}
