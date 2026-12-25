# ADR 0002 — Phase 2: explainable insights

- Status: **Accepted** 2026-11-25 by Claude Code (final authority, CLAUDE.md §0) for the principles and increment order. The thresholds below are **provisional** until the operator reviews the insights UI.
- Date: 2026-11-25
- Scope source: AGENTS.md §2 Phase 2, §3 invariants 2 and 6.

## Context

Phase 1 (v0.1.0) shows honest readings. Phase 2 adds explanations: sustained high commit, low available memory, rapid per-process growth, heavy pressure and normal cached use. It also adds a per-process trend view and an opt-in export. The risk is the "RAM booster" trap: a scary number, a health score, or a leak verdict from one snapshot.

## Decision: insight principles

1. **Evidence, not scores.** An insight names the card/chart that shows the same readings, the source API, the threshold, and the run it is based on: first and latest reading, count, lowest, highest and latest value. No health percentage, grade or savings estimate.
2. **Sustained, never one reading.** A rule fires only when every reading in one continuous run ending at the newest reading meets the condition, and the run lasts at least the sustained duration with a minimum reading count (at least 2, default 3). A single dip resets the run, because the rule is meant to avoid false alarms rather than catch everything.
3. **Same continuity as the charts.** `HistoryContinuity` is the single segment rule: explicit boundaries (interval change, pause), reversed or duplicate time, and gaps over 2.5 intervals break a run. An insight's run is therefore one unbroken chart segment. Missing or inconsistent readings end a run and are never read as zero.
4. **Current state only.** No insight is reported once the newest reading stops meeting the condition. There is no history of past alerts, notification, sound or persistence.
5. **Stated uncertainty.** Every insight says it is based only on this session's readings, does not identify the responsible app, and is not a leak diagnosis. A test rejects boost or health wording ("freed", "optimize", "boost", "health", "saving", "clean", "kill", "fix").
6. **Pure Core.** Rules are static functions over `MemoryHistoryPoint` copies. They use no clock, timers, state, process data or Win32. Text is fixed per kind and the numbers are kept separately, so presentation formats them per culture.
7. **No actions.** Insights never suggest closing, trimming or purging anything. Process actions remain Phase 3.

## Provisional thresholds (VMC heuristics, not Windows-defined limits)

| Rule | Default | Why |
|---|---|---|
| Sustained high commit | used / current limit ≥ 90% | Near the limit, allocations can fail unless a pagefile can grow. 90% leaves visible headroom before that point. |
| Sustained low available | available / total ≤ 10% | Little room for the OS to satisfy new demand without paging or compression. |
| Normal cached use (note) | free / total ≤ 10% **and** standby / total ≥ 25%, every reading | Explains the usual "RAM looks full" case: little Free because Windows keeps unused RAM as standby cache. 25% standby means at least a quarter of RAM is reusable cache, so available can't be low at the same time. Page lists come from PDH and total from `GlobalMemoryStatusEx`; a reading whose parts exceed total is treated as inconsistent. |
| Sustained duration | 60 s, from first to latest reading | Longer than ordinary bursts. Reachable within the 300-reading history at every 1/2/5 s cadence. |
| Minimum readings | 3 | Rules out two readings straddling a long interval. |

## Increment order (each one small, tested, committed)

1. **Done 2026-11-25.** Core insight model and evaluator for sustained high commit and sustained low available, `HistoryContinuity` extraction, and synthetic tests. No UI.
2. **Done 2026-11-25.** Insights panel (AGENTS §5 bottom area): read-only list fed from the history copy the view model already keeps, evidence formatted per culture, tooltips, and UI Automation IDs. States: waiting, collecting, unavailable, no insight right now, active. The operator kept the default thresholds on 2026-11-25 ("stick with current thresholds for now"). On-screen wording and legibility review is pending.
3. Cached/standby/modified readings (counters already verified by `Compare-VmcMemory.ps1`) → overview cards and the "normal cached use" explanation. Insight 3 is deferred until then: without standby/cache readings VMC cannot tell high cache from high demand.
   - 3a. **Done 2026-11-25.** PDH page-list source (`PdhPageListQuery`, read-only, local, English counter names), `MemorySnapshot.PageLists`, Cached/Standby/Modified/Free cards, Copy summary lines, and the static cache explanation. On-screen review is pending.
   - 3b. **Done 2026-11-25.** `NormalCacheUse` note: `MemoryHistoryPoint` keeps standby/free bytes, and the rule uses the same sustained-run and continuity rules. Its tone is reassurance only: it is labeled a note, has a teal accent instead of amber, and lists after the cautions. The thresholds below are provisional and await operator review.
4. **Done 2026-11-25.** Bounded per-process history keyed by PID + creation time → per-process trend view (4a/4b) and a "rapid growth" insight with strong caveats (4c; growth is not a leak).
5. **Done 2026-11-25.** Opt-in CSV/JSON export: explicit Save dialog, privacy notice (names and paths can be sensitive), no automatic or background export. See "Step 5 design" below.

## Step 4 design (2026-11-25)

**4a/4b: per-process history and trend view** (no insight yet). **Done 2026-11-25** (patches 0045/0046); on-screen review pending.
- **Identity.** Keyed by `ProcessIdentity` (PID + creation time). A reading without a creation time is never tracked, because a reused PID must not continue another process's line. Only timestamps, working set and private bytes are kept: no names, paths or issues.
- **Bounds.** `ProcessHistory` keeps up to 60 readings per identity, which is 5 minutes at the 5 s inventory cadence, in a per-identity ring. It tracks at most 1,024 identities.
  - After a complete capture (no collection-level issues), identities missing from it are dropped as exited.
  - A partial capture drops nothing, and it never proves a process ended.
  - Over the cap, the least recently seen identities are dropped first.
  - Worst case is about 2 MiB. Everything is in memory for the session only.
- **Continuity.** A process reading continues the previous one unless its time is equal or earlier, or the gap exceeds 2.5 × the 5 s refresh interval (12.5 s). This is the same rule as `HistoryContinuity`, at the inventory cadence. A missing value breaks the line, and nothing is interpolated.
- **View.** Selected-process details show the private bytes of that identity over the last 5 minutes.
  - The chart is **auto-scaled to the process's own range**, with the low and high values printed. A caption warns that auto-scaling makes small changes look large.
  - A text summary covers the latest continuous run: duration, readings, first → latest, signed change, lowest and highest.
  - Private bytes are used because they are commit charged to that process. Working set rises and falls with trimming and shared pages.
- No process data enters Copy summary, logs or files.

**4c: "rapid growth" insight.** **Done 2026-11-25** (patch 0050); thresholds provisional, on-screen review pending.
- Same principles as above: sustained over one continuous run ending at the newest capture; current state only; no action suggested.
- Rule (`ProcessGrowthEvaluator`, `ProcessGrowthThresholds`): one identity's private bytes rose **≥ 512 MiB and ≥ 50 %** from the first to the latest reading of a continuous run of **≥ 3 minutes** (at least 3 readings). The latest reading must be within 10 % of the run's highest, so a spike that already fell back does not count. Show at most 3 processes, largest rise first, plus how many more qualified.
  - A run must end at the newest capture, so a process missing from it is never reported.
  - A missing value or a gap over 12.5 s starts a new run.
  - A reading without a creation time is never evaluated.
- Presentation: one amber caution, `MemoryInsightKind.RapidProcessGrowth`, ordered after the system cautions and before the cache note. Evidence per process: name and PID, first → latest, rise in bytes and percent, duration, readings, start time and highest.
- Wiring: `ProcessTableViewModel` evaluates after each new capture on the UI thread, over the same `ProcessHistory`. `MainViewModel` merges the result on each RAM reading and whenever `Growth` changes.
- Wording says: growth is not a leak (caches, documents and tabs grow on purpose); based on this session only; private bytes only; VMC takes no action on any process. A test rejects action and verdict words ("close", "end task", "terminate", "should", "leaking").

## Step 5 design (2026-11-25)

Operator decision: "both, csv and json, paths off by default".
- **Two exports**, each through the standard Save dialog, which offers CSV or JSON:
  - "Export system history…": this session's retained readings, up to 300. It holds no process data.
  - "Export processes…": every process in the latest capture, not only the filtered rows, sorted by PID.
  - Two files rather than one, because one CSV file holds one table.
- **Privacy.**
  - "Include executable paths in process exports" is off at every launch and never saved. Without it, a process export has no path column or field at all.
  - The card states that names and PIDs can show what you run, that paths can include the user name, and that nothing is uploaded.
  - Copy summary, logs and settings are unchanged.
- **Only on click, only where chosen.** VMC writes nothing unless the user clicks and picks a file in the dialog. Windows asks before replacing an existing file.
  - `FileExportWriter` writes a hidden temporary file in the same folder, then moves it over the target. A failure leaves an existing file intact and deletes the temporary file.
  - Nothing is written anywhere else, and VMC keeps no copy or recent-file list.
- **Formats** (`ExportDocuments`, pure, culture-invariant, format version 1):
  - Raw byte counts and ISO 8601 timestamps with offset.
  - Unavailable values are empty (CSV) or null (JSON), never zero.
  - History rows carry `starts_segment`, using the same continuity rule as the charts.
  - JSON adds a header: format name, version, export time, definition notes. Process JSON also carries the capture time, `includesExecutablePaths` and capture-level issues.
  - CSV is RFC 4180 with CRLF and a UTF-8 BOM. A text cell starting with `= + - @` or a tab gets a leading `'`, so a spreadsheet does not run a crafted process name as a formula.
- **Threading.** The document is built on the UI thread from the current copies, after the dialog closes, so it holds the newest data. The write runs asynchronously. Only one export runs at a time.

"Heavy pressure" is not a separate rule yet. High commit plus low available both show at once when both hold.

## Consequences

- Charts and insights cannot disagree on continuity. The timeline refactor (patch 0036) is behavior-preserving and guarded by the existing timeline tests.
- At 5 s sampling the 60 s rule needs 13 readings. A run longer than the five-minute chart window can be reported, because the ring may retain older readings at slower cadences. The evidence states its first reading time.
- Threshold changes are a product decision for the operator; they are values in `MemoryInsightThresholds`, not settings. No persistence is added.
