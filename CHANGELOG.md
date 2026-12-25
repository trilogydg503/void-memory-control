# CHANGELOG — VOID MEMORY CONTROL

All notable user-visible changes.

## [Unreleased]

### Changed
- 2026-12-24: File properties show "Void Memory Control" as the company.

### Added
- 2026-11-25: Insights panel at the bottom of the window (Phase 2). It reports **Commit has stayed near its limit** (≥ 90% of the current limit) and **Available memory has stayed low** (≤ 10% of total RAM) only after the condition has held for 60 continuous seconds up to the latest reading. Each insight shows its evidence (duration, readings, start time, latest/lowest/highest), the source API in a tooltip, and its limits: based on this session only, does not name an app, not a leak diagnosis. Otherwise the panel says it is collecting readings, that there is no insight right now, or that the latest reading is unavailable. Nothing is closed, trimmed or changed. Copy summary is unchanged.
- 2026-11-25: Opt-in **Start with Windows** checkbox (Alt+W), **off by default**. Checking it adds one `Void Memory Control.lnk` to your per-user Startup folder; unchecking removes only that shortcut. No admin rights, registry run key, scheduled task, service or tray process. The status line reports the real state:
  - off
  - on
  - pointing at another VMC copy
  - disabled in Task Manager → Startup apps (read, never changed)
  - a different file with that name, which VMC never touches
  - unavailable

  Launching VMC only reads this state.
- 2026-11-25: Four overview cards, **Cached (standby + modified)**, **Standby (cache)**, **Modified** and **Free**, read from the local Windows `\Memory` page-list counters. Tooltips explain that standby counts as available and is reused immediately when apps need memory, so a small Free value next to a large cache is normal. Cached matches Task Manager's Cached. If the counters cannot be read, the cards say "unavailable" with a reason and the other cards are unaffected. Copy summary now includes the four values, their source and that explanation.
- 2026-11-25: Insights panel note **"Small Free value is normal cache use"**, with a teal accent instead of the amber caution accent. It appears when Free has stayed at or below 10% of RAM while Standby held at least 25%, for 60 continuous seconds. The evidence shows the Standby and Free percentages. It explains that standby is cache Windows hands to apps immediately, so this is normal use, not a shortage. The thresholds are provisional.
- 2026-11-25: Selected-process **private bytes trend** (last 5 minutes) in the process details.
  - It shows an auto-scaled chart with printed low and high values, a summary (duration, readings, first → latest, signed change, lowest and highest), and a caption that auto-scaling exaggerates small changes and growth alone does not mean a leak.
  - History is kept per PID + creation time, up to 60 readings for each of 1,024 processes, in memory for the session only. A reused PID starts fresh.
- 2026-11-25: Insights panel caution **"A process's private bytes rose quickly"** (ADR 0002 step 4c).
  - It appears when a process's private bytes rose by at least 512 MiB and 50 % over at least 3 minutes of continuous readings, and the latest reading is within 10 % of the highest.
  - It lists up to three processes, largest rise first, each with name, PID, first → latest, rise, duration, readings and highest, and counts any others.
  - It says growth alone is not a leak, and VMC takes no action on any process.
  - Provisional thresholds. It is not included in Copy summary.
- 2026-11-25: Opt-in **Export** card (ADR 0002 step 5).
  - **Export system history…** and **Export processes…** save to a file you pick in the Windows Save dialog, as CSV or JSON.
  - **Include executable paths** is off by default and at every launch. Without it, process exports contain no paths at all.
  - Raw bytes, ISO 8601 timestamps, empty or null for unavailable. JSON adds format version, export and capture times, and definition notes.
  - The file is replaced only after a complete write. CSV guards against spreadsheet formulas.
  - Nothing is exported automatically, uploaded, or remembered.

### Fixed
- 2026-11-25 (BUG-010): With a process selected, its trend shown and an insight in the bottom panel, the process table could shrink to its column header, so the list looked closed. The table now keeps room for at least about three rows. In a short window the details pane scrolls instead; in a tall one it shows in full.

## [0.1.0] — 2026-11-23 · Phase 1: read-only memory observatory

### Claude Approved ✔

Approved by Claude Code (final authority, CLAUDE.md §0) against every CLAUDE.md §6 gate. Verified on Windows 11 x64 build 26300, standard user token; Sandbox guest 10.0.26100.

| # | Gate | Evidence |
|---|---|---|
| 1 | Build clean | `dotnet build` Debug and Release: 0 warnings, 0 errors (no warnings to review) |
| 2 | Tests pass | `dotnet test` Debug and Release: 174 passed, 0 failed, 0 skipped each |
| 3 | Unprivileged launch | Host desktop smoke `PASS Standard-user launch` (PID 20672); `asInvoker` manifest |
| 4 | Responsive under refresh | Every desktop smoke check PASS; a fresh reading at each 30 s checkpoint of the 600 s soak |
| 5 | Own memory bounded | 600 s Release soak, 21 readings: working set 205.2–225.2 MiB (flat at 205.2–205.5 MiB for the last 2 minutes), private bytes 143.4–163.8 MiB (ending 156.7), handles 1,613–1,642 with no upward trend. An earlier same-day soak on 61292b3 matched (working set ~203 MiB, private ~155 MiB) |
| 6 | No network traffic | Source audit clean; host smoke shows VMC owns no TCP connections or UDP endpoints after sampling starts and before close; `Test-VmcSandbox.ps1` launch with networking disabled (0 adapters up, 0 default routes) PASS |
| 7 | No open Critical/High bugs | No open bugs at all (BUG-001 to BUG-007 fixed or verified) |
| 8 | Invariant grep audit | `Test-Vmc.ps1` read-only source audit: zero matches |
| 9 | Docs current | README, ARCHITECTURE, CHANGELOG, Bug Tracker, HANDOFF updated with this release |
| 10 | Human-only checks | Operator 2026-11-23: Task Manager side-by-side matches; BUG-007 arrows stay; DPI legibility at 150%/200%, Narrator speech, lock/unlock and sleep/resume "all checked out". Clipboard after exit is automated in Sandbox (PASS) |

Commands: `.\scripts\Test-Vmc.ps1 -SoakSeconds 600`, `.\scripts\Test-VmcSandbox.ps1`, plus a Release rebuild and smoke of the tagged commit: `8ba2004`, clean tree, 174/174 tests, smoke PASS, ProductVersion `0.1.0+8ba2004`. Tag: `vmc-v0.1.0-approved`. The soak build was compiled from the working tree just before the release commit, so its ProductVersion reads `0.1.0+dc510a9`. Its source is identical to the release commit apart from docs.

Scope: `docs/audits/2026-11-23-phase1-scope-review.md`. Not included: process actions (Phase 3), packaging and installer (Phase 4).

### Added
- 2026-11-23: The desktop smoke now asserts that VMC owns no TCP connections or UDP endpoints, on the host and in the Sandbox.
- 2026-11-23: `scripts/Test-VmcSandbox.ps1` runs the desktop smoke test inside Windows Sandbox with networking disabled. This is the offline-launch check, and it downloads nothing.
- 2026-11-23: `scripts/Compare-VmcMemory.ps1` checks VMC's memory sources against the Windows counters behind Task Manager, and prints a Task Manager-style breakdown (installed, hardware reserved, modified, standby, free). It runs on every `Test-Vmc.ps1` verification.
- 2026-11-23: Local verification command for Debug and Release, the read-only source audit, and a desktop smoke test. The optional ten-minute soak records memory and handles while checking that the live readings continue updating.
- 2026-11-21: Five-minute commit-utilization chart below the physical RAM chart. Each sample uses its own commit limit. Gaps show missing or inconsistent readings and breaks in sampling. Both charts use the same bounded session history.
- 2026-11-01: Commit utilization and headroom cards derived from the current snapshot, with formula/source tooltips, accessible value names and pagefile context. Missing/inconsistent commit leaves capacity unavailable with a reason; original used/limit readings remain visible. Copy summary includes the same derived values and definitions. No new sampling, dependencies or process actions.
- 2026-10-18: Explicit Refresh memory (Alt+M) requests system RAM/commit readings on the next existing timer pulse. Coalesces requests and rejects busy/paused/stopped work, with no extra worker/timer. Keeps the selected interval and process refresh schedule; a manual refresh alone does not create a timeline gap.
- 2026-10-16: Session-only RAM sampling selector: 1/2/5 seconds, default 1. Keeps one timer and the independent five-second process refresh gate. Earlier chart readings keep their cadence; interval changes and minimize/restore start new segments. Slower readings remain connected within a segment; delayed ticks are never backfilled.
- 2026-10-16: Copy summary (Alt+C) copies the last displayed system RAM/commit readings with original UTC timestamp, IEC units, definitions and API sources. Process inventory and raw diagnostic text are excluded. Copy is user-invoked, asynchronous and gated while busy, with visible clipboard failures and retry.
- 2026-10-16: Read-only process table beside the memory overview: filter by executable name or PID, sort columns by raw values, refresh manually and inspect selected-process path/creation/access details. Processes refresh in the background every five seconds; minimize/hidden pauses and shutdown cancellation are wired. New table GUI check pending.
- 2026-10-16: Bounded latest-value UI delivery for RAM and process updates; slow rendering discards superseded pending updates instead of accumulating snapshots. No extra polling timer or dependencies.
- 2026-10-16: Read-only process inventory library: PID, name/path, working set, private committed bytes and creation time. Query-only handles, per-field unavailable values, cooperative cancellation, a two-second capture budget and no polling by itself. Process table integration is next; the current window is unchanged.
- 2026-10-16: In-use physical RAM sparkline with a fixed 0–100% scale, five-minute time axis and 300-sample history cap. Missing readings and sampling pauses leave gaps. No additional timers or dependencies. Rendering confirmed by operator screenshot; lifecycle check pending.
- 2026-10-16: Project bootstrapped: local git repo, README, ARCHITECTURE, Bug Tracker, CHANGELOG, stack ADR (WPF / .NET 10, proposed), app icon assets. Dev toolchain: .NET SDK 10.0.402.
- 2026-10-16: Solution scaffold: `VoidMemoryControl.sln` with App (WPF), Core, Windows, and Tests (MSTest 4.0.2) projects. Placeholder "READ-ONLY" window that runs as invoker. No metrics yet.
- 2026-10-16: Read-only memory sampler (library only, not yet in the UI): total / available / in-use physical RAM, OS-reported memory load, and commit used / limit. Failed sources are reported as "unavailable". IEC unit formatting (KiB/MiB/GiB).
- 2026-10-16: Main window shows a live read-only memory overview: total, in use, available, memory load (OS-reported), commit used and limit, and last sample time. It refreshes every second and pauses while minimized. Each card has a tooltip with its definition and source API. Not yet operator-verified.
- 2026-10-16: Planned (not implemented): desktop shortcut and opt-in "Start with Windows" via the per-user Startup folder.

### Changed
- 2026-11-23: The In use tooltip and Copy summary now explain that VMC's In use includes modified pages (data waiting to be written to disk). Task Manager shows those separately, so its In use is lower by that amount. The Total tooltip notes that it is usable RAM, below Task Manager's installed total. This replaces the earlier "may differ from Task Manager" caveat.

### Fixed
- 2026-11-23: The process table's header arrow now stays on the sorted column after refreshes, filter changes and sorts. Before this, it vanished within five seconds even though rows remained sorted (BUG-007).
- 2026-11-23: Both memory charts now expose their accessible names and image role in Windows UI Automation (BUG-006).
- 2026-10-18: Shutdown discards late RAM results/errors and skips subsequent process-refresh pulses. Repeated/concurrent sampler disposal is safe, and starting a disposed sampler fails synchronously (BUG-004, BUG-005).
- 2026-10-16: Development patch runner now recognizes a uniquely present pure-deletion result on re-run (BUG-003, tooling).
- 2026-10-16: Unexpected sampling errors now replace stale card values with "unavailable" and record a timeline gap; a subsequent successful sample restores readings (BUG-002).

### Validation
- 2026-11-23: The offline Sandbox run now also checks that the copied summary is still on the clipboard after VMC exits, using the Sandbox's own clipboard. Passed. Phase 1 scope review: functional scope complete, no open bugs. Human checks for DPI, Narrator and sleep/lock are still pending before approval (`docs/audits/2026-11-23-phase1-scope-review.md`).
- 2026-11-23: Build 61292b3 passed the 600-second Release soak with 174 tests per configuration. Working set settled at about 203 MiB, private bytes plateaued at about 155 MiB after warm-up, and handles stayed at 1,615–1,628. The app also launched and passed every UI Automation smoke check inside Windows Sandbox with networking disabled (0 adapters up, 0 default routes).
- 2026-11-23: Task Manager comparison (counter level). VMC Total, Available and commit used/limit match the Windows memory counters to within 1 MiB. VMC In use reads about 0.13 GiB above Task Manager-style In use because it includes the modified page list. The operator confirmed the on-screen Task Manager side-by-side the same day. After the tooltip update, Debug and Release each pass 174 tests, and the desktop smoke passes. Details: `docs/audits/2026-11-23-task-manager-comparison.md`.
- 2026-11-23: Review of the recent Codex increments confirmed the 168-test baseline. The BUG-007 fix adds five WPF DataGrid tests on an STA thread, including one through a real binding to the process table view model. Debug and Release each build with zero warnings/errors and pass 173 tests. The source audit and desktop smoke test passed on Windows 11. The on-screen arrow still needs a visual check, because UI Automation does not expose it.
- 2026-11-23: The operator reported no issues in manual checks so far. Automated Windows verification covered a standard-user launch, live memory and process samples, chart discovery, process filtering and refresh, RAM interval and manual refresh, minimize/restore, and clean exit. Debug and Release builds had zero warnings/errors and each passed 168 regression tests. Release completed a ten-minute resource run with live updates throughout.
- 2026-11-21: Seven commit-timeline tests cover per-sample limits, scale endpoints, missing/inconsistent samples, independent physical readings, the five-minute window, cadence, pause and clock reversal. Debug and Release each build with zero warnings/errors and pass 168 tests on Windows 11. Operator rendering and interaction checks remain pending.
- 2026-11-01: Commit-capacity increment adds 15 cases for zero/full/fractional values, large counts/one-byte headroom, unavailable/inconsistent sources, culture, changing limits, view-model failure/recovery and clipboard-summary content. Debug/Release builds have zero warnings/errors and each full suite passes 161/161 tests. New cards/tooltips/accessibility and expanded native clipboard paste remain operator-pending; phase acceptance is not claimed. Commands: `docs/audits/2026-11-01-commit-capacity.md`.
- 2026-11-01: Added an internal native memory-query test seam and 23 synthetic cases for failed calls, independent source availability, invalid values, overflow, recovery, genuine zeroes and x64 native layout. Existing 123-test baseline independently passed; final Debug and Release builds have zero warnings/errors and both full suites pass 146/146 tests, including real-host read-only checks. No new UI, dependencies or process actions. Phase 1 operator acceptance remains pending. Details: `docs/audits/2026-11-01.md`.
- 2026-10-18: Manual RAM refresh adds five cadence/command/lifecycle tests; final Debug and Release builds have zero warnings/errors and each full suite passes 123/123 tests. Tests cover gesture-only requests, coalescing, busy/pause/disposal rejection, failure recovery, selected cadence and no artificial chart boundary. GUI acceptance remains pending.
- 2026-10-18: Source/configuration audit and baseline recheck: 114 tests passed. Four new shutdown regressions failed before the fix; after fixing BUG-004/005, Debug and Release builds have zero warnings/errors and all 118 tests pass. No app window was launched; lifecycle/DPI/accuracy/offline/resource acceptance remains operator-pending. Full audit: `docs/audits/2026-10-18.md`.
- 2026-10-16: Adjustable sampling increment: final Debug build 0 warnings/errors; 114 tests passed on Windows 11. Cadence/selector/timeline/lifecycle coverage includes the real process refresh service at both slower RAM rates with a fake inventory/logical clock, and late in-flight readings across interval/pause transitions. Earlier Release revision passed 111 tests; final Release rebuild hit DLL locks from the operator's running window and was left alone. New selector/minimize/restore GUI check requested and pending. Existing Phase 1 sign-off gates remain pending.
- 2026-10-16: Operator accepted the process table and supplied two screenshots showing rendering, name filtering and selected-process metadata. Copy summary increment: Release build 0 warnings/errors and 99 tests passed on Windows 11. Automated clipboard tests use fakes/nonvisual STA workers; operator confirmed native paste into Notepad (UTC sample 18:36:17.2291264), including values/sources/definitions and no process inventory. Post-exit clipboard persistence and remaining lifecycle checks are pending.
- 2026-10-16: Process table increment: Release build 0 warnings/errors; 85 tests passed on Windows 11, including sorting/filtering, selection identity, bounded delivery and refresh lifecycle. Table GUI/interaction, offline, resource and accessibility checks remain pending; Phase 1 is not signed off.
- 2026-10-16: Process inventory increment builds with 0 warnings/errors; 65 tests pass on Windows 11, including synthetic failures/cancellation/PID reuse and read-only native checks against the test process. No new dependencies or process actions. Existing operator lifecycle checks remain pending.
- 2026-10-16: Operator supplied a screenshot of the previous overview showing all six metrics. New Release build: 0 warnings/errors; 48 tests passed on Windows 11. New timeline GUI/lifecycle checks, Task Manager comparison, no-UAC confirmation and 10+ minute resource check remain pending. Phase 1 is not signed off.
- 2026-10-16: Follow-up operator screenshot confirms the new timeline renders with a short crimson trace (last sample 10:11:26). Minimize/restore, clean exit, no-UAC confirmation, Task Manager comparison and resource checks remain pending. Documentation-only follow-up; code and the 48-test baseline are unchanged.
