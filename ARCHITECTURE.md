# ARCHITECTURE — VOID MEMORY CONTROL

> Status: Phase 1 complete, v0.1.0 Claude Approved 2026-11-23. Phase 2 in progress (ADR 0002). **Implemented:** scaffold (§1–§2), metrics (§4), sampling/UI (§4a), history/timeline (§4b), inventory (§4c), process table/refresh (§4d), Copy summary (§4e), commit capacity (§4f), insight rules and panel (§4g), page-list readings (§4), opt-in Start with Windows (§6), `asInvoker` manifest (§5). "normal cached use" note (§4g), per-process history and selected trend (§4d). **Planned:** rapid-growth insight, export, and later phases.

## 1. Stack

C# / .NET 10 (LTS) / WPF, MVVM. SDK pinned by `global.json` (10.0.402, `latestFeature` roll-forward). Shared settings in `Directory.Build.props` (nullable on, x64 `PlatformTarget`). Rationale in `docs/adr/0001-desktop-stack.md` (Accepted).

## 2. Projects and boundaries

```
src/VoidMemoryControl.App       net10.0-windows  Views, view models, WPF clipboard adapter. No direct Win32 calls. Output: VoidMemoryControl.exe
src/VoidMemoryControl.Core      net10.0          Models, metric definitions, formatting (IEC units), insights, interfaces. No Win32.
src/VoidMemoryControl.Windows   net10.0-windows  Win32 / perf-counter implementations behind Core interfaces.
tests/VoidMemoryControl.Tests   net10.0-windows  MSTest 4.0.2 (pinned). Fakes for samplers / inventories / clock.
```

Dependency direction: `App -> Core`, `App -> Windows`, `Windows -> Core`, `Tests -> Core, Windows`. `Core` depends on nothing platform-specific. `ArchitectureTests.Core_DoesNotReferencePlatformOrUiAssemblies` enforces this.

Tests compile linked actual view-model/command sources without starting the App. `UseWPF` is now enabled for nonvisual clipboard-worker tests, linking the WPF adapter with a fake write delegate; no application window or real clipboard write occurs. Core still has no platform references. The test host requires the installed WindowsDesktop runtime, already required by the app.

## 3. Interfaces

| Interface | Purpose | Phase |
|---|---|---|
| `IMemorySampler` | System physical + commit snapshot, plus optional page lists (2026-11-25). **Implemented:** `Core/Memory/IMemorySampler.cs` → `Windows/Memory/Win32MemorySampler.cs` (disposable: owns the PDH page-list query) | 1 |
| `IProcessInventory` | **Implemented:** `Core/Processes/IProcessInventory` → `Windows/Processes/WindowsProcessInventory`; background refresh into process table | 1 |
| `IClock` | Testable time. **Implemented:** `Core/Time/IClock.cs` (`SystemClock`) | 1 |
| `ITextClipboard` | **Implemented:** asynchronous write-only boundary for an explicit Copy summary gesture; WPF adapter in App, fakes in tests | 1 |
| `IAppLog` | Local-only log, no full paths in routine entries | 3 (deferred 2026-11-23: Phase 1 surfaces errors in the UI and logs nothing; first needed for action logging) |
| `IShellIntegration` | **Implemented 2026-11-25 (startup only):** `Core/Shell/IShellIntegration` → `Windows/Shell/WindowsShellIntegration`; opt-in Startup-folder shortcut. Desktop shortcut not built (not requested) | 2 (see §6) |
| `IProcessActionService` | Graceful close / force terminate, with all guards | 3 only |

## 4. Metric sources (implemented; reads verified on real Windows 11, not yet compared to Task Manager)

| Metric | Source API | Formula / units |
|---|---|---|
| Total physical | `GlobalMemoryStatusEx.ullTotalPhys` | bytes. Usable RAM, excludes hardware-reserved |
| Available physical | `GlobalMemoryStatusEx.ullAvailPhys` | bytes. Free + zeroed + standby (cache), so "available" ≠ "unused" |
| In use | total − available | derived. Includes the modified page list, so it reads higher than Task Manager / Resource Monitor "In use" (total − available − modified) by that list. Counter-checked and operator-confirmed against Task Manager 2026-11-23 (`docs/audits/2026-11-23-task-manager-comparison.md`). `MemoryReadout.InUseDefinition` is the single wording used by the tooltip and Copy summary |
| Memory load | `GlobalMemoryStatusEx.dwMemoryLoad` | % as reported by OS, never recomputed |
| Commit used / limit | `GetPerformanceInfo` `CommitTotal`, `CommitLimit` × `PageSize` | pages × page size, `checked` (overflow → unavailable) |
| Commit utilization / headroom | Derived from the same snapshot's commit used/limit | used / limit × 100, rounded to 0.1%; limit − used in IEC bytes; details in §4f |

Formatting: `Core/Formatting/ByteFormatter` uses IEC (1024-based) B / KiB / MiB / GiB / TiB / PiB / EiB, one decimal place.

Failure model: each source is read independently. A failed source (`Win32Exception`, invalid values, overflow, missing DLL/entry point) leaves that part of `MemorySnapshot` null and adds a human-readable entry to `Issues`. The UI must show null as "unavailable", never 0. Other exceptions are treated as bugs and propagate.

Native-query boundary (2026-11-01): the public `Win32MemorySampler(IClock)` constructor composes an internal `Win32MemoryQuery` through `IMemoryQuery`. An internal constructor accepts a fake query for tests; no native structs or new interfaces enter Core or the UI. The sampler initializes structure sizes, checks each call's success before consuming its buffer, and validates/converts the native values through the existing models. The adapter captures the last P/Invoke error immediately after failure and returns that call's error explicitly. It adds no handles, tasks, timers or mutable caches.

`MemorySourceFailureTests` injects raw responses and errors at this boundary. It covers false native returns with plausible but unusable output, independent/simultaneous source failures, missing DLLs/entry points, invalid physical fields, zero page size/commit limit, overflow of either page conversion, 64-bit counts, real zeroes, fresh recovery without stale values/issues, structure initialization/layout, and unexpected exception propagation. Existing real-host tests exercise the production adapter. This is automated sampler coverage, not operator acceptance of the UI or whole-app resource use.

API contracts: [GlobalMemoryStatusEx](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-globalmemorystatusex), [GetPerformanceInfo](https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-getperformanceinfo), and [PERFORMANCE_INFORMATION](https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-performance_information). Commit page counts multiply by the reported page size; commit is not physical use or measured pagefile occupancy.

Cost (measured 2026-10-16, real host, Debug): first `Sample()` ≈ 1.5 ms, warm ≈ 0.02 ms. The interface contract still says "don't call on the UI thread" so future sources can be slower.

P/Invoke uses `DllImport` with `DefaultDllImportSearchPaths(System32)`, and no unsafe code.

**Page lists (2026-11-25, ADR 0002 step 3a).** `MemorySnapshot.PageLists` (`Core/Memory/MemoryPageLists`) is optional. Null means the source failed, and an issue says why; it never means zero.

| Metric | Source | Formula / units |
|---|---|---|
| Standby | PDH `\Memory\Standby Cache Core Bytes` + `Standby Cache Normal Priority Bytes` + `Standby Cache Reserve Bytes` | bytes. Cache; counted in Available |
| Modified | PDH `\Memory\Modified Page List Bytes` | bytes. Waiting to be written; counted in VMC In use, not Available |
| Free | PDH `\Memory\Free & Zero Page List Bytes` | bytes. Counted in Available |
| Cached | standby + modified | derived; Task Manager's "Cached". `checked`, so an overflow makes the source unavailable |

- `Windows/Memory/PdhPageListQuery` (behind the internal `IPageListQuery` seam) opens one local real-time PDH query: no data source, English counter names via `PdhAddEnglishCounterW` (locale-independent). It reads values with `PdhGetFormattedCounterValue(PDH_FMT_LARGE | PDH_FMT_NOSCALE)` after one `PdhCollectQueryData`; these are raw-count counters, so one collection suffices.
- Each value must have counter status VALID or NEW and be non-negative. Any failure returns a short reason (step, counter path, PDH status hex) with all values zeroed, and closes the query, so the next reading reopens it fresh. Calls are serialized under a lock.
- The query is a `SafeHandle` (`PdhCloseQuery` frees its counters). `Win32MemorySampler` owns it, reads it **after** the physical and commit sources, and is `IDisposable`. `App.OnExit` disposes it after the sampling loop has stopped.
- Cost on the dev host: first read about 130 ms (Windows loads the perf counter library), then about 0.01 ms. VMC holds about 100 more handles (90 s soak: 1,719–1,732, flat).
- Consistency: read just after `GlobalMemoryStatusEx`, so standby + free can differ slightly from Available. `Compare-VmcMemory.ps1` checks the same counters through CIM within 64 MiB, and `PageListSourceTests` checks this on the real host with a tolerance for parallel-test drift.
- Readout: `MemoryReadout.Cached/Standby/Modified/Free` (init properties; "…" while waiting, "unavailable" for null). `CacheDefinition` and `PageListSource` are the single wording for the tooltip and Copy summary.
- Compressed memory is not shown; no documented per-system counter for it has been confirmed.

## 4a. Sampling loop and UI data flow

```
PeriodicTimer (thread pool, 1 s)               Dispatcher (UI thread)
  Win32MemorySampler.Sample() -> latest-value delivery -> MainViewModel.Apply -> cards/history
  ProcessRefreshService.TryRefresh()            (one pending delivery per stream)
    if due/idle -> Task.Run(Capture) -> latest-value delivery -> ProcessTableViewModel -> table
```

- `Core/Memory/PeriodicSampler`: **one** `PeriodicTimer` per app, with a fixed one-second pulse. Ticks never overlap. `SamplingCadence` is a thread-safe gate with no timer: initial reading is immediate, then every 1/2/5 delivered pulses. Counting pulses avoids skipping readings because a timer tick arrived microscopically before an elapsed-time deadline. Coalesced ticks are not backfilled, so intervals can lengthen under load. Generic sampler pulse minimum is 10 ms; RAM interval must be a positive whole multiple of its pulse. Changes and resume reset the gate for the next pulse; assigning the same value does not reset it. `IsPaused` suppresses both RAM and process callbacks. Exceptions go to `onError`; `DisposeAsync` cancels and awaits the loop.
- `MainViewModel.SamplingIntervalSeconds` exposes only 1/2/5 s, defaults to 1 per launch, and invokes an injected interval-change callback. `App.xaml.cs` wires it to the existing sampler. There is no settings persistence or extra worker/timer. Every visible pulse invokes `ProcessRefreshService.TryRefresh` independently of whether RAM was due. Alt+I focuses the selector; existing process Alt+R remains Refresh.
- Shutdown (BUG-004/005): Start/disposal share a lifecycle gate; repeated or concurrent disposal awaits the same task, and Start after disposal throws synchronously. Cancellation is checked before a read, before result/error delivery, and before the process pulse. An in-flight native call is awaited but its late result is discarded after cancellation; an already executing callback can finish. This does not add a native-call timeout or preemption.
- Explicit RAM refresh: `PeriodicSampler.RequestRefresh` rejects unstarted/disposed, paused, busy or already-pending requests. `SamplingCadence.RequestSample` stores one flag and resets the pulse countdown, without starting a task/timer or changing interval/generation. The next pulse reads through the existing loop, then restarts the selected cadence. Pause drops pending requests. A short lifecycle lock covers sample selection/busy marking; native reads and callbacks run outside it. `MainViewModel.RefreshMemoryCommand` is gesture-only, disabled while paused or awaiting a displayed reading, with a retry message on rejection. A delivered snapshot (including an older queued one or an unavailable reading) clears that UI waiting state; the backend gate still prevents duplicate requests. No success/freshness claim is inferred from a delivery. Alt+M invokes Refresh memory; process Alt+R and selector Alt+I stay distinct. No new chart boundary, settings, process scheduling or clipboard side effect.
- `SamplingContext` captures interval and a generation before a native sample starts. Generation changes only on real interval/pause transitions. The sampler attaches this optional metadata to `MemorySnapshot`; native providers leave it unset. A reading already in flight keeps its original stamp even if the selector changes or the window minimizes/restores. Errors still become missing-source snapshots. No process identities, wall-clock assumptions or persisted settings are involved.
- `App.xaml.cs` is the composition root (no `StartupUri`). Two `LatestValueDispatcher<T>` instances coalesce RAM and process updates before `Dispatcher.InvokeAsync`; each retains only its newest pending value and queues one delivery. Delayed UI rendering cannot accumulate snapshots. A consumer may have one executing delivery plus one pending successor. Disposal drops pending values. History records applied readings; superseded intermediate samples are not invented or backfilled.
- Window minimize/visibility changes pause the sampler and process service; an active process capture is cancelled and its result discarded. Restore requests a fresh process capture. Exit disposes deliveries, cancels/awaits the sampler and cancels/awaits the process worker. Neither worker awaits the UI, avoiding a dispatcher-wait deadlock. A native call already in flight remains subject to the cooperative cancellation limitation in §4c.
- `Core/Presentation/MemoryReadout` turns a snapshot into display strings (null → "unavailable"). Unexpected sampler errors are timestamped using `IClock` in the composition root and applied as missing-source snapshots, replacing stale values and recording a history gap.

## 4b. Bounded history and memory timelines

- `Core/Memory/MemoryHistory`: fixed-size array ring buffer; default 300 readings, configurable capacity 1–3600. Overwrites oldest values in O(1). `GetPoints()` returns an independent copy in sampling order. Single-thread ownership, currently the UI dispatcher; no additional timers or locks.
- `MemoryHistoryPoint` retains timestamp, physical in-use/total, commit used/limit, cadence captured before sampling, and an explicit segment boundary. Missing values stay null. Issue strings and process data are not retained. The view model holds one ring and replaces its latest copy on each reading; it does not accumulate copies. At slower rates the ring can contain older readings, but projection still plots only the latest five minutes.
- `Core/Presentation/MemoryTimeline` projects both metrics through the same five-minute window and segment rules. Both charts anchor the right edge to the newest sample's timestamp and use a fixed 0–100% vertical scale. Physical use divides in-use bytes by total physical bytes. Commit utilization divides commit used by that sample's commit limit, so a change in limit can change the trace while used bytes stay steady. Missing values, a zero denominator or used above the denominator break only the affected trace.
- Reversed or duplicate times, explicit boundaries and gaps greater than 2.5 times each point's configured interval break both traces. Since 2026-11-25 this rule lives in `Core/Memory/HistoryContinuity.StartsSegment`, shared with the insight rules (§4g). Legacy points without cadence default to one second. The view model marks the next reading on a UI boundary and independently marks changes in the delivered sampling generation. A late pre-pause reading cannot consume the restored generation's boundary. Stamped readings keep their original cadence. Synthetic unstamped snapshots use the current interval.
- Two instances of `App/Controls/MemorySparkline` bind to the same `HistoryPoints` copy. Each draws a grid, segments and singleton dots with its own caption and tooltip. A `FrameworkElementAutomationPeer` exposes each XAML name with an image role to Windows UI Automation. Rendering costs O(retained readings) per chart and reads up to 300 points. [WPF custom control UI Automation](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/controls/ui-automation-of-a-wpf-custom-control)
- Pausing freezes both cards and timeline. Restoring adds a new timestamp and leaves the pause as a line break; the graph never implies samples were taken while minimized. Timestamps are retained as observed rather than synthesized after system clock changes.
- Unit evidence: 100,000 synthetic samples stay at 300 retained points; tests cover wraparound, single-slot buffers, copy isolation, null versus actual zero, clock changes, gaps, scale, large byte values and view-model recovery. This verifies bounded storage, not the entire app's 10-minute working set.
- Operator evidence (2026-10-16): screenshot with last sample 10:11:26 shows the timeline grid, scale/time labels and a short crimson trace near the right edge, consistent with recent startup. This verifies rendering; it does not verify pause/resume behavior or live metric accuracy.

## 4c. Process inventory (query-only; no process actions)

`IProcessInventory.Capture(CancellationToken)` is synchronous and runs on a background worker via §4d. It returns a `ProcessInventorySnapshot` with capture-start timestamp, process readings and collection-level issues. Rows represent sequential observations, not an atomic OS snapshot.

| Field | Source / semantics |
|---|---|
| PID | [`EnumProcesses`](https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-enumprocesses), DWORD → `uint`. Buffer grows from 1,024 to 65,536 IDs; a full buffer is retried, never silently treated as complete. At the cap, enumeration is unavailable with an issue. |
| Working set | [`GetProcessMemoryInfo`](https://learn.microsoft.com/en-us/windows/win32/api/psapi/nf-psapi-getprocessmemoryinfo), `PROCESS_MEMORY_COUNTERS_EX.WorkingSetSize`, bytes. Includes shared resident pages; per-process totals do not sum to physical use. |
| Private bytes | [`PROCESS_MEMORY_COUNTERS_EX.PrivateUsage`](https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-process_memory_counters_ex), bytes of private committed memory; not private resident bytes or actual pagefile occupancy. Private working set is not collected. |
| Creation time | [`GetProcessTimes`](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getprocesstimes), creation FILETIME converted to UTC `DateTimeOffset`, preserving 100 ns resolution. No exit state is inferred from its undefined exit-time output for running processes. |
| Executable path/name | [`QueryFullProcessImageNameW`](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-queryfullprocessimagenamew), Win32 path. Name is its final component. Buffer grows from 512 to 32,768 characters only on insufficient-buffer errors. No module enumeration or file reads. Name is unavailable when the path cannot be read. |

`Win32ProcessQuery` opens a PID exactly once with `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, inherit=false)`. All fields are read through that same `SafeProcessHandle`, disposed after the row on success, source failure, cancellation, deadline expiry or unexpected exception. No fallback to stronger rights, privilege adjustment, impersonation or elevation. IDs can be recycled before opening; because no earlier name/metrics are reused, the row describes the instance actually opened. `ProcessReading.Identity` exists only when creation time is readable; this observed identity is not an action authorization or future protection check.

Expected native/source failures are isolated per field. Failed memory reads leave both byte fields null, failed time reads leave identity null, and failed path reads leave name/path null; other successful fields survive. Open failures retain a PID row with unavailable fields. Empty enumeration has no collection issues; failed enumeration has an issue and must not be presented as an empty successful inventory. Native error diagnostics include the field and numeric error code, not full executable paths or exception messages. Access-denied errors are not interpreted as proof of protection, ownership or process exit.

One capture per inventory instance is enforced with an interlocked gate; overlapping calls are rejected. The default budget is two seconds measured with monotonic `TimeProvider` timestamps, independent of wall-clock changes. Cancellation and deadline checkpoints occur between queries. A deadline returns completed rows plus a collection-level partial-list issue; an unfinished row is discarded. Cancellation propagates. Neither mechanism preempts a synchronous native call already in flight. No per-process tasks, timers, history or caches are created; there is no automatic inventory polling.

Internal `IProcessQuery`/`IProcessQueryHandle` isolate native access for fakes, exposed to the test assembly via `InternalsVisibleTo`. Tests cover empty/failed enumeration, denied/exited processes, independent field failures, handle disposal, single-handle field consistency, PID reuse between captures, pre-cancellation and mid-read cancellation, budget expiry, overlap rejection/recovery, unexpected exceptions and path-redacted diagnostics. Real-host read-only checks validate this test process's PID/path/creation time/memory, PID 0 rejection and the 80-byte x64 memory-counter layout. No processes were spawned or closed for these tests.

## 4d. Process table and refresh coordination

- `Core/Processes/ProcessRefreshService`: no timer. The existing one-second timer pulse asks for an inventory refresh even when RAM is sampled less often; a monotonic five-second cadence determines when it is due. Delays/busy capture can postpone refresh, with no catch-up queue. One `Task.Run` capture maximum, with a cancellation source disposed after each capture. A manual request bypasses the cadence, not the overlap/paused/disposed guards. Pause cancels an active capture and suppresses its result. Resume makes the next request due; repeated identical visibility notifications do not reset cadence. Dispose cancels and awaits the active worker. Unexpected inventory exceptions become a failed snapshot with an exception type, never sensitive exception text.
- `ProcessRefreshUpdate` carries the latest completed snapshot and current busy state. Latest-value coalescing can skip obsolete intermediate states while retaining the latest snapshot. No inventory history or queues of refresh tasks. UI errors are not silently swallowed; failure before starting a worker releases the capture gate for a retry.
- `Core/Presentation/ProcessTable`: filters actual executable names case-insensitively or PID text, then sorts raw numeric bytes/timestamps or names. Unknown values stay last in both sort directions; PID ascending breaks ties. `ProcessRowReadout` adds IEC strings, local creation time with UTC offset, a local path and per-row diagnostics. No formatted-text memory sorting, totals, inferred ownership or inferred protected-state flags.
- `App/ViewModels/ProcessTableViewModel`: owns only the latest snapshot/row list and filter/sort/selection state. Refresh reuses selection only by non-null PID + creation-time identity, then points details at the new reading; reused PIDs, exited/filtered rows and unreadable identities clear selection. Failed captures replace rows with unavailable/partial-state diagnostics, rather than retaining stale readings as current. The refresh command is unavailable while busy/paused.
- `App/Views/ProcessPanel`: virtualized read-only WPF DataGrid, name/PID filter, five sortable columns, manual Refresh, visible collection issues and selected-process metadata/row reasons. Code-behind translates header gestures to view-model sorting; it calls no Windows APIs. DataGrid clears every column's `SortDirection` whenever `ItemsSource` is replaced, and `Rows` is a new array on each refresh/filter/sort. `App/Views/ProcessSortGlyphs` therefore re-applies the view model's column/direction on each reset of the grid's own `Items` collection (BUG-007). The view model is still the only source of order; the header arrow only displays it. The subscription is per-grid, not a process-wide `DependencyPropertyDescriptor` table. The two-pane window gives the overview its own vertical scroll area and the table its own scroll/virtualization, with no outer table ScrollViewer. Path selection/copy remains a deliberate user gesture; there is no export or routine path logging.
- Tests cover numeric sort across unit boundaries, null placement, filtering, deterministic ties, selection restoration through item-source replacement, PID reuse/exit/missing creation time, command availability and partial-list diagnostics. Refresh tests cover cadence/override, non-overlap, pause/cancel/resume, disposal, failed publication recovery and redacted error recovery. 100,000 queued producer updates produce one latest pending delivery. Actual DataGrid rendering, keyboard behavior, DPI and lifecycle still require the operator check.
- **Per-process history (2026-11-25, ADR 0002 step 4a/4b).** `Core/Processes/ProcessHistory` gives each `ProcessIdentity` (PID + creation time) a ring of `ProcessHistoryPoint(Timestamp, WorkingSetBytes?, PrivateBytes?)`. It keeps no names, paths or issues.
  - Bounds: 60 readings per identity (5 min at 5 s) and at most 1,024 identities, about 2 MiB worst case.
  - A reading without a creation time is skipped. Duplicate identities in one capture count once, and re-applying the same capture timestamp is ignored.
  - After a complete capture (no issues), absent identities are dropped as exited. A partial capture drops nothing. Over the cap, the least recently seen identity is dropped, with PID as the tie-break.
  - Continuity: `ProcessHistory.StartsSegment` breaks on non-increasing time or a gap over 12.5 s (2.5 × `RefreshInterval`).
  - Step 4c: after each new capture, `ProcessGrowthEvaluator.Evaluate(snapshot, history.GetPoints)` (`Core/Insights/ProcessGrowth.cs`) checks every identity in that capture. It is pure: no clock, state or Win32.
    - Rule (provisional, `ProcessGrowthThresholds`): over the latest continuous run, private bytes rose ≥ 512 MiB **and** ≥ 50 %. The run lasts ≥ 3 min with ≥ 3 readings and ends at the newest capture. The latest reading is within 10 % of the run's highest.
    - The result is sorted by rise, then by PID. `InsightPanel.From(..., processGrowth)` lists at most 3 in one `RapidProcessGrowth` caution, plus "N more".
    - Cost: up to 1,024 identities × 60 points are copied every 5 s, on the UI thread.
- `ProcessTableViewModel` adds each new snapshot on the UI thread, once per 5 s capture, and recomputes `SelectedTrend` whenever `SelectedRow` is set. Rebuilds reassign it, so the trend follows only the same identity. A row without an identity shows `ProcessTrend.NoIdentity`; no selection shows `ProcessTrendReadout.None`.
- `Core/Presentation/ProcessTrend.From(points, provider)` is pure.
  - Chart: vertices over the last 5 minutes of that identity, newest at the right, Y **auto-scaled** to 0.05–0.95 of the visible min..max (flat → 0.5), with `ScaleLow`/`ScaleHigh` labels. Missing values break the line.
  - Summary: the latest continuous run's duration, reading count, first → latest, signed change (+/−), lowest and highest. It also has "collecting" and "unavailable" texts.
  - `App/Controls/ProcessTrendChart` draws the given vertices only, with an Image automation peer. `ProcessPanel` shows the chart, labels, summary (`AutomationId=SelectedProcessTrend`) and the `ProcessTrend.Caption` warning. The details scroll area is at most 260 DIP.
  - Panel layout (BUG-010): the table row is `3*` with `MinHeight` 120, and the details row is `2*`. `ProcessPanel.FitDetailsRow` caps the details row at its content's own height (the top-aligned `DetailsContent`, at most the scroller's 260 DIP, plus border chrome). A short panel scrolls the details instead of squeezing the table to its header. A tall panel shows the details in full and gives the table the rest.
- Tests: `ProcessHistoryTests` (24). `ProcessPanelLayoutTests` (3) measure the real `ProcessPanel` XAML off-screen; the test project links it as a Page. The desktop smoke selects the filtered VMC row, requires "Private bytes over …", and requires the table to stay at least three row heights tall.

Operator evidence (2026-10-16): screenshots 11:22:58 / 11:23:59 and "Looks good!" confirm process-table acceptance, rendering, name filtering and selected metadata. These do not establish the full lifecycle/DPI/resource matrix or Task Manager agreement.

## 4e. Explicit system-memory summary and clipboard boundary

- `Core/Presentation/MemorySummary.Format` accepts only a system `MemorySnapshot`; it has no process-inventory input. Produces bounded plain text with invariant IEC values, the original UTC sample timestamp, source availability, API names and metric definitions. Missing sources stay unavailable and real zero stays zero. The helper clears diagnostic strings before using the shared readout formatter; raw issue text is never copied or formatted for this output. Copying does not sample again.
- `App/ViewModels/MemorySummaryViewModel`: only an explicit Copy command writes. Construction and `Apply` only update state. Before the first sample or during an in-flight copy, the command is disabled. A copy captures its snapshot before awaiting, so sampling can continue without changing the report or success timestamp. Overlap is rejected; failures are visible and retryable, with sanitized exception types. Dispose cancels pending work and suppresses later UI status updates. It does not read, restore or clear prior clipboard contents.
- `ITextClipboard` returns a result or failure asynchronously. `App/Services/WpfTextClipboard` uses one short-lived background STA thread per copy, with an explicit Unicode text DataObject. [`Clipboard.SetDataObject(data, copy: true)`](https://learn.microsoft.com/en-us/dotnet/api/system.windows.clipboard.setdataobject?view=windowsdesktop-10.0) requests clipboard persistence after exit; `ExternalException` reports unavailable, with no claim that previous clipboard contents were preserved. No application retries, polling or clipboard reads.
- Clipboard contention occurs on the worker, never the UI thread. Its dispatcher is shut down before task completion: WPF's [OLE context cleanup](https://raw.githubusercontent.com/dotnet/wpf/main/src/Microsoft.DotNet.Wpf/src/PresentationCore/System/Windows/OleServicesContext.cs) is tied to dispatcher shutdown. The worker then returns; there is no resident thread/message loop. Cancellation is checked before writing, cannot interrupt an OLE call already executing, and cannot undo a completed user-requested copy. Background workers do not keep the app alive on shutdown; exit does not synchronously wait for UI continuations.
- Tests use a fake `ITextClipboard` or injected fake writer. They check gesture-only behavior, timestamp/value consistency, absence of process/diagnostic data, culture/units, busy/failure recovery, cancellation/disposal and actual STA/nonvisual-dispatcher cleanup. These tests never read or replace the real clipboard. Operator pasted the native Windows result from Notepad (2026-10-16 UTC sample 18:36:17.2291264): values, timestamp, Unicode text and definitions confirmed, with no process inventory. Persistence after app exit is verified automatically inside Windows Sandbox (`Test-VmcDesktop.ps1 -ClipboardAfterExit`, Sandbox-only guard; §7).

## 4f. Commit capacity and pagefile context

- `Core/Presentation/CommitCapacityReadout` derives utilization/headroom from one `CommitCharge`. `MemoryReadout.From` creates it along with the original cards, so the view model replaces all displayed values under the existing Readout notification. There are no new native queries, timers, history, persistence or dependencies.
- Utilization uses decimal `used × 100 / limit`, then culture-aware one-decimal formatting. Decimal accommodates every ulong byte value multiplied by 100 without overflow. Headroom subtracts the original unsigned byte values before IEC formatting. A rounded 100.0% can coexist with a small positive headroom; the tooltip describes the rounding.
- Before a sample both values are pending. Missing commit yields unavailable values and a static reason. `CommitCharge` already rejects zero limit; native conversions already reject overflow. When a reading has used above limit, the new derived values are unavailable with a static reason; original used/limit cards are preserved. Values are never clamped or wrapped. New snapshots recompute using their own current limit, and failed snapshots clear previous capacity.
- The WPF overview adds two cards in the existing scrolling area with formula/source tooltips and dynamic automation names, plus visible pagefile context. This is an instantaneous capacity view, with no thresholds, health score, leak inference or allocation guarantee.
- `MemorySummary.Format` uses the same projection with invariant culture and the original sample time. It includes derived values, formulas, shared pagefile context and generated capacity reasons, while still excluding raw issues and all process inventory. Existing summary/clipboard boundaries and gesture-only behavior are unchanged.
- Commit tracks promised backing; headroom is the difference from the current commit limit. The limit can change as pagefiles grow. No pagefile-size/occupancy readings or estimates from physical/commit differences are introduced. Sources: [PERFORMANCE_INFORMATION](https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-performance_information) and [Microsoft pagefile/commit explanation](https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/introduction-to-the-page-file).
- Fifteen synthetic cases cover formulas and IEC units, zero/full/fractional values, maximum byte counts and one-byte subtraction, missing or inconsistent sources, culture, changing limits, view-model failure and recovery, pending state, and copied summary content. These tests use fake clipboard writes. See §7 for live desktop coverage.

## 4g. Explainable insights (Phase 2)

Principles and provisional thresholds: `docs/adr/0002-phase2-insights.md`.

- `Core/Insights/MemoryInsightEvaluator.Evaluate(points, thresholds?)` is a pure static function over a `MemoryHistory.GetPoints()` copy (oldest first). It has no clock, timers, state, process data, Win32 or side effects, and costs O(retained readings), at most 300 by default.
- A rule fires only if every reading in the continuous run ending at the **newest** reading meets it, the run lasts at least `SustainedDuration` (default 60 s, first to latest reading), and it has at least `MinimumReadings` (default 3, validated ≥ 2). Continuity is `HistoryContinuity.StartsSegment`, the chart rule (§4b). Missing or inconsistent readings end a run; they are never read as zero.

| Kind | Per-reading value | Condition (default) | Validity (same as the charts) |
|---|---|---|---|
| `SustainedHighCommit` | commit used × 100 / that reading's commit limit | ≥ 90% | both present, limit ≠ 0, used ≤ limit |
| `SustainedLowAvailable` | (total − in use) × 100 / total = `ullAvailPhys` share of `ullTotalPhys` | ≤ 10% | both present, total ≠ 0, in use ≤ total |
| `NormalCacheUse` (note, 2026-11-25) | standby × 100 / total, counted only while free × 100 / total ≤ `CacheFreePercent` | standby ≥ 25% and free ≤ 10% | standby, free and total present, total ≠ 0, standby + free ≤ total |

- `NormalCacheUse` is a reassurance note, not a caution. `MemoryHistoryPoint` gained nullable `StandbyBytes`/`FreeBytes`, filled from `MemorySnapshot.PageLists`. The evidence adds `CompanionThresholdPercent`/`CompanionLatestPercent`/`CompanionHighestPercent` for the Free side. `InsightItemReadout.IsNote` switches the accent from amber `#E0A040` to teal `#4FB0C6`; the title text carries the meaning, so the colour is not the only signal. The kind order lists cautions first. The quiet status names the note's thresholds too. Tests: `NormalCacheInsightTests`.

- `MemoryInsight` holds fixed text per kind (title, explanation, uncertainty), the matching UI metric name and source API, and `MemoryInsightEvidence`: first/latest reading, count, threshold, required duration, and lowest/highest/latest percent. Numbers stay out of the text so presentation can format them per culture. Results are ordered by kind.
- Thresholds are validated: percentages must be finite, > 0 and ≤ 100, and the duration must be positive. They are VMC heuristics, not Windows limits, and are not persisted.
- `MemoryInsightTests` (synthetic only) cover evidence, thresholds at the exact boundary, short runs, dips, a below-threshold or missing newest reading, invalid readings, per-reading limits, 2.5-interval gaps at 1 s and 5 s cadence, pause boundaries, clock reversal, independence of the two rules, the minimum reading count, validation, ring-buffer bounds, and a wording guard against boost or health claims.
- **Panel (2026-11-25).** `Core/Presentation/InsightPanel.From(points, thresholds?, zone?, provider?)` is pure and returns `InsightPanelReadout(State, Status, Items)`. States are checked in this order:
  1. `Waiting`: no readings.
  2. `Active`: at least one insight; `Items` holds title, evidence, explanation, uncertainty and source tooltip.
  3. `Unavailable`: the newest reading has neither physical nor commit values.
  4. `Collecting`: the newest time-continuous segment is shorter than `SustainedDuration` or `MinimumReadings`, judged by `HistoryContinuity` on timestamps only.
  5. `Quiet`: none of the above.

  Evidence uses the reader's culture and the local zone (tests pin UTC/invariant/de-DE).
- `MainViewModel.Apply` calls it once per applied reading on the same `HistoryPoints` copy the charts bind to, and raises `Insights`. This adds no timer, worker, state or persistence. Pausing produces no readings; on resume the boundary starts a new run, so the panel shows `Collecting` again.
- `MainWindow.xaml` row 2 is a read-only strip with heading, status (`AutomationId=InsightsStatus`) and an `ItemsControl` (`InsightsList`) capped at 160 px with its own scroll. It has no buttons and no actions. The status deliberately has no live-region setting, so screen readers are not interrupted every second while it counts up.
- Tests: `InsightPanelTests` cover every state, exact status/evidence text, culture and time zone, duration formatting, threshold validation, a wording guard, and `MainViewModel` wiring including pause → Collecting. The desktop smoke requires `Collecting readings` after launch and, with a soak of 70 s or more, a non-collecting status afterwards.

## 4h. Opt-in export (Phase 2 step 5)

- `Core/Export/ExportDocuments` is pure and culture-invariant. It builds `SystemHistory(points, exportedAt, format)` and `Processes(snapshot, includePaths, exportedAt, format)` as CSV or JSON (format version 1).
  - Raw bytes, ISO 8601 timestamps with offset, and empty/null for unavailable.
  - History rows carry `starts_segment` from `HistoryContinuity`.
  - Process rows are sorted by PID. Without `includePaths` the path column or field does not exist.
  - CSV is RFC 4180 with CRLF and a formula guard (`'` before text starting with `= + - @` or a tab). JSON uses `Utf8JsonWriter` with relaxed escaping.
- `App/ViewModels/ExportViewModel` is owned by `MainViewModel` as `Export`. Its inputs are `() => HistoryPoints` and `() => Processes.Snapshot`.
  - `IncludePaths` is false at construction and never saved.
  - Each command first checks there is data, then opens the picker. It builds the document after the dialog closes, then awaits the writer.
  - One export at a time (both commands are disabled while busy). The status names the file name only, the count, and with or without paths. Failures show the exception type and message.
  - Without a picker or writer (tests, `new MainViewModel()`), both commands are disabled.
- `MainWindow.xaml`: an Export card at the bottom of the scrolling left column. It holds the heading, the privacy notice (`ExportPrivacyNotice`), the paths checkbox (Alt+A), "Export system history…" (Alt+H), "Export processes…" (Alt+O), and `ExportStatus` (polite live region).
- Tests: `ExportTests` (16) cover the CSV/JSON content, nulls, quoting and formula guard, the path opt-in, atomic replace and failure cleanup in a temp folder, and view-model cancel, no-data, failure and busy gating. The desktop smoke checks that the paths box is off. It then opens each export's Save dialog and posts `BM_CLICK` to that dialog's own Cancel button. It requires "Export canceled. Nothing was written." and the dialog gone.
  - The smoke never saves. In Windows Sandbox the common dialog ignored a file name set with `WM_SETTEXT` and saved its own suggested name (patches 0052–0056). A scripted Save could therefore drop a file in a default folder.
  - Two host runs before that change did save through the dialog into a disposable `%TEMP%` folder. Both files were correct: 266 processes, no paths, VMC's PID listed, and a correct CSV header.

## 5. Privilege boundary

Runs as a normal user: `src/VoidMemoryControl.App/app.manifest` sets `requestedExecutionLevel level="asInvoker"`, with PerMonitorV2 DPI awareness. Never requests elevation. Values that need access the user lacks are shown as "unavailable."

## 6. Persistence boundary

The operator requested two items on 2026-10-16. On 2026-11-25 the operator said "opt in start with Windows": item 2 is implemented, and item 1 is not built.

1. **Desktop shortcut** (not built): a `.lnk` on the current user's Desktop pointing at the app exe, with `assets/icon/void-memory-control.ico`.
2. **Start with Windows (opt-in), implemented 2026-11-25**: one `.lnk`, `Void Memory Control.lnk`, in the **per-user Startup folder** (`Environment.SpecialFolder.Startup`, i.e. `shell:startup`).
   - **Off by default.** It is written only when the user checks **Start with Windows** (Alt+W) in the header, and removed only when they uncheck it. Launch reads the state once on a worker thread and never writes. There is no settings file: the shortcut itself is the state.
   - Per-user only. No admin, no `HKLM`, no registry run key, no scheduled task, no service, never the all-users Startup folder. VMC never creates the folder.
   - **Ownership.** VMC treats a file as its own only if it has that name and its target file name is `VoidMemoryControl.exe`. Anything else with the name (another target, an unreadable file, a folder) is `Foreign`: VMC reports it and never edits or deletes it. A shortcut to a different `VoidMemoryControl.exe` path is `OnOtherCopy` (another build or a moved copy). Turning the option off removes it; turning it on repoints it to this copy.
   - **Honest state.** After every change VMC re-reads the shortcut, without calling `IShellLinkW::Resolve`, so it never searches the disk or shows UI. Task Manager → Startup apps stores the user's enable/disable choice under `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder`. VMC **reads** that value (an odd first byte means disabled) and reports `DisabledInTaskManager` instead of claiming On. VMC never writes it. If the value is unreadable, VMC makes no claim beyond what the folder shows.
   - Fully reversible: turning it off deletes only VMC's own `.lnk`. There is no installer yet; turn the option off before deleting a copy of VMC, or delete the shortcut from `shell:startup`.
   - Autostart launches a normal window. It does not add a hidden tray process or watchdog.
   - Shortcut fields: target = `Environment.ProcessPath`, working directory = its folder, icon = the exe, a description naming how to turn it off, no arguments. Write uses `ShellLink` COM (`IShellLinkW` + `IPersistFile.Save`). Expected failures (`COMException`, IO, access, argument) come back as the re-read state plus a problem naming only the exception type.
   - `App/ViewModels/StartupViewModel`: the checkbox is enabled only when the state allows a change and nothing is running. While a change runs it shows the requested value and "Updating…", then the real result. Unexpected exceptions show as Unavailable with the type name.

3. **Opt-in export, implemented 2026-11-25** (ADR 0002 step 5): `Windows/Export/FileExportWriter` writes one file, only to the path the user picked in the Save dialog after clicking an Export button. It writes a hidden `.<name>.<guid>.tmp` in that folder and moves it over the target; on failure it deletes the temp file and leaves an existing file intact. VMC keeps no record of the path. Picker and writer sit behind `Core/Export` interfaces (`IExportDestinationPicker`, `IExportFileWriter`), and `App/Services/WpfExportDestinationPicker` is the WPF Save dialog.

All shortcut code lives in the one `IShellIntegration` implementation, and all export writing in `FileExportWriter`. Nothing else may write outside the app's own data folder. Tests use per-test temp folders and an injected Startup apps state. They never touch the real Startup folder or registry. The desktop smoke only reads this setting and never toggles it.

## 7. Automated Windows verification

`scripts/Test-Vmc.ps1` builds and runs MSTest in the requested configurations and checks the read-only source against the phase invariant list. It uses restored dependencies and a workspace-local CLI home. The default run also invokes `scripts/Test-VmcDesktop.ps1` in Windows PowerShell MTA against the last configuration built.

The smoke driver starts the normal executable without shell elevation, retrieves its main window using the launched process, and scopes every UI Automation query to that window. Readout IDs identify the system sample time and process inventory summary. The driver measures real app behavior through those properties and standard control patterns. Only the disposable instance is eligible for cleanup, using the retained process handle. Tests leave the operator's clipboard alone.

`scripts/Compare-VmcMemory.ps1` runs after the source audit. It reads `GlobalMemoryStatusEx`/`GetPerformanceInfo` (via `scripts/VmcCompareNative.cs`, outside the app build) and the local `Win32_PerfRawData_PerfOS_Memory` counters, and fails if Available, commit used/limit or Total disagree beyond max(64 MiB, 2× the API's own drift); Total allows 1 MiB. It also prints the Task Manager-style breakdown: installed, hardware reserved, modified, standby, free. It is read-only and local.

`scripts/Test-VmcSandbox.ps1` covers ship gate 6 (offline launch). It writes a `.wsb` with `XmlWriter`: networking, clipboard, audio, video and printer redirection disabled. It maps the build folder, `scripts/` and the host `dotnet` root read-only, and `artifacts/sandbox/out` writable. The in-sandbox `scripts/sandbox/Invoke-VmcOfflineSmoke.ps1` runs only as `WDAGUtilityAccount`. It fails unless there are zero adapters up and zero IPv4/IPv6 default routes, then sets `DOTNET_ROOT` to the mapped runtime, because the Sandbox image has no .NET 10. It runs `Test-VmcDesktop.ps1`, writes a log and `result.txt`, and shuts the Sandbox down. The Sandbox account is elevated, so the standard-user check reports SKIP there; gate 3 comes from the host run. On every run (host and Sandbox), the smoke calls `Get-NetTCPConnection`/`Get-NetUDPEndpoint -OwningProcess` for the launched PID after sampling starts and before close, and fails if any endpoint exists. The cmdlets must be present, so a missing module cannot pass silently. The Sandbox runner passes `-ClipboardAfterExit`: the smoke clicks Copy summary, waits for the `MemorySummaryStatus` confirmation, closes VMC and requires exit code 0. A separate STA process then reads the Sandbox clipboard and requires the summary header, UTC time, headroom line, source availability and API name, with no `.exe` names. The switch throws unless the user is `WDAGUtilityAccount`, so a host run can never replace the operator's clipboard.

The optional soak samples working set, private bytes and handle count at 30-second intervals and checks that live readings continue advancing. The run provides a resource trend on the test host. The source audit and soak do not exercise disconnected startup, high-DPI legibility, or screen-reader speech.
