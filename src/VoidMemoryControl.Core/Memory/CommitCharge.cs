namespace VoidMemoryControl.Core.Memory;

/// <summary>
/// System commit charge, as reported by <c>GetPerformanceInfo</c>. All sizes in bytes.
/// Commit is memory the OS has promised to back with RAM or pagefile. It is not physical use.
/// </summary>
public sealed record CommitCharge
{
    public CommitCharge(ulong usedBytes, ulong limitBytes)
    {
        if (limitBytes == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limitBytes), "Commit limit must be non-zero.");
        }

        UsedBytes = usedBytes;
        LimitBytes = limitBytes;
    }

    /// <summary>Committed bytes system-wide (<c>CommitTotal</c> x <c>PageSize</c>).</summary>
    public ulong UsedBytes { get; }

    /// <summary>Current commit limit (<c>CommitLimit</c> x <c>PageSize</c>). Can grow if the pagefile expands.</summary>
    public ulong LimitBytes { get; }

    /// <summary>Converts page counts to bytes. Throws <see cref="OverflowException"/> instead of wrapping.</summary>
    public static CommitCharge FromPages(ulong usedPages, ulong limitPages, ulong pageSizeBytes)
    {
        if (pageSizeBytes == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSizeBytes), "Page size must be non-zero.");
        }

        return new CommitCharge(checked(usedPages * pageSizeBytes), checked(limitPages * pageSizeBytes));
    }
}
