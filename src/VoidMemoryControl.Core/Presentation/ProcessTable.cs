using System.Globalization;
using VoidMemoryControl.Core.Formatting;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Core.Presentation;

public enum ProcessSortColumn { ExecutableName, ProcessId, WorkingSet, PrivateBytes, CreationTime }

/// <summary>One display row, with raw values retained for numeric sorting and identity matching.</summary>
public sealed class ProcessRowReadout(ProcessReading reading)
{
    public ProcessReading Reading { get; } = reading;
    public uint ProcessId => Reading.ProcessId;
    public string ExecutableName => Reading.ExecutableName ?? ByteFormatter.Unavailable;
    public string WorkingSet => ByteFormatter.FormatOrUnavailable(Reading.WorkingSetBytes);
    public string PrivateBytes => ByteFormatter.FormatOrUnavailable(Reading.PrivateBytes);
    public string CreationTime => Reading.CreationTime?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz",
        CultureInfo.CurrentCulture) ?? ByteFormatter.Unavailable;
    public string ExecutablePath => Reading.ExecutablePath ?? ByteFormatter.Unavailable;
    public string Status => Reading.Issues.Count == 0 ? "Available" : string.Join(Environment.NewLine, Reading.Issues);
}

/// <summary>Pure filtering/sorting. Unknown fields sort last in either direction; PID breaks ties.</summary>
public static class ProcessTable
{
    public static ProcessRowReadout[] Build(IReadOnlyList<ProcessReading> readings, string filter,
        ProcessSortColumn column, bool descending)
    {
        var query = filter.Trim();
        return readings.Where(r => query.Length == 0 ||
                r.ProcessId.ToString(CultureInfo.InvariantCulture).Contains(query, StringComparison.Ordinal) ||
                (r.ExecutableName?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(r => r, Comparer<ProcessReading>.Create((left, right) => Compare(left, right, column, descending)))
            .Select(r => new ProcessRowReadout(r)).ToArray();
    }

    private static int Compare(ProcessReading left, ProcessReading right, ProcessSortColumn column, bool descending)
    {
        var primary = column switch
        {
            ProcessSortColumn.ExecutableName => CompareNames(left.ExecutableName, right.ExecutableName, descending),
            ProcessSortColumn.ProcessId => descending ? right.ProcessId.CompareTo(left.ProcessId) : left.ProcessId.CompareTo(right.ProcessId),
            ProcessSortColumn.WorkingSet => CompareValues(left.WorkingSetBytes, right.WorkingSetBytes, descending),
            ProcessSortColumn.PrivateBytes => CompareValues(left.PrivateBytes, right.PrivateBytes, descending),
            ProcessSortColumn.CreationTime => CompareValues(left.CreationTime, right.CreationTime, descending),
            _ => throw new ArgumentOutOfRangeException(nameof(column)),
        };
        return primary != 0 ? primary : left.ProcessId.CompareTo(right.ProcessId);
    }

    private static int CompareValues<T>(T? left, T? right, bool descending) where T : struct, IComparable<T> =>
        !left.HasValue ? (right.HasValue ? 1 : 0) : !right.HasValue ? -1 :
        descending ? right.Value.CompareTo(left.Value) : left.Value.CompareTo(right.Value);

    private static int CompareNames(string? left, string? right, bool descending) =>
        left is null ? (right is null ? 0 : 1) : right is null ? -1 :
        descending ? StringComparer.OrdinalIgnoreCase.Compare(right, left) : StringComparer.OrdinalIgnoreCase.Compare(left, right);
}
