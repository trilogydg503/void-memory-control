"""Patch 0041: show cached/standby/modified/free readings (ADR 0002 increment 3a; no BUG).

Adds the optional MemorySnapshot.PageLists reading, fed by the new read-only PdhPageListQuery
(Windows/Memory) inside Win32MemorySampler, which now owns and disposes that query. A failed
page-list read leaves PageLists null and adds an issue; physical and commit are unaffected.
MemoryReadout and the Copy summary format the four values ("unavailable", never 0). MainWindow
adds four overview cards with automation IDs. App disposes the sampler's query on exit.
Uses the shared runner from patch 0002 (all anchors validated before any write).
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SNAPSHOT = ROOT / "src/VoidMemoryControl.Core/Memory/MemorySnapshot.cs"
SAMPLER = ROOT / "src/VoidMemoryControl.Windows/Memory/Win32MemorySampler.cs"
READOUT = ROOT / "src/VoidMemoryControl.Core/Presentation/MemoryReadout.cs"
SUMMARY = ROOT / "src/VoidMemoryControl.Core/Presentation/MemorySummary.cs"
XAML = ROOT / "src/VoidMemoryControl.App/MainWindow.xaml"
APP = ROOT / "src/VoidMemoryControl.App/App.xaml.cs"

EDITS = [
    # --- Core snapshot -------------------------------------------------------------------------
    (SNAPSHOT,
     "    public SamplingContext? SamplingContext { get; init; }\n",
     "    public SamplingContext? SamplingContext { get; init; }\n"
     "\n"
     "    /// <summary>Standby/modified/free page lists. Null when that source failed or is not collected.</summary>\n"
     "    public MemoryPageLists? PageLists { get; init; }\n"),

    # --- Windows sampler -----------------------------------------------------------------------
    (SAMPLER,
     "/// Reads system memory via <c>GlobalMemoryStatusEx</c> (physical) and <c>GetPerformanceInfo</c> (commit).\n"
     "/// Read-only. Each source fails independently and is reported as an issue, not as zero.\n"
     "/// </summary>\n"
     "public sealed class Win32MemorySampler : IMemorySampler\n"
     "{\n"
     "    private readonly IClock _clock;\n"
     "    private readonly IMemoryQuery _query;\n"
     "\n"
     "    public Win32MemorySampler(IClock clock) : this(clock, new Win32MemoryQuery()) { }\n"
     "\n"
     "    internal Win32MemorySampler(IClock clock, IMemoryQuery query)\n"
     "    {\n"
     "        ArgumentNullException.ThrowIfNull(clock);\n"
     "        ArgumentNullException.ThrowIfNull(query);\n"
     "        _clock = clock;\n"
     "        _query = query;\n"
     "    }\n",
     "/// Reads system memory via <c>GlobalMemoryStatusEx</c> (physical), <c>GetPerformanceInfo</c> (commit)\n"
     "/// and the PDH <c>\\Memory</c> page-list counters (standby/modified/free).\n"
     "/// Read-only. Each source fails independently and is reported as an issue, not as zero.\n"
     "/// Dispose it after its last <see cref=\"Sample\"/> to close the counter query.\n"
     "/// </summary>\n"
     "public sealed class Win32MemorySampler : IMemorySampler, IDisposable\n"
     "{\n"
     "    internal const string PageListsIssuePrefix = \"Cached memory unavailable (PDH \\\\Memory page-list counters): \";\n"
     "\n"
     "    private readonly IClock _clock;\n"
     "    private readonly IMemoryQuery _query;\n"
     "    private readonly IPageListQuery? _pageLists;\n"
     "\n"
     "    public Win32MemorySampler(IClock clock) : this(clock, new Win32MemoryQuery(), new PdhPageListQuery()) { }\n"
     "\n"
     "    /// <summary>Test seam without page lists: <see cref=\"MemorySnapshot.PageLists\"/> stays null and no issue is added.</summary>\n"
     "    internal Win32MemorySampler(IClock clock, IMemoryQuery query) : this(clock, query, null) { }\n"
     "\n"
     "    internal Win32MemorySampler(IClock clock, IMemoryQuery query, IPageListQuery? pageLists)\n"
     "    {\n"
     "        ArgumentNullException.ThrowIfNull(clock);\n"
     "        ArgumentNullException.ThrowIfNull(query);\n"
     "        _clock = clock;\n"
     "        _query = query;\n"
     "        _pageLists = pageLists;\n"
     "    }\n"
     "\n"
     "    public void Dispose() => _pageLists?.Dispose();\n"),
    (SAMPLER,
     "        return new MemorySnapshot(timestamp, physical, commit, issues);\n"
     "    }\n",
     "        // Read after the other two, so a slow counter query cannot delay or skew them.\n"
     "        var pageLists = ReadPageLists(issues);\n"
     "\n"
     "        return new MemorySnapshot(timestamp, physical, commit, issues) { PageLists = pageLists };\n"
     "    }\n"
     "\n"
     "    private MemoryPageLists? ReadPageLists(List<string> issues)\n"
     "    {\n"
     "        if (_pageLists is null) return null;\n"
     "        try\n"
     "        {\n"
     "            if (_pageLists.TryRead(out var standby, out var modified, out var free, out var failure))\n"
     "                return new MemoryPageLists(standby, modified, free);\n"
     "            issues.Add(PageListsIssuePrefix + failure);\n"
     "        }\n"
     "        catch (Exception ex) when (IsSourceFailure(ex))\n"
     "        {\n"
     "            issues.Add(PageListsIssuePrefix + ex.Message);\n"
     "        }\n"
     "\n"
     "        return null;\n"
     "    }\n"),

    # --- Readout -------------------------------------------------------------------------------
    (READOUT,
     "    public CommitCapacityReadout CommitCapacity { get; init; } = CommitCapacityReadout.Waiting;\n",
     "    /// <summary>Shared by the standby card tooltip and the Copy summary.</summary>\n"
     "    public const string CacheDefinition =\n"
     "        \"Standby is cached file and program data. Windows counts it as available and reuses it immediately \" +\n"
     "        \"when apps need memory, so a small Free value next to a large standby cache is normal use, not a shortage.\";\n"
     "\n"
     "    /// <summary>Names the counters behind the four page-list cards.</summary>\n"
     "    public const string PageListSource =\n"
     "        \"PDH \\\\Memory counters: Standby Cache Core + Normal Priority + Reserve Bytes, Modified Page List Bytes, \" +\n"
     "        \"Free & Zero Page List Bytes. Read just after GlobalMemoryStatusEx, so standby + free can differ slightly from Available.\";\n"
     "\n"
     "    public CommitCapacityReadout CommitCapacity { get; init; } = CommitCapacityReadout.Waiting;\n"
     "\n"
     "    /// <summary>Standby + modified (Task Manager's \"Cached\").</summary>\n"
     "    public string Cached { get; init; } = Pending;\n"
     "    public string Standby { get; init; } = Pending;\n"
     "    public string Modified { get; init; } = Pending;\n"
     "    public string Free { get; init; } = Pending;\n"),
    (READOUT,
     "        var commit = snapshot.Commit;\n"
     "        var local = TimeZoneInfo.ConvertTime(snapshot.Timestamp, zone);\n",
     "        var commit = snapshot.Commit;\n"
     "        var lists = snapshot.PageLists;\n"
     "        var local = TimeZoneInfo.ConvertTime(snapshot.Timestamp, zone);\n"),
    (READOUT,
     "            CommitCapacity = CommitCapacityReadout.From(commit, provider),\n",
     "            CommitCapacity = CommitCapacityReadout.From(commit, provider),\n"
     "            Cached = ByteFormatter.FormatOrUnavailable(lists?.CachedBytes, provider),\n"
     "            Standby = ByteFormatter.FormatOrUnavailable(lists?.StandbyBytes, provider),\n"
     "            Modified = ByteFormatter.FormatOrUnavailable(lists?.ModifiedBytes, provider),\n"
     "            Free = ByteFormatter.FormatOrUnavailable(lists?.FreeBytes, provider),\n"),

    # --- Copy summary --------------------------------------------------------------------------
    (SUMMARY,
     "            $\"Memory load (OS-reported): {values.Load}\",\n",
     "            $\"Memory load (OS-reported): {values.Load}\",\n"
     "            $\"Cached (standby + modified): {values.Cached}\",\n"
     "            $\"Standby (cache): {values.Standby}\",\n"
     "            $\"Modified: {values.Modified}\",\n"
     "            $\"Free (free + zeroed): {values.Free}\",\n"),
    (SUMMARY,
     "            $\"Source availability: physical {(snapshot.Physical is null ? \"unavailable\" : \"available\")}; commit {(snapshot.Commit is null ? \"unavailable\" : \"available\")}.\",\n",
     "            $\"Source availability: physical {(snapshot.Physical is null ? \"unavailable\" : \"available\")}; commit {(snapshot.Commit is null ? \"unavailable\" : \"available\")}.\",\n"
     "            $\"Page lists: {(snapshot.PageLists is null ? \"unavailable\" : \"available\")}.\",\n"),
    (SUMMARY,
     "            \"Available includes standby/cache memory that Windows can reclaim.\",\n",
     "            \"Page-list source: \" + MemoryReadout.PageListSource,\n"
     "            MemoryReadout.CacheDefinition,\n"),

    # --- Overview cards ------------------------------------------------------------------------
    (XAML,
     "                    <TextBlock Style=\"{StaticResource CardLabel}\" Text=\"MEMORY LOAD (OS-REPORTED)\" />\n"
     "                    <TextBlock Style=\"{StaticResource CardValue}\" Text=\"{Binding Readout.Load}\" />\n"
     "                </StackPanel>\n"
     "            </Border>\n",
     "                    <TextBlock Style=\"{StaticResource CardLabel}\" Text=\"MEMORY LOAD (OS-REPORTED)\" />\n"
     "                    <TextBlock Style=\"{StaticResource CardValue}\" Text=\"{Binding Readout.Load}\" />\n"
     "                </StackPanel>\n"
     "            </Border>\n"
     "            <Border Style=\"{StaticResource Card}\"\n"
     "                    ToolTip=\"Standby plus modified: the value Task Manager labels Cached. Mostly standby cache, which Windows reuses when apps need memory. Source: PDH \\Memory page-list counters, read just after the cards above.\">\n"
     "                <StackPanel>\n"
     "                    <TextBlock Style=\"{StaticResource CardLabel}\" Text=\"CACHED (STANDBY + MODIFIED)\" />\n"
     "                    <TextBlock Style=\"{StaticResource CardValue}\" Text=\"{Binding Readout.Cached}\"\n"
     "                               AutomationProperties.AutomationId=\"CachedValue\" />\n"
     "                </StackPanel>\n"
     "            </Border>\n"
     "            <Border Style=\"{StaticResource Card}\"\n"
     "                    ToolTip=\"{x:Static presentation:MemoryReadout.CacheDefinition}\">\n"
     "                <StackPanel>\n"
     "                    <TextBlock Style=\"{StaticResource CardLabel}\" Text=\"STANDBY (CACHE)\" />\n"
     "                    <TextBlock Style=\"{StaticResource CardValue}\" Text=\"{Binding Readout.Standby}\"\n"
     "                               AutomationProperties.AutomationId=\"StandbyValue\" />\n"
     "                </StackPanel>\n"
     "            </Border>\n"
     "            <Border Style=\"{StaticResource Card}\"\n"
     "                    ToolTip=\"Changed pages waiting to be written to disk before their RAM can be reused. Counted in In use, not in Available. Source: PDH \\Memory\\Modified Page List Bytes.\">\n"
     "                <StackPanel>\n"
     "                    <TextBlock Style=\"{StaticResource CardLabel}\" Text=\"MODIFIED\" />\n"
     "                    <TextBlock Style=\"{StaticResource CardValue}\" Text=\"{Binding Readout.Modified}\"\n"
     "                               AutomationProperties.AutomationId=\"ModifiedValue\" />\n"
     "                </StackPanel>\n"
     "            </Border>\n"
     "            <Border Style=\"{StaticResource Card}\"\n"
     "                    ToolTip=\"Free and zeroed pages that hold no data. A small value is normal: Windows keeps otherwise unused RAM as standby cache. Source: PDH \\Memory\\Free &amp; Zero Page List Bytes.\">\n"
     "                <StackPanel>\n"
     "                    <TextBlock Style=\"{StaticResource CardLabel}\" Text=\"FREE\" />\n"
     "                    <TextBlock Style=\"{StaticResource CardValue}\" Text=\"{Binding Readout.Free}\"\n"
     "                               AutomationProperties.AutomationId=\"FreeValue\" />\n"
     "                </StackPanel>\n"
     "            </Border>\n"),

    # --- Composition root ----------------------------------------------------------------------
    (APP,
     "    private PeriodicSampler? _sampler;\n",
     "    private PeriodicSampler? _sampler;\n"
     "    private Win32MemorySampler? _memorySource;\n"),
    (APP,
     "        var sampler = new PeriodicSampler(new Win32MemorySampler(SystemClock.Instance),\n",
     "        var memorySource = new Win32MemorySampler(SystemClock.Instance);\n"
     "        _memorySource = memorySource;\n"
     "        var sampler = new PeriodicSampler(memorySource,\n"),
    (APP,
     "        _sampler?.DisposeAsync().AsTask().GetAwaiter().GetResult();\n",
     "        _sampler?.DisposeAsync().AsTask().GetAwaiter().GetResult();\n"
     "        _memorySource?.Dispose(); // After the loop has stopped: closes the page-list counter query.\n"),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
