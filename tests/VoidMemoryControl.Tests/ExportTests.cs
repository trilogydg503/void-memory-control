using System.Text;
using System.Text.Json;
using VoidMemoryControl.App.ViewModels;
using VoidMemoryControl.Core.Export;
using VoidMemoryControl.Core.Memory;
using VoidMemoryControl.Core.Processes;
using VoidMemoryControl.Windows.Export;

namespace VoidMemoryControl.Tests;

/// <summary>ADR 0002 step 5: opt-in export. Synthetic data; files only in a per-test temporary folder.</summary>
[TestClass]
public sealed class ExportTests
{
    private const ulong MiB = 1024 * 1024;
    private static readonly DateTimeOffset At = new(2026, 11, 25, 10, 40, 0, TimeSpan.FromHours(-8));
    private const string SecretPath = @"C:\Users\someone\AppData\Local\App\app.exe";

    // --- System history ----------------------------------------------------------------------

    [TestMethod]
    public void HistoryCsv_HasRawBytesEmptyForUnavailableAndSegmentStarts()
    {
        var csv = ExportDocuments.SystemHistory(History(), At, ExportFormat.Csv);

        var lines = csv.Split("\r\n");
        Assert.AreEqual("timestamp,total_physical_bytes,in_use_bytes,available_bytes,commit_used_bytes,commit_limit_bytes," +
            "standby_bytes,free_bytes,sampling_interval_seconds,starts_segment", lines[0]);
        Assert.AreEqual("2026-11-25T10:00:00.000-08:00,1000,600,400,500,900,300,50,1,true", lines[1]);
        Assert.AreEqual("2026-11-25T10:00:01.000-08:00,1000,,,,,,,1,false", lines[2], "Unavailable stays empty, never 0.");
        Assert.AreEqual("2026-11-25T10:00:30.000-08:00,1000,700,300,550,900,200,40,1,true", lines[3], "A 29 s gap starts a segment.");
        Assert.AreEqual(string.Empty, lines[4], "CRLF-terminated");
        Assert.HasCount(5, lines);
    }

    [TestMethod]
    public void HistoryJson_IsSelfDescribingWithNullsAndNoProcessData()
    {
        using var json = JsonDocument.Parse(ExportDocuments.SystemHistory(History(), At, ExportFormat.Json));
        var root = json.RootElement;

        Assert.AreEqual("vmc-system-history", root.GetProperty("format").GetString());
        Assert.AreEqual(1, root.GetProperty("formatVersion").GetInt32());
        Assert.AreEqual("2026-11-25T10:40:00.000-08:00", root.GetProperty("exportedAt").GetString());
        Assert.IsGreaterThanOrEqualTo(4, root.GetProperty("notes").GetArrayLength());
        var readings = root.GetProperty("readings");
        Assert.AreEqual(3, readings.GetArrayLength());
        Assert.AreEqual(400UL, readings[0].GetProperty("availableBytes").GetUInt64());
        Assert.AreEqual(1.0, readings[0].GetProperty("samplingIntervalSeconds").GetDouble());
        Assert.AreEqual(JsonValueKind.Null, readings[1].GetProperty("inUseBytes").ValueKind);
        Assert.AreEqual(JsonValueKind.Null, readings[1].GetProperty("availableBytes").ValueKind);
        Assert.IsTrue(readings[2].GetProperty("startsSegment").GetBoolean());
        var text = json.RootElement.GetRawText();
        Assert.DoesNotContain("pid", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("executable", text, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void EmptyHistory_IsValidWithHeaderOnly()
    {
        Assert.HasCount(1, ExportDocuments.SystemHistory([], At, ExportFormat.Csv).Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
        using var json = JsonDocument.Parse(ExportDocuments.SystemHistory([], At, ExportFormat.Json));
        Assert.AreEqual(0, json.RootElement.GetProperty("readings").GetArrayLength());
    }

    // --- Processes ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessCsv_LeavesPathsOutByDefaultAndSortsByPid()
    {
        var csv = ExportDocuments.Processes(Snapshot(), includePaths: false, At, ExportFormat.Csv);

        var lines = csv.Split("\r\n");
        Assert.AreEqual("pid,executable_name,working_set_bytes,private_bytes,creation_time,issues", lines[0]);
        Assert.AreEqual("4,System,,,,Executable path unavailable (Win32 error 5).", lines[1]);
        StringAssert.StartsWith(lines[2], "20,app.exe,209715200,104857600,2026-11-25T09:00:00.000-08:00,");
        Assert.DoesNotContain(SecretPath, csv);
        Assert.DoesNotContain("someone", csv);
    }

    [TestMethod]
    public void ProcessCsv_WithPathsAddsTheColumn()
    {
        var csv = ExportDocuments.Processes(Snapshot(), includePaths: true, At, ExportFormat.Csv);

        var lines = csv.Split("\r\n");
        Assert.AreEqual("pid,executable_name,working_set_bytes,private_bytes,creation_time,executable_path,issues", lines[0]);
        Assert.AreEqual($"20,app.exe,209715200,104857600,2026-11-25T09:00:00.000-08:00,{SecretPath},", lines[2]);
    }

    [TestMethod]
    public void ProcessCsv_QuotesSeparatorsAndGuardsFormulas()
    {
        var snapshot = new ProcessInventorySnapshot(At, [
            new ProcessReading(30, "=HYPERLINK(\"x\"),y.exe", 1, 2, null, "-path, with comma", ["a", "b"]),
        ], []);

        var line = ExportDocuments.Processes(snapshot, includePaths: true, At, ExportFormat.Csv).Split("\r\n")[1];

        Assert.AreEqual("30,\"'=HYPERLINK(\"\"x\"\"),y.exe\",1,2,,\"'-path, with comma\",a; b", line);
    }

    [TestMethod]
    public void ProcessJson_StatesPathChoiceAndCaptureIssues()
    {
        var withIssues = Snapshot() with { Issues = ["Process capture time budget reached; the list is partial."] };

        using var off = JsonDocument.Parse(ExportDocuments.Processes(withIssues, includePaths: false, At, ExportFormat.Json));
        using var on = JsonDocument.Parse(ExportDocuments.Processes(withIssues, includePaths: true, At, ExportFormat.Json));

        var root = off.RootElement;
        Assert.AreEqual("vmc-processes", root.GetProperty("format").GetString());
        Assert.AreEqual("2026-11-25T10:39:55.000-08:00", root.GetProperty("capturedAt").GetString());
        Assert.IsFalse(root.GetProperty("includesExecutablePaths").GetBoolean());
        Assert.AreEqual(1, root.GetProperty("captureIssues").GetArrayLength());
        var app = root.GetProperty("processes")[1];
        Assert.AreEqual(20U, app.GetProperty("pid").GetUInt32());
        Assert.AreEqual(104857600UL, app.GetProperty("privateBytes").GetUInt64());
        Assert.IsFalse(app.TryGetProperty("executablePath", out _));
        Assert.AreEqual(JsonValueKind.Null, root.GetProperty("processes")[0].GetProperty("privateBytes").ValueKind);
        Assert.DoesNotContain("someone", root.GetRawText());

        Assert.IsTrue(on.RootElement.GetProperty("includesExecutablePaths").GetBoolean());
        Assert.AreEqual(SecretPath, on.RootElement.GetProperty("processes")[1].GetProperty("executablePath").GetString());
    }

    [TestMethod]
    public void Notes_StateDefinitionsAndPrivacy()
    {
        StringAssert.Contains(ExportDocuments.PrivacyNotice, "only to the file you choose");
        StringAssert.Contains(ExportDocuments.PrivacyNotice, "left out unless you check the box");
        var notes = string.Join(' ', ExportDocuments.ProcessNotes);
        StringAssert.Contains(notes, "do not add up to system RAM use");
        StringAssert.Contains(notes, "not private working set");
        Assert.AreEqual("vmc-processes-20261125-104000", ExportDocuments.SuggestedFileName("processes", At));
    }

    // --- File writer -------------------------------------------------------------------------

    [TestMethod]
    public async Task Writer_ReplacesAtomicallyWithBomOnlyForCsvAndLeavesNoTemporaryFile()
    {
        using var folder = new TempFolder();
        var csv = Path.Combine(folder.Path, "a.csv");
        var json = Path.Combine(folder.Path, "a.json");
        File.WriteAllText(csv, "old");
        var writer = new FileExportWriter();

        await writer.WriteAsync(new ExportDestination(csv, ExportFormat.Csv), "x,é\r\n");
        await writer.WriteAsync(new ExportDestination(json, ExportFormat.Json), "{}\n");

        CollectionAssert.AreEqual(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("x,é\r\n")).ToArray(), File.ReadAllBytes(csv));
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes("{}\n"), File.ReadAllBytes(json));
        CollectionAssert.AreEquivalent(new[] { "a.csv", "a.json" }, Directory.GetFiles(folder.Path).Select(Path.GetFileName).ToArray());
    }

    [TestMethod]
    public async Task Writer_FailureLeavesTheExistingFileAndNoTemporaryFile()
    {
        using var folder = new TempFolder();
        var target = Path.Combine(folder.Path, "keep.csv");
        File.WriteAllText(target, "original");
        var writer = new FileExportWriter();

        using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.None)) // Locked: the replace must fail.
        {
            // Sharing violation (IOException) or access denied, depending on how Windows reports it.
            await Assert.ThrowsAsync<Exception>(() => writer.WriteAsync(new ExportDestination(target, ExportFormat.Csv), "new"));
        }

        Assert.AreEqual("original", File.ReadAllText(target));
        Assert.HasCount(1, Directory.GetFiles(folder.Path));
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            writer.WriteAsync(new ExportDestination(Path.Combine(folder.Path, "missing", "x.csv"), ExportFormat.Csv), "x"));
    }

    // --- View model --------------------------------------------------------------------------

    [TestMethod]
    public async Task ViewModel_PathsAreOffByDefaultAndProcessExportWritesTheChosenFile()
    {
        var (model, picker, writer) = Create(processes: Snapshot());
        Assert.IsFalse(model.IncludePaths);
        picker.Next = new ExportDestination(@"C:\Exports\p.json", ExportFormat.Json);

        await model.ExportProcessesCommand.ExecuteAsync();

        Assert.AreEqual("Export process list", picker.Titles.Single());
        Assert.AreEqual("vmc-processes-20261125-104000", picker.Names.Single());
        var (destination, content) = writer.Writes.Single();
        Assert.AreEqual(@"C:\Exports\p.json", destination.Path);
        Assert.DoesNotContain(SecretPath.Replace(@"\", @"\\"), content);
        Assert.DoesNotContain("executablePath", content);
        StringAssert.StartsWith(model.Status, "Saved p.json (JSON): 2 processes from the ");
        StringAssert.EndsWith(model.Status, " capture, without executable paths.");

        model.IncludePaths = true;
        picker.Next = new ExportDestination(@"C:\Exports\p.csv", ExportFormat.Csv);
        await model.ExportProcessesCommand.ExecuteAsync();
        StringAssert.Contains(writer.Writes[1].Content, SecretPath);
        StringAssert.EndsWith(model.Status, "with executable paths.");
    }

    [TestMethod]
    public async Task ViewModel_HistoryExportUsesTheNewestHistoryAndSaysNoProcessData()
    {
        IReadOnlyList<MemoryHistoryPoint> history = History();
        var (model, picker, writer) = Create(history: () => history);
        picker.Next = new ExportDestination(@"C:\Exports\h.csv", ExportFormat.Csv);
        picker.OnChoose = () => history = History().Take(2).ToArray(); // A reading arrived while the dialog was open.

        await model.ExportHistoryCommand.ExecuteAsync();

        Assert.HasCount(3, writer.Writes.Single().Content.Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
        Assert.AreEqual("Saved h.csv (CSV): 2 system readings, no process data.", model.Status);
    }

    [TestMethod]
    public async Task ViewModel_NoDataOrCancelWritesNothing()
    {
        var (model, picker, writer) = Create();

        await model.ExportHistoryCommand.ExecuteAsync();
        StringAssert.StartsWith(model.Status, "Nothing to export yet: no system readings.");
        await model.ExportProcessesCommand.ExecuteAsync();
        StringAssert.StartsWith(model.Status, "Nothing to export yet: no process list.");
        Assert.IsEmpty(picker.Titles, "No dialog without data.");

        var (withData, cancelPicker, cancelWriter) = Create(history: History, processes: Snapshot());
        cancelPicker.Next = null;
        await withData.ExportProcessesCommand.ExecuteAsync();
        Assert.AreEqual("Export canceled. Nothing was written.", withData.Status);
        Assert.IsEmpty(writer.Writes);
        Assert.IsEmpty(cancelWriter.Writes);
    }

    [TestMethod]
    public async Task ViewModel_WriteFailureIsShownAndCommandsReenable()
    {
        var (model, picker, writer) = Create(history: History);
        picker.Next = new ExportDestination(@"C:\Exports\h.json", ExportFormat.Json);
        writer.Failure = new UnauthorizedAccessException("Access to the path is denied.");

        await model.ExportHistoryCommand.ExecuteAsync();

        Assert.AreEqual("Export failed (UnauthorizedAccessException): Access to the path is denied. An existing file was left unchanged.",
            model.Status);
        Assert.IsTrue(model.ExportHistoryCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task ViewModel_OneExportAtATime()
    {
        var (model, picker, writer) = Create(history: History, processes: Snapshot());
        picker.Next = new ExportDestination(@"C:\Exports\h.csv", ExportFormat.Csv);
        var release = new TaskCompletionSource();
        writer.Gate = release.Task;

        var first = model.ExportHistoryCommand.ExecuteAsync();
        Assert.AreEqual("Saving…", model.Status);
        Assert.IsFalse(model.ExportHistoryCommand.CanExecute(null));
        Assert.IsFalse(model.ExportProcessesCommand.CanExecute(null));
        await model.ExportProcessesCommand.ExecuteAsync(); // Ignored while busy.
        release.SetResult();
        await first;

        Assert.HasCount(1, writer.Writes);
        Assert.IsTrue(model.ExportProcessesCommand.CanExecute(null));
    }

    [TestMethod]
    public void ViewModel_WithoutPickerOrWriterIsUnavailable()
    {
        var model = new ExportViewModel(() => History(), () => Snapshot(), null, null);

        Assert.IsFalse(model.ExportHistoryCommand.CanExecute(null));
        Assert.AreEqual("Export is unavailable in this build.", model.Status);
        Assert.IsFalse(new MainViewModel().Export.ExportProcessesCommand.CanExecute(null));
    }

    // --- Helpers -----------------------------------------------------------------------------

    private static MemoryHistoryPoint[] History()
    {
        var start = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.FromHours(-8));
        var second = TimeSpan.FromSeconds(1);
        return
        [
            new(start, 600, 1000, 500, 900, second, false, 300, 50),
            new(start.AddSeconds(1), null, 1000, null, null, second),
            new(start.AddSeconds(30), 700, 1000, 550, 900, second, false, 200, 40),
        ];
    }

    private static ProcessInventorySnapshot Snapshot() => new(At.AddSeconds(-5),
    [
        new ProcessReading(20, "app.exe", 200 * MiB, 100 * MiB, At.AddHours(-1).AddMinutes(-40), SecretPath, []),
        new ProcessReading(4, "System", null, null, null, null, ["Executable path unavailable (Win32 error 5)."]),
    ], []);

    private static (ExportViewModel Model, FakePicker Picker, FakeWriter Writer) Create(
        Func<IReadOnlyList<MemoryHistoryPoint>>? history = null, ProcessInventorySnapshot? processes = null)
    {
        var picker = new FakePicker();
        var writer = new FakeWriter();
        var model = new ExportViewModel(history ?? (() => []), () => processes, picker, writer, () => At);
        return (model, picker, writer);
    }

    private sealed class FakePicker : IExportDestinationPicker
    {
        public ExportDestination? Next { get; set; }
        public Action? OnChoose { get; set; }
        public List<string> Titles { get; } = [];
        public List<string> Names { get; } = [];

        public ExportDestination? Choose(string title, string suggestedFileName)
        {
            Titles.Add(title);
            Names.Add(suggestedFileName);
            OnChoose?.Invoke();
            return Next;
        }
    }

    private sealed class FakeWriter : IExportFileWriter
    {
        public List<(ExportDestination Destination, string Content)> Writes { get; } = [];
        public Exception? Failure { get; set; }
        public Task? Gate { get; set; }

        public async Task WriteAsync(ExportDestination destination, string content, CancellationToken cancellationToken = default)
        {
            if (Gate is { } gate) await gate;
            if (Failure is { } failure) throw failure;
            Writes.Add((destination, content));
        }
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateDirectory(
            System.IO.Path.Combine(System.IO.Path.GetTempPath(), "vmc-export-test-" + Guid.NewGuid().ToString("N"))).FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
