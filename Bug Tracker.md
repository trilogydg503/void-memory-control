# Bug Tracker — VOID MEMORY CONTROL

Next available: BUG-013

## Open

### BUG-012 — Smart App Control blocks unsigned VMC builds
- Severity: Medium (VMC does not start on a PC where Smart App Control is on; nothing is damaged)
- State: BLOCKED (needs a code-signing certificate or an operator decision)
- Observed: `Test-VmcSandbox.ps1` failed on 2026-12-24. The Sandbox started with networking off, but Windows refused to start `VoidMemoryControl.exe`: "An Application Control policy has blocked this file". The same check passed on 2026-11-25.
- Expected: VMC starts in the offline Sandbox, and on an ordinary Windows 11 PC.
- Steps to reproduce: Build Release, then run `.\scripts\Test-VmcSandbox.ps1` on a host whose Sandbox image has Smart App Control on.
- Environment: Windows Sandbox guest 10.0.26100, networking disabled, unsigned Release build 61d8244.
- Root cause: Verified. The guest reports Smart App Control state 1 (on), and Code Integrity events 3077 and 3033 name `VoidMemoryControl.exe`. The exe has no signature. Why the guest allowed it in November is unconfirmed; a changed Sandbox image is likely. An earlier theory, that the host's running copy locked the file, was ruled out by the captured error.
- Files affected: `scripts/sandbox/Invoke-VmcOfflineSmoke.ps1` (diagnostics only). No product code.
- Patch script: `scripts/patches/0061_keep_sandbox_smoke_errors.py` (the runner lost all but the first error line), `0062_name_sandbox_policy_block.py` (names the policy).
- Fix commit: none for the block itself. Do not turn Smart App Control off or launch VMC in a way that avoids it.
- Tests: `.\scripts\Test-VmcSandbox.ps1` → FAIL three times on 2026-12-24 with the same block; the last run logged the policy.
- Regression status: Failing. Ship gate 6 is pending for v0.2.0.

## Fixed

### BUG-011 — WPF layout tests fail occasionally when run in parallel
- Severity: Low (tests only; the app loads its XAML on one UI thread)
- State: FIXED (2026-12-24)
- Observed: A Debug run failed 1 of 378 tests: `TallPanel_DetailsHugTheirContent` threw `XamlParseException` / `KeyNotFoundException` ("The given key 'ElementName' was not present in the dictionary") while loading `ProcessPanel`.
- Expected: The suite gives the same result on every run.
- Steps to reproduce: Run `ProcessPanelLayoutTests` and `ProcessSortGlyphTests` repeatedly in fresh processes. Before the fix, 1 of 40 runs failed, in a different method with the same error.
- Environment: Windows 11 x64 build 26300 real host, SDK 10.0.405, build 61d8244.
- Root cause: The stack ends in WPF's shared type cache (`WpfXamlType.FindKnownMember`). The suite runs methods in parallel, so several STA threads loaded XAML for the first time together. Running these classes serially removes the failure, which supports this cause.
- Files affected: `tests/VoidMemoryControl.Tests/ProcessPanelLayoutTests.cs`, `tests/VoidMemoryControl.Tests/ProcessSortGlyphTests.cs` (`[DoNotParallelize]`; no assertion changed).
- Patch script: `scripts/patches/0060_serialize_wpf_control_tests.py`
- Fix commit: (fill next commit)
- Tests: The same repeated run after the fix → 200 of 200 passed (at the earlier 1-in-40 rate, about five failures would be expected). Full Debug suite 378 passed, 0 failed, 0 skipped.
- Regression status: PASS.

### BUG-010 — Process table collapses to its header while a selected process's trend is shown
- Severity: Medium (the process list becomes unusable until the window is resized or the selection cleared; no wrong data)
- State: VERIFIED (automated regression 2026-11-25; operator confirmed on screen 2026-11-25: "table stays now", screenshot 10:11:03 shows nine table rows and the scrolling details pane beside a process trend, maximized, with the cache note shown).
- Observed: Operator report 2026-11-25 with screenshot 09:33:56: "After viewing a process for a minute or so, the processes windows closed." The maximized window showed "Showing 250 of 250", but the table showed only its column header. The details pane showed the selected process's trend (1 min 18 s, 15 readings), and the Insights panel showed the cache note.
- Expected: The table keeps room for rows. Selected-process details scroll when space is short.
- Steps to reproduce: Select a process in a window whose process panel is about 520 DIP tall or less. Wait for the trend (2 readings) and for an insight to appear in the bottom panel (60 s), which takes height from the panel. Regression: `ProcessPanelLayoutTests` measures the real `ProcessPanel` XAML at 760×520 and 760×480. Before the fix, the table got 40 DIP (header only) and 0 DIP.
- Environment: Windows 11 x64 build 26300 real host, SDK 10.0.404, build 558f16a.
- Root cause: Verified. In `ProcessPanel.xaml` the DataGrid was the only star row and every other row was `Auto`. The details pane grew to up to 260 DIP once the trend appeared (step 4b), and a shown insight shrank the panel. The Auto rows took their full height first, and the star row got what was left, down to zero.
- Files affected: `src/VoidMemoryControl.App/Views/ProcessPanel.xaml`, `src/VoidMemoryControl.App/Views/ProcessPanel.xaml.cs`, `tests/VoidMemoryControl.Tests/VoidMemoryControl.Tests.csproj`, `tests/VoidMemoryControl.Tests/ProcessPanelLayoutTests.cs` (new), `scripts/Test-VmcDesktop.ps1`.
- Patch script: `scripts/patches/0047_link_process_panel_into_tests.py` (test link), `0048_keep_process_rows_visible.py` (fix), `0049_smoke_process_rows_visible.py` (smoke check).
- Fix commit: 1c039ce
- Tests: Before 0048, `dotnet test tests\VoidMemoryControl.Tests -c Debug --no-build --no-restore -m:1 -nr:false --filter "FullyQualifiedName~ProcessPanelLayoutTests"` → 3 failed (table 40 DIP and 0 DIP). After: `.\scripts\Test-Vmc.ps1 -SoakSeconds 90 *> log` → Debug and Release 0 warnings/errors, 340 passed, 0 failed, 0 skipped each. Audit, comparison, smoke and 90 s soak PASS (PID 28644). The new smoke check printed "Process table keeps 306 px for rows with the trend shown (row 32 px)".
- Regression status: Automated PASS (off-screen layout tests plus the UIA smoke at the default 1180×740 window). Operator visual PASS at the original maximized size with an insight showing (2026-11-25 10:11).

### BUG-007 — Process table sort arrow disappears after each refresh, filter change or sort
- Severity: Low
- State: VERIFIED (automated regression 2026-11-23; operator confirmed on screen 2026-11-23: "arrows stay").
- Observed: The "Working set" header starts with a descending arrow, and clicking a header shows an arrow. The arrow is removed on the next five-second inventory refresh or filter keystroke. Row order stays correct, so the table looks unsorted while it is sorted.
- Expected: The header arrow always matches the view model's sort column and direction.
- Steps to reproduce: Create a WPF `DataGrid` with a column whose `SortDirection` is set. Assign `ItemsSource` once, then assign a different collection. `SortDirection` becomes null. `ProcessTableViewModel.Rebuild` assigns a new `Rows` array on every refresh, filter change and sort. Regression: `ProcessSortGlyphTests.DataGrid_ClearsHeaderArrowWhenRowsAreReplaced`.
- Environment: Actual Windows 11 x64 build 26300, SDK 10.0.404, .NET 10 WPF (also reproduced with .NET Framework WPF in Windows PowerShell 5.1 STA).
- Root cause: Verified. DataGrid clears every column's `SortDirection` when `ItemsSource` changes from a non-null collection. Sorting is done by the view model (`e.Handled = true`), so nothing restored the arrow. Only the click handler set it.
- Files affected: `src/VoidMemoryControl.App/Views/ProcessSortGlyphs.cs` (new), `src/VoidMemoryControl.App/Views/ProcessPanel.xaml.cs`, `tests/VoidMemoryControl.Tests/VoidMemoryControl.Tests.csproj`, `tests/VoidMemoryControl.Tests/ProcessSortGlyphTests.cs` (new).
- Patch script: `scripts/patches/0030_keep_process_sort_glyph.py`.
- Fix commit: ea2a066.
- Tests: `.\scripts\Test-Vmc.ps1` → Debug and Release 0 warnings/errors, 173 passed, 0 failed, 0 skipped each; source audit PASS; desktop smoke PASS. The first helper used `DependencyPropertyDescriptor.AddValueChanged`. Its process-wide tracker table made `Track_StopsAfterDispose` and `Track_Restores…` fail intermittently under MSTest method-level parallelism (passed alone). The helper now subscribes to the grid's own `Items.CollectionChanged` reset. 10 consecutive parallel runs of the class passed.
- Regression status: Automated PASS for the DataGrid header state through a real binding to `ProcessTableViewModel`. Operator visual PASS on the Release build: the Working set arrow persists past refreshes, and the PID arrow stays after a click.

### BUG-006 — Memory charts missing from Windows UI Automation
- Severity: Medium
- State: FIXED (desktop regression executed 2026-11-23).
- Observed: The desktop smoke test timed out looking for the Commit utilization chart by its assigned accessible name.
- Expected: Both memory charts expose their assigned names and an image role so assistive technology can find them.
- Steps to reproduce: Run `powershell.exe -NoProfile -NonInteractive -Mta -File scripts/Test-VmcDesktop.ps1 -Executable src/VoidMemoryControl.App/bin/Debug/net10.0-windows/VoidMemoryControl.exe` against a build without the sparkline peer, with readout IDs from patch 0028.
- Environment: Actual Windows 11 x64 build 26300, SDK 10.0.404, standard user token.
- Root cause: `MemorySparkline` derived from `FrameworkElement` without providing an automation peer. The XAML name alone did not publish a chart element.
- Files affected: `src/VoidMemoryControl.App/Controls/MemorySparkline.cs` and `scripts/Test-VmcDesktop.ps1`.
- Patch script: `scripts/patches/0029_expose_charts_to_ui_automation.py`.
- Fix commit: d4aec04.
- Tests: The test above exited 1 before the fix. With the peer, `.\scripts\Test-Vmc.ps1 -SoakSeconds 600` reached the app smoke test and verified both charts' names and image role.
- Regression status: Automated PASS for the Windows UI Automation tree. Screen-reader speech and visual legibility are device-specific.

### BUG-004 — Sampler publishes and starts process refresh after shutdown cancellation
- Severity: Medium
- State: FIXED (automated regression executed 2026-10-18)
- Observed: Disposing during an in-flight RAM read still delivered its result/error and invoked the process-refresh pulse afterward. Disposal awaited the read but did not suppress subsequent work.
- Expected: Await the unavoidable native read, discard its late result/error, and skip further pulse work once shutdown is requested. A callback already executing may finish.
- Steps to reproduce: Run `SamplerShutdownTests.DisposeDuringNativeRead_DiscardsResultAndDoesNotStartAnotherStream` with a blocked synthetic read, request disposal, then release either a successful or failed read.
- Environment: Actual Windows x64 build 26300; .NET SDK 10.0.402; restricted agent shell. Synthetic provider only.
- Root cause: Verified: cancellation was checked only while waiting for the next timer tick, after sample publication and the process pulse.
- Files affected: `src/VoidMemoryControl.Core/Memory/PeriodicSampler.cs`, `tests/VoidMemoryControl.Tests/SamplerShutdownTests.cs`.
- Patch script: `scripts/patches/0018_stop_sampler_work_on_shutdown.py`; 0017 isolates regression cleanup.
- Fix commit: 09c69db.
- Tests: Four shutdown regression cases failed before the fix (two cover this bug). Full Debug suite after fix: `dotnet test VoidMemoryControl.sln -c Debug --no-build --no-restore -m:1 -nr:false --logger "trx;LogFileName=audit-shutdown.trx"` → 118 passed, 0 failed, 0 skipped.
- Regression status: Automated PASS for successful and failed in-flight reads. The 2026-11-23 smoke test also verified ordinary desktop exit.

### BUG-005 — Sampler disposal is not repeatable and Start accepts a disposed instance
- Severity: Low
- State: FIXED (automated regression executed 2026-10-18)
- Observed: Repeated disposal threw ObjectDisposedException from the already disposed token source; Start after disposal returned successfully and left a faulted background task instead of rejecting synchronously.
- Expected: Repeated/concurrent disposal shares one shutdown operation; Start rejects a disposed sampler synchronously and performs no read.
- Steps to reproduce: Run `SamplerShutdownTests.RepeatedAndConcurrentDispose_AwaitTheSameShutdown` and `DisposeBeforeStart_RejectsStartWithoutQuerying` against the baseline.
- Environment: Actual Windows x64 build 26300; .NET SDK 10.0.402; restricted agent shell. Synthetic provider only.
- Root cause: Verified: Start and Dispose had no shared lifecycle gate, disposed flag or retained shutdown task.
- Files affected: `src/VoidMemoryControl.Core/Memory/PeriodicSampler.cs`, `tests/VoidMemoryControl.Tests/SamplerShutdownTests.cs`.
- Patch script: `scripts/patches/0018_stop_sampler_work_on_shutdown.py`.
- Fix commit: 09c69db.
- Tests: Both lifecycle cases failed before the fix; full Debug suite after fix → 118 passed, 0 failed, 0 skipped (exact command under BUG-004).
- Regression status: Automated PASS for repeated and concurrent disposal. The 2026-11-23 smoke test also verified ordinary desktop exit.

### BUG-003 — Patch runner rejects re-running an already applied pure deletion
- Severity: Low (development tooling)
- State: FIXED (re-run verification executed 2026-10-16)
- Observed: Running patch 0005 again after its successful application aborted on the grid-row deletion: anchor matched 0 times. The replacement is a substring of the old text, so the runner's existing idempotency check did not recognize it.
- Expected: An absent old anchor and exactly one existing replacement should skip safely; ambiguous/missing anchors must still abort before writes.
- Steps to reproduce: Apply `python scripts/patches/0005_wire_process_table.py`, then run it again with the original runner condition in 0002. The grid-row anchor aborts.
- Environment: Windows 11 x64, Python 3.14.7, local repository in restricted agent shell.
- Root cause: Verified: `new not in old` excluded deletion results even when the old text was absent and the new result uniquely present.
- Files affected: `scripts/patches/0002_add_memory_timeline.py` (shared runner), new scripts 0007/0008.
- Patch script: `scripts/patches/0007_support_deletion_reruns.py`; bug label attached by 0008.
- Fix commit: 4413f63.
- Tests: `python scripts/patches/0005_wire_process_table.py`, `0006_finish_process_refresh.py`, `0007_support_deletion_reruns.py`, `0008_label_patch_runner_fix.py` re-run → all relevant anchors SKIP, exit 0. `git diff --check` PASS.
- Regression status: PASS on current applied patch state. Historical feature scripts remain tied to their target revision; do not bulk replay obsolete patches over later UI changes.

### BUG-002 — Unexpected sampling errors leave stale numeric card values visible
- Severity: Medium
- State: FIXED (automated regression executed 2026-10-16)
- Observed: `MainViewModel.ApplyError` previously changed only Status; previous successful numeric readings remained visible after a failed sample.
- Expected: A failed reading shows unavailable values and a timeline gap, then recovers on the next successful sample.
- Steps to reproduce: Apply a valid snapshot to the view model, then invoke its error callback with a synthetic exception. Inspect cards and history. No real process or OS failure is required.
- Environment: Windows 11 x64 build 26300, .NET SDK 10.0.402, restricted agent shell. Synthetic sampler failure.
- Root cause: Verified in baseline source: `Readout with { Status = ... }` retained all metric strings from the previous reading.
- Files affected: `src/VoidMemoryControl.App/ViewModels/MainViewModel.cs`, `src/VoidMemoryControl.App/App.xaml.cs`, `tests/VoidMemoryControl.Tests/MainViewModelTests.cs`.
- Patch script: `scripts/patches/0003_finish_timeline_validation.py`.
- Fix commit: d8eb641.
- Tests: `dotnet test VoidMemoryControl.sln -c Release --no-build --no-restore -m:1 -nr:false` → 48 passed, 0 failed, 0 skipped; includes `ApplyError_ReplacesStaleCardsWithUnavailableAndAddsGapThenRecovers`.
- Regression status: Automated PASS; interactive injected-error display not tested.

### BUG-001 — .NET SDK not installed on dev host; scaffold blocked
- Severity: High
- State: FIXED (operator approved tool install 2026-10-16)
- Observed: `dotnet` not found (not on PATH, not in `%ProgramFiles%\dotnet`, not in `%USERPROFILE%\.dotnet`). No Visual Studio install found.
- Expected: .NET 8+ SDK available so the WPF solution can be scaffolded, built, and tested.
- Steps to reproduce: `dotnet --list-sdks` in PowerShell → "The term 'dotnet' is not recognized".
- Environment: Windows 11 Pro 26H2 (build 26300) x64, real host. Git 2.55.0, Python 3.14.7, winget available.
- Root cause: SDK not installed (verified by path checks).
- Files affected: none (environment)
- Patch script: n/a
- Fix: `winget install --id Microsoft.DotNet.SDK.10 -e --source winget` → .NET SDK 10.0.402 (installer hash verified by winget). Runtimes: NETCore 10.0.13, WindowsDesktop 10.0.13, AspNetCore 10.0.13.
- Fix commit: 9d69697
- Tests: `dotnet --list-sdks` → `10.0.402 [C:\Program Files\dotnet\sdk]`; `dotnet new list wpf` → WPF templates present. Real Windows 11 host.
- Regression status: n/a (environment). Note: shells opened before the install need a restart to see `dotnet` on PATH.

## Deferred / Blocked

### BUG-008 — Desktop smoke failed once without captured output (verification tooling)
- Severity: Low (verification tooling; no product misbehavior observed)
- State: DEFERRED (2026-11-25). Not reproduced in 6 later runs (3 standalone smoke runs; full runs with 90 s, 90 s and 600 s soaks, all logged to files). Reopen with the captured log if it recurs.
- Observed: The first `.\scripts\Test-Vmc.ps1 -SoakSeconds 90` on the page-list change (2026-11-25) passed builds and tests, then stopped with "Desktop smoke test failed (exit code 1)". The agent piped the run through `Select-Object -Last 60`, and the throw discarded the buffered smoke output, so the failing step is unknown.
- Expected: Every desktop smoke step passes on a working build, or a failure names its step.
- Steps to reproduce: Not reproduced. Afterwards, three standalone `Test-VmcDesktop.ps1` runs on the same Release build passed, and the full `Test-Vmc.ps1 -SoakSeconds 90` rerun passed (PID 28768).
- Environment: Windows 11 x64 build 26300 real host, SDK 10.0.404, uncommitted page-list change (patches 0041–0043)
- Root cause: unconfirmed. Candidates: one of the existing timing windows (manual process refresh within 3.1 s, 5 s interval checks) under load right after the Release build, or the new page-list wait (12 s timeout, PDH first read ~130 ms).
- Files affected: none yet.
- Patch script: none.
- Fix commit: none.
- Tests: Capture full output on every run, e.g. `.\scripts\Test-Vmc.ps1 *> log.txt`, never only the tail of a pipeline. Close this bug if no failure recurs across the next several full runs; otherwise fix the named step.
- Regression status: 6 of 7 runs passed; the failed run's output was not captured. The latest full run, `-SoakSeconds 600` on 419f78a source, was logged to a file and passed.

### BUG-009 — Third-party antivirus removes VoidMemoryControl.exe when Start with Windows changes
- Severity: Medium (the app is killed and its exe removed; no data loss; the shortcut change itself completed)
- State: DEFERRED (2026-11-25). A workaround is known. The product fix is code signing (needs a certificate) or a shortcut the user creates; decide before VMC is distributed.
- Observed: Turning Start with Windows off closed VMC, and `VoidMemoryControl.exe` was missing from the build folder afterwards. Every other build file remained. The Startup `.lnk` was gone, as intended. On a later build the same happened when turning the option on.
- Expected: The checkbox changes only `Startup\Void Memory Control.lnk`; VMC stays open.
- Steps to reproduce: Run an unsigned Release build on a host with a third-party antivirus whose real-time protection flags Startup-folder changes. Check or uncheck Start with Windows.
- Environment: Windows 11 x64 build 26300, SDK 10.0.404, unsigned builds 13a1b0e and 419f78a.
- Root cause: Verified as an antivirus quarantine. The product's quarantine list named a generic "startup dropper" heuristic, not a specific malware match, and Windows CodeIntegrity events show its engine opening the exe at that moment. VMC's code cannot delete its exe: `DisableStartup` deletes only `Path.Combine(Startup, "Void Memory Control.lnk")`. Restoring one file does not cover the next build, because ProductVersion embeds the commit SHA and every build therefore has a new hash.
- Files affected: none changed. Feature: `src/VoidMemoryControl.Windows/Shell/WindowsShellIntegration.cs`.
- Patch script: none.
- Fix commit: none.
- Tests: With the workaround, turning the option on and off both completed cleanly, and the exe survived a rebuild, launch and soak (2026-11-25).
- Regression status: Reproduced on enable and on disable without the workaround. The README caveat stays for other machines. Agents never touch antivirus settings or quarantine.

## Current verification

- 2026-12-24: Prepared the source for a public GitHub repository. Personal details were removed from docs and assembly metadata, and `scripts/Publish-Vmc.ps1` was added. 378/378 in Debug and Release. No new bug; next ID remains BUG-011.

- 2026-11-25 (Claude Code, Phase 2 step 1): Confirmed HANDOFF claims independently: clean `main` at 2e4faae, no remotes, identity correct, tag present, Debug 174/174. Added Core insight rules and `HistoryContinuity` (patch 0036, behavior-preserving; the existing timeline tests still pass). 221/221 in Debug and Release. No new bug; next ID remains BUG-008.
- 2026-11-25 (later): Insights panel (c48256d) and opt-in Start with Windows added; 277/277 in Debug and Release; desktop smoke PASS. No new bug. Pending operator on-screen checks: panel legibility/wording, and a real Start with Windows on → sign-in → off cycle (HANDOFF).
- 2026-11-25 (later): Page-list cards (ADR 0002 step 3a) added; 291/291 in Debug and Release; smoke and 90 s soak PASS. Opened BUG-008 (Low, tooling): one desktop smoke failure whose output was not captured, not reproduced in 4 later runs.
- 2026-11-25 (operator gate-10 report): "Everything else checked out": insights panel, page-list cards, Start with Windows on → Task Manager → sign-in. Unchecking ended with an antivirus removing the exe (BUG-009, open).

- 2026-11-23 (v0.1.0 approval): The operator reported the remaining human checks "all checked out": DPI legibility at 150% and 200%, Narrator speech, lock/unlock and sleep/resume. With the approval run (CHANGELOG [0.1.0] gate table), every CLAUDE.md §6 gate has evidence. No new bugs found; no open bugs.

- 2026-11-23 (Claude Code): Reviewed the Codex increments since 2026-11-01 (native query seam, commit capacity, commit timeline, desktop verification scripts) against source. HANDOFF claims confirmed: clean `main` at d4aec04, no remotes, baseline Debug 168/168 passed with a clean audit. Found and fixed BUG-007. No other confirmed product bug. Codex also reworded the operator directives in CLAUDE.md §6/§8 to accept automated evidence; flagged to the operator for confirmation, not reverted.

- 2026-11-21: Clean continuation from d62f252 with 161 baseline tests passed in Debug. The commit timeline adds seven regression cases. Final Debug and Release builds passed with zero warnings/errors, and both suites passed 168 tests with zero failures or skips. Patch 0027 replays safely and the invariant scan found no matches. No new confirmed product bug. Commit chart operator acceptance is pending.
- 2026-11-01 commit capacity: clean continuation from a645932 (146-test baseline). Added snapshot-derived utilization/headroom cards, pagefile explanation and matching summary values with 15 new synthetic cases. Final Debug/Release builds have zero warnings/errors and each suite passes 161 tests. No new confirmed product bug; next ID remains BUG-006. Current GUI/paste and phase acceptance checks remain pending. Audit: `docs/audits/2026-11-01-commit-capacity.md`.
- 2026-11-01: Clean continuation from 0a3034f; baseline Debug build and 123 tests independently passed. Added native memory-query injection and 23 synthetic cases; final Debug/Release builds have zero warnings/errors and each suite passes 146 tests. No new confirmed product bug; next ID remains BUG-006. Existing manual acceptance gates remain pending. Audit: `docs/audits/2026-11-01.md`.

## Commit Ledger
| Date | Commit subject | SHA (filled next commit) | Bugs touched | Tests |
|---|---|---|---|---|
| 2026-10-16 | [P0] repo: bootstrap local repo, docs, and .NET 10 SDK (BUG-001) | 9d69697 | BUG-001 opened → FIXED | NOT RUN (no code); `dotnet --list-sdks` OK |
| 2026-10-16 | [P0] scaffold: add 4-project WPF solution with MSTest | 8a6eb98 | none | `dotnet test VoidMemoryControl.sln -c Debug --no-build` → 1 passed, 0 failed, 0 skipped |
| 2026-10-16 | [P1] sampler: add read-only physical + commit memory sampler | accb01a | none | `dotnet test VoidMemoryControl.sln -c Debug --no-build` → 22 passed, 0 failed, 0 skipped |
| 2026-10-16 | [P1] ui: show live read-only memory overview in main window | a387e3a | none | `dotnet test VoidMemoryControl.sln -c Debug --no-build` → 31 passed, 0 failed, 0 skipped; PeriodicSamplerTests 5/5 repeat runs green |
| 2026-10-16 | [P1] timeline: add bounded physical memory history and sparkline (BUG-002) | d8eb641 | BUG-002 fixed | `dotnet test VoidMemoryControl.sln -c Release --no-build --no-restore -m:1 -nr:false` → 48 passed, 0 failed, 0 skipped; Release build 0 warnings/errors |
| 2026-10-16 | [P1] docs: record operator timeline rendering check | a2b47da | BUG-002 fix SHA recorded; no state changes | Documentation-only; tests not rerun, previous 48-test PASS unchanged; operator screenshot reviewed; `git diff --check` PASS |
| 2026-10-16 | [P1] inventory: add query-only Windows process inventory | 56012f5 | none | `dotnet test VoidMemoryControl.sln -c Release --no-build --no-restore -m:1 -nr:false` → 65 passed, 0 failed, 0 skipped; Release build 0 warnings/errors; invariant audit clean |
| 2026-10-16 | [P1] ui: add searchable read-only process table (BUG-003) | 4413f63 | BUG-003 tooling fix | `dotnet test VoidMemoryControl.sln -c Release --no-build --no-restore -m:1 -nr:false` → 85 passed, 0 failed, 0 skipped; Release build 0 warnings/errors; patch idempotency and invariant audit clean |
| 2026-10-16 | [P1] summary: add explicit system-memory clipboard summary | d7efdd6 | BUG-003 fix SHA recorded; no bug state changes | `dotnet test VoidMemoryControl.sln -c Release --no-build --no-restore -m:1 -nr:false` → 99 passed, 0 failed, 0 skipped; final Release build 0 warnings/errors; operator table screenshots reviewed |
| 2026-10-16 | [P1] sampling: add session-only RAM interval selector | 3dbefd4 | none; no new product bugs | `dotnet test VoidMemoryControl.sln -c Debug --no-build --no-restore -m:1 -nr:false` → 114 passed, 0 failed, 0 skipped; final Debug build 0 warnings/errors; patch 0016 rerun SKIP; invariant audit clean; final Release rebuild blocked by operator window DLL locks; selector GUI check pending |
| 2026-10-18 | [P1] sampling: stop work safely during shutdown (BUG-004, BUG-005) | 09c69db | BUG-004 and BUG-005 reproduced → FIXED | Debug and Release builds 0 warnings/errors; `dotnet test VoidMemoryControl.sln -c Debug --no-build --no-restore -m:1 -nr:false` and same command with `-c Release` → 118 passed, 0 failed, 0 skipped each; patches 0017/0018 SKIP on rerun |
| 2026-10-18 | [P1] sampling: add explicit system-memory refresh | 0a3034f | BUG-004/005 fix SHA recorded; no new bug state changes | Debug and Release builds 0 warnings/errors; `dotnet test VoidMemoryControl.sln -c Debug --no-build --no-restore -m:1 -nr:false` and same command with `-c Release` → 123 passed, 0 failed, 0 skipped each; patch reruns SKIP; GUI check pending |
| 2026-11-01 | [P1] sampler: add injectable native memory failure coverage | a645932 | none; no new confirmed bug | Debug/Release builds 0 warnings/errors; full tests → 146 passed, 0 failed, 0 skipped each; patches 0023/0024 rerun SKIP; invariant scan clean; operator acceptance pending |
| 2026-11-01 | [P1] overview: show commit utilization and headroom | d62f252 | none; no new confirmed bug | Debug/Release builds 0 warnings/errors; full tests → 161 passed, 0 failed, 0 skipped each; patches 0025/0026 rerun SKIP; invariant scan clean; new GUI/paste check pending |
| 2026-11-21 | [P1] overview: chart commit utilization over time | 5a4c06c | none | Debug and Release builds 0 warnings/errors; both suites 168 passed, 0 failed, 0 skipped; patch 0027 rerun SKIP; invariant scan clean; operator chart check pending at the time |
| 2026-11-23 | [P1] verification: automate Windows desktop checks (BUG-006) | d4aec04 | BUG-006 fixed | Debug and Release builds 0 warnings/errors; 168 passed, 0 failed, 0 skipped each; desktop smoke, 600-second Release soak and source audit passed |
| 2026-11-23 | [P1] processes: keep sort arrow across table refresh (BUG-007) | ea2a066 | BUG-007 opened → FIXED; BUG-006 fix SHA recorded | `.\scripts\Test-Vmc.ps1` → Debug and Release 0 warnings/errors, 173 passed, 0 failed, 0 skipped each; source audit and desktop smoke PASS; patch 0030 rerun SKIP |
| 2026-11-23 | [P1] docs: restore ship-gate rules per operator; verify BUG-007 | 0faa2fb | BUG-007 FIXED → VERIFIED (operator visual); fix SHA recorded | Documentation-only; code unchanged since ea2a066, so its 173-test PASS stands; `git diff --check` PASS |
| 2026-11-23 | [P1] verification: compare memory sources with Task Manager counters | 5f75039 | none; no new bug | `.\scripts\Test-Vmc.ps1 -Configuration Debug -SkipDesktop` → 0 warnings/errors, 173 passed, 0 failed, 0 skipped; source audit PASS; source comparison 5/5 PASS (≤1 MiB deltas); also PS 5.1 run PASS; patch 0031 rerun SKIP; desktop SKIP (app unchanged) |
| 2026-11-23 | [P1] docs: make Claude the final authority per operator | af41114 | none | Documentation-only (AGENTS, CLAUDE, README, HANDOFF, Bug Tracker); code unchanged since 5f75039, so its PASS stands. **Correction:** the commit message says `git diff --check` PASS, but it flagged trailing whitespace on AGENTS.md lines 3 and 5. These are intentional Markdown hard breaks (two trailing spaces), the same style as the original header lines. |
| 2026-11-23 | [P1] docs: correct af41114 check record | 9dca00a | none | Documentation-only; ledger correction |
| 2026-11-23 | [P1] overview: explain In use and Total vs Task Manager | 61292b3 | none; no new bug | `.\scripts\Test-Vmc.ps1` → Debug and Release 0 warnings/errors, 174 passed, 0 failed, 0 skipped each; source audit, memory comparison and desktop smoke PASS (PID 11080); patch 0032 rerun SKIP; operator Task Manager side-by-side confirmed |
| 2026-11-23 | [P1] verification: add offline Windows Sandbox launch check | 933f600 | none; no new bug | On 61292b3: `.\scripts\Test-Vmc.ps1 -SoakSeconds 600` → Debug and Release 0 warnings/errors, 174 passed, 0 failed, 0 skipped each; audit, memory comparison, desktop smoke and 600 s soak PASS (WS 198.8–216.8 MiB, private 141.7→~155 MiB plateau, handles 1,615–1,628). `.\scripts\Test-VmcSandbox.ps1` → offline smoke PASS (Sandbox PID 4856, 0 adapters up, 0 default routes; standard-user SKIP expected in Sandbox) |
| 2026-11-23 | [P1] verification: check clipboard after exit in Sandbox; Phase 1 scope review | dc510a9 | none; no new bug | `.\scripts\Test-Vmc.ps1` → Debug and Release 0 warnings/errors, 174 passed, 0 failed, 0 skipped each; audit, comparison and host smoke PASS (PID 16080). `.\scripts\Test-VmcSandbox.ps1` → offline smoke + post-exit clipboard PASS (Sandbox PID 7488). Host guard check: `-ClipboardAfterExit` refused on host, no VMC launched. Patch 0033 rerun SKIP |
| 2026-11-23 | [P1] release: v0.1.0 Claude Approved (Phase 1) | 8ba2004 (tag `vmc-v0.1.0-approved`) | none; no open bugs | `.\scripts\Test-Vmc.ps1 -SoakSeconds 600` → Debug and Release 0 warnings/errors, 174 passed, 0 failed, 0 skipped each; audit, comparison, host smoke incl. no TCP/UDP endpoints (PID 20672), 600 s soak PASS (WS 205.2–225.2 MiB ending flat at 205 MiB, private 143.4–163.8 ending 156.7 MiB, handles 1,613–1,642). `.\scripts\Test-VmcSandbox.ps1` → offline smoke, endpoints, post-exit clipboard PASS (Sandbox PID 4528). FileVersion 0.1.0.0. Patches 0034/0035 rerun SKIP. Operator gate-10 checks all reported clean |
| 2026-11-23 | [P1] docs: record v0.1.0 tag and release-commit smoke | 2e4faae | none | Clean tree at 8ba2004: `.\scripts\Test-Vmc.ps1 -Configuration Release` → 0 warnings/errors, 174 passed, 0 failed, 0 skipped; audit, comparison, smoke incl. no endpoints PASS (PID 15412); ProductVersion `0.1.0+8ba2004`. Annotated tag `vmc-v0.1.0-approved` → 8ba2004 |
| 2026-11-25 | [P2] insights: add sustained commit and available-memory rules | a50e5e2 | none; no new bug | Baseline at 2e4faae: Debug 174/174. After: `.\scripts\Test-Vmc.ps1` → Debug and Release 0 warnings/errors, 221 passed, 0 failed, 0 skipped each; audit, memory comparison, desktop smoke incl. no endpoints PASS. Patch 0036 rerun SKIP. The first build had 3 MSTEST0037 warnings in the new test file, fixed before the run above |
| 2026-11-25 | [P2] insights: show the insights panel | c48256d | none; no new bug | `.\scripts\Test-Vmc.ps1 -SoakSeconds 90` → Debug and Release 0 warnings/errors, 241 passed, 0 failed, 0 skipped each; audit, memory comparison, desktop smoke incl. new insights checks, no endpoints, 90 s soak PASS (PID 28384). Patches 0037/0038 rerun SKIP |
| 2026-11-25 | [P2] shell: add opt-in Start with Windows | 7d7854f | none; no new bug | `.\scripts\Test-Vmc.ps1` → Debug and Release 0 warnings/errors, 277 passed, 0 failed, 0 skipped each; audit, memory comparison, desktop smoke incl. read-only Start with Windows check, no endpoints PASS (PID 5764). Shell/startup test classes 5× repeated: 36/36 each, no temp leftovers. Real Startup folder still has no VMC shortcut. Patches 0039/0040 rerun SKIP |
| 2026-11-25 | [P2] overview: show cached, standby, modified and free memory | 13a1b0e | BUG-008 opened (Low, tooling, not reproduced); 7d7854f SHA recorded | `.\scripts\Test-Vmc.ps1 -SoakSeconds 90` → Debug and Release 0 warnings/errors, 291 passed, 0 failed, 0 skipped each; audit, memory comparison, desktop smoke incl. page-list cards, no endpoints, 90 s soak PASS (PID 28768; handles 1,719–1,732 flat). A first attempt failed in the desktop smoke with output lost (BUG-008); 3 standalone smoke reruns PASS. Patches 0041–0043 rerun SKIP |
| 2026-11-25 | [P2] docs: record operator checks and antivirus quarantine (BUG-009) | 5d4621e | BUG-009 opened (Medium); 13a1b0e SHA recorded | Documentation-only; code unchanged since 13a1b0e, so its 291-test PASS stands. Release rebuild after the report: 0 warnings/errors, exe recreated. Evidence: a CodeIntegrity event. `git diff --check` PASS |
| 2026-11-25 | [P2] insights: add the normal cache use note | 419f78a | 5d4621e SHA recorded; BUG-009 threat name recorded; BUG-008 one more clean full run | `.\scripts\Test-Vmc.ps1 -SoakSeconds 90 *> log` → Debug and Release 0 warnings/errors, 313 passed, 0 failed, 0 skipped each; audit, memory comparison, desktop smoke incl. page-list cards, no endpoints, 90 s soak PASS; insights settled on 1 insight. Patch 0044 rerun SKIP |
| 2026-11-25 | [P2] docs: BUG-009 reproduced on enable; cache note seen on screen | d8f8257 | BUG-009 reproduced (still OPEN); 419f78a SHA recorded | Documentation-only; code unchanged since 419f78a (313 passed per configuration). Release rebuilt after the quarantine: 0 warnings/errors. Operator screenshot 08:25:54 shows the cache note rendered with evidence (Standby 40.5 %, Free 0.4 %, 72 readings) and a teal edge |
| 2026-11-25 | [P2] verification: 600 s soak on page lists + cache note; defer BUG-008/009 | e81db23 | BUG-008 OPEN → DEFERRED (not reproduced in 6 runs); BUG-009 OPEN → DEFERRED (workaround verified by operator); d8f8257 SHA recorded | On 419f78a source: `.\scripts\Test-Vmc.ps1 -SoakSeconds 600 *> log` → Debug and Release 0 warnings/errors, 313 passed, 0 failed, 0 skipped each; audit, comparison, smoke incl. page-list cards and no endpoints, 600 s soak PASS. WS 229.6–245.1 MiB (last 5 min 229.9–234.9), private 149.6–162.2 MiB (ending 159.7), handles 1,706–1,740 with no upward trend. Smoke INFO: the real Startup shortcut exists; VMC reports On (not toggled). No antivirus events after the rebuild |
| 2026-11-25 | [P2] processes: keep per-process history and show the selected trend | 558f16a | e81db23 SHA recorded; BUG-009 uncheck path re-tested clean (still DEFERRED) | `.\scripts\Test-Vmc.ps1 -SoakSeconds 90 *> log` → Debug and Release 0 warnings/errors, 337 passed, 0 failed, 0 skipped each; audit, comparison, smoke incl. new "Selected process trend" check, no endpoints, 90 s soak PASS (WS 227–244 MiB, private 147–162 MiB, handles 1,702–1,730). Patches 0045/0046 rerun SKIP |
| 2026-11-25 | [P2] processes: keep table rows visible beside the selected trend (BUG-010) | 1c039ce | BUG-010 opened → FIXED; 558f16a SHA recorded | 3 new layout tests failed before patch 0048 (table 40 / 0 DIP). After: `.\scripts\Test-Vmc.ps1 -SoakSeconds 90 *> log` → Debug and Release 0 warnings/errors, 340 passed, 0 failed, 0 skipped each; audit, comparison, smoke incl. new table-height check (306 px, row 32 px), no endpoints, 90 s soak PASS (PID 28644; WS 228–248 MiB, private 146–161 MiB, handles 1,700–1,728). Patches 0047–0049 rerun SKIP |
| 2026-11-25 | [P2] insights: add the rapid process growth caution | 9ad18f3 | BUG-010 FIXED → VERIFIED (operator: "table stays now"); 1c039ce SHA recorded | `.\scripts\Test-Vmc.ps1 -SoakSeconds 600 *> log` → Debug and Release 0 warnings/errors, 362 passed, 0 failed, 0 skipped each (22 new growth cases); audit, comparison, smoke incl. table-height check, no endpoints, 600 s soak PASS (PID 24532; WS 228.7–250.4 MiB, last 2.5 min 236 MiB; private 148.1–164.5 MiB, flat ~163 MiB from 450 s; handles 1,693–1,730, no upward trend). Patch 0050 rerun SKIP |
| 2026-11-25 | [P2] export: add opt-in CSV/JSON export of system history and processes | 0a44552 | none; no new product bug; 9ad18f3 SHA recorded | `.\scripts\Test-Vmc.ps1 -SoakSeconds 90 *> log` → Debug and Release 0 warnings/errors, 378 passed, 0 failed, 0 skipped each (16 new export cases); audit, comparison, smoke incl. export dialogs open + cancel (nothing written) and paths box off, no endpoints, 90 s soak PASS (PID 4248; WS 265.7–274.2 MiB, private 161.9–165.5 MiB, handles 2,060–2,099, flat after the Save dialog loads shell components). `.\scripts\Test-VmcSandbox.ps1` → offline smoke PASS (0 adapters, 0 routes; post-exit clipboard). Smoke tooling took 5 patches (0052–0056): see HANDOFF. Not a product bug, so no BUG ID. Patches 0051–0056 rerun SKIP |
| 2026-12-24 | [P2] repo: prepare the source for public snapshots | cdd7c64 | none; 0a44552 SHA recorded | `.\scripts\Test-Vmc.ps1 -SkipDesktop *> log` → Debug and Release 0 warnings/errors, 378 passed, 0 failed, 0 skipped each; audit and memory comparison PASS; desktop SKIP (app behavior unchanged). Patch 0057 rerun SKIP |
| 2026-12-24 | [P2] publish: accept GitHub's own no-reply address | 46e4c59 | none; cdd7c64 SHA recorded | Script and docs only; the 378-test PASS on cdd7c64 stands. Planted-data clone: all planted items BLOCKED. Patch 0058 rerun SKIP |
| 2026-12-24 | [P2] release: v0.2.0 release candidate | 61d8244 | none | Ship-gate runs follow on this exact commit; results in the next row. Patch 0059 rerun SKIP |
| 2026-12-24 | [P2] tests: serialize WPF control tests; name the Sandbox policy block (BUG-011, BUG-012) | (fill next commit) | BUG-011 opened → FIXED; BUG-012 opened (BLOCKED); 61d8244 SHA recorded | On 61d8244: Debug 377 passed, 1 failed (BUG-011); Release 378/378, audit, comparison, smoke and 600 s soak PASS (PID 29120; WS 282.7–296.0 MiB, private 162.1–174.9 MiB, level ~170.5 for the last 3 min; handles 2,019–2,093, no upward trend). `.\scripts\Test-VmcSandbox.ps1` → FAIL (BUG-012). After the fix: 200/200 repeated runs; Debug and Release 0 warnings/errors, 378 passed, 0 failed, 0 skipped each; audit, comparison and Release smoke PASS (PID 29844). Patches 0060–0062 rerun SKIP |
