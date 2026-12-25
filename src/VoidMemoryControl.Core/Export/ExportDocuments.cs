using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Processes;

namespace VoidMemoryControl.Core.Export;

/// <summary>
/// Pure builders for the opt-in exports (ADR 0002 step 5). Values are raw byte counts and ISO 8601
/// timestamps with offset, culture-invariant. Unavailable values are empty (CSV) or null (JSON), never
/// zero. Process exports leave executable paths out unless the user asked for them.
/// </summary>
public static class ExportDocuments
{
    public const int FormatVersion = 1;
    public const string SystemHistoryFormat = "vmc-system-history";
    public const string ProcessesFormat = "vmc-processes";

    public const string PrivacyNotice =
        "Exports are written only when you click, only to the file you choose, and nothing is uploaded. " +
        "System history holds no process data. Process exports list executable names and PIDs, which can show what " +
        "you run. Executable paths, which can include your user name, are left out unless you check the box.";

    public static readonly IReadOnlyList<string> SystemHistoryNotes =
    [
        "Bytes are raw counts (1 MiB = 1048576 bytes). Empty or null means unavailable, never zero.",
        "Total, in use and available come from GlobalMemoryStatusEx; in use = total - available and includes modified pages.",
        "Commit used and limit come from GetPerformanceInfo. Standby and free come from PDH \\Memory page-list counters read just after, so parts need not add up exactly.",
        "starts_segment marks a reading after a pause, interval change or gap. Do not interpolate across it.",
        "Readings are this session's retained history only (at most 300).",
    ];

    public static readonly IReadOnlyList<string> ProcessNotes =
    [
        "One capture of the process inventory. Bytes are raw counts. Empty or null means unavailable, never zero.",
        "Working set (GetProcessMemoryInfo WorkingSetSize) includes shared pages; working sets do not add up to system RAM use.",
        "Private bytes (GetProcessMemoryInfo PrivateUsage) are private committed memory, not private working set.",
        "A PID can be reused; PID plus creation time identifies a process.",
        "Executable paths are included only when the person exporting checked the box.",
        "In CSV, a text value that starts with = + - @ or a tab is prefixed with ' so spreadsheets do not run it as a formula.",
    ];

    private static readonly string[] HistoryColumns =
    [
        "timestamp", "total_physical_bytes", "in_use_bytes", "available_bytes", "commit_used_bytes",
        "commit_limit_bytes", "standby_bytes", "free_bytes", "sampling_interval_seconds", "starts_segment",
    ];

    private static readonly JsonWriterOptions JsonOptions = new()
    {
        Indented = true,
        // Readable '+' offsets and non-ASCII names. The file is data, never embedded in HTML.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Suggested name without extension; the Save dialog adds .csv or .json.</summary>
    public static string SuggestedFileName(string kind, DateTimeOffset localTime) =>
        $"vmc-{kind}-{localTime.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";

    public static string SystemHistory(IReadOnlyList<MemoryHistoryPoint> points, DateTimeOffset exportedAt, ExportFormat format)
    {
        ArgumentNullException.ThrowIfNull(points);
        var rows = new List<HistoryRow>(points.Count);
        DateTimeOffset? previous = null;
        foreach (var point in points)
        {
            ulong? available = point is { TotalPhysicalBytes: { } total, InUseBytes: { } inUse } && inUse <= total
                ? total - inUse : null;
            rows.Add(new HistoryRow(point, available, HistoryContinuity.StartsSegment(previous, point)));
            previous = point.Timestamp;
        }

        return format == ExportFormat.Csv ? HistoryCsv(rows) : HistoryJson(rows, exportedAt);
    }

    public static string Processes(ProcessInventorySnapshot snapshot, bool includePaths, DateTimeOffset exportedAt, ExportFormat format)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var ordered = snapshot.Processes.OrderBy(process => process.ProcessId).ToArray();
        return format == ExportFormat.Csv ? ProcessCsv(ordered, includePaths) : ProcessJson(snapshot, ordered, includePaths, exportedAt);
    }

    private readonly record struct HistoryRow(MemoryHistoryPoint Point, ulong? AvailableBytes, bool StartsSegment);

    private static string HistoryCsv(IReadOnlyList<HistoryRow> rows)
    {
        var text = new StringBuilder();
        Line(text, HistoryColumns);
        foreach (var (point, available, starts) in rows)
        {
            Line(text,
            [
                Time(point.Timestamp), Number(point.TotalPhysicalBytes), Number(point.InUseBytes), Number(available),
                Number(point.CommitUsedBytes), Number(point.CommitLimitBytes), Number(point.StandbyBytes),
                Number(point.FreeBytes), Seconds(point.SamplingInterval), starts ? "true" : "false",
            ]);
        }

        return text.ToString();
    }

    private static string HistoryJson(IReadOnlyList<HistoryRow> rows, DateTimeOffset exportedAt) => Json(writer =>
    {
        Header(writer, SystemHistoryFormat, exportedAt, SystemHistoryNotes);
        writer.WriteStartArray("readings");
        foreach (var (point, available, starts) in rows)
        {
            writer.WriteStartObject();
            writer.WriteString("timestamp", Time(point.Timestamp));
            Bytes(writer, "totalPhysicalBytes", point.TotalPhysicalBytes);
            Bytes(writer, "inUseBytes", point.InUseBytes);
            Bytes(writer, "availableBytes", available);
            Bytes(writer, "commitUsedBytes", point.CommitUsedBytes);
            Bytes(writer, "commitLimitBytes", point.CommitLimitBytes);
            Bytes(writer, "standbyBytes", point.StandbyBytes);
            Bytes(writer, "freeBytes", point.FreeBytes);
            if (point.SamplingInterval is { } interval) writer.WriteNumber("samplingIntervalSeconds", interval.TotalSeconds);
            else writer.WriteNull("samplingIntervalSeconds");
            writer.WriteBoolean("startsSegment", starts);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    });

    private static string ProcessCsv(IReadOnlyList<ProcessReading> processes, bool includePaths)
    {
        var text = new StringBuilder();
        Line(text, includePaths
            ? ["pid", "executable_name", "working_set_bytes", "private_bytes", "creation_time", "executable_path", "issues"]
            : ["pid", "executable_name", "working_set_bytes", "private_bytes", "creation_time", "issues"]);
        foreach (var process in processes)
        {
            var cells = new List<string>
            {
                process.ProcessId.ToString(CultureInfo.InvariantCulture), Text(process.ExecutableName),
                Number(process.WorkingSetBytes), Number(process.PrivateBytes),
                process.CreationTime is { } created ? Time(created) : string.Empty,
            };
            if (includePaths) cells.Add(Text(process.ExecutablePath));
            cells.Add(Text(process.Issues.Count == 0 ? null : string.Join("; ", process.Issues)));
            Line(text, cells);
        }

        return text.ToString();
    }

    private static string ProcessJson(ProcessInventorySnapshot snapshot, IReadOnlyList<ProcessReading> processes,
        bool includePaths, DateTimeOffset exportedAt) => Json(writer =>
    {
        Header(writer, ProcessesFormat, exportedAt, ProcessNotes);
        writer.WriteString("capturedAt", Time(snapshot.Timestamp));
        writer.WriteBoolean("includesExecutablePaths", includePaths);
        Strings(writer, "captureIssues", snapshot.Issues);
        writer.WriteStartArray("processes");
        foreach (var process in processes)
        {
            writer.WriteStartObject();
            writer.WriteNumber("pid", process.ProcessId);
            writer.WriteString("executableName", process.ExecutableName);
            Bytes(writer, "workingSetBytes", process.WorkingSetBytes);
            Bytes(writer, "privateBytes", process.PrivateBytes);
            if (process.CreationTime is { } created) writer.WriteString("creationTime", Time(created));
            else writer.WriteNull("creationTime");
            if (includePaths) writer.WriteString("executablePath", process.ExecutablePath);
            Strings(writer, "issues", process.Issues);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    });

    private static void Header(Utf8JsonWriter writer, string format, DateTimeOffset exportedAt, IReadOnlyList<string> notes)
    {
        writer.WriteString("format", format);
        writer.WriteNumber("formatVersion", FormatVersion);
        writer.WriteString("exportedAt", Time(exportedAt));
        Strings(writer, "notes", notes);
    }

    private static string Json(Action<Utf8JsonWriter> body)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, JsonOptions))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void Bytes(Utf8JsonWriter writer, string name, ulong? value)
    {
        if (value is { } bytes) writer.WriteNumber(name, bytes);
        else writer.WriteNull(name);
    }

    private static void Strings(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values) writer.WriteStringValue(value);
        writer.WriteEndArray();
    }

    private static string Time(DateTimeOffset value) => value.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture);

    private static string Number(ulong? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static string Seconds(TimeSpan? value) => value?.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture) ?? string.Empty;

    // RFC 4180 quoting, plus a formula guard for text a spreadsheet would otherwise evaluate.
    private static string Text(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (value[0] is '=' or '+' or '-' or '@' or '\t' or '\r') value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    private static void Line(StringBuilder text, IReadOnlyList<string> cells) => text.Append(string.Join(',', cells)).Append("\r\n");
}
