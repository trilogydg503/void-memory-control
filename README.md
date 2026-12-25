# VOID MEMORY CONTROL (VMC)

A Windows 11 desktop **RAM observatory**: live, honest memory metrics, clear process ownership, and (much later) a deliberate, opt-in way to close a memory-heavy app you choose.

> **This is not a RAM booster.** VMC never "frees" RAM, never trims working sets, never purges standby/cache, and never claims savings. Windows uses spare RAM as cache on purpose. High usage is not automatically a problem.

## Status

| | |
|---|---|
| Phase | **2: explainable insights.** All planned features are built (`docs/adr/0002-phase2-insights.md`); v0.2.0 is a release candidate, **not approved yet**: the offline launch check (BUG-012) and the operator's on-screen checks are pending. Released: **v0.1.0, Claude Approved ✔ 2026-11-23** (Phase 1) |
| Date | 2026-12-24 |
| Last build | `.\scripts\Test-Vmc.ps1` → Debug and Release PASS, 0 warnings, 0 errors each, on Windows 11 x64 build 26300 |
| Last tests | 378 passed, 0 failed, 0 skipped per configuration; source audit, memory comparison and desktop smoke PASS. 600 s soak PASS: private bytes 162–175 MiB, level at about 170.5 MiB for the last 3 minutes; handles 2,093 → 2,022. `.\scripts\Test-VmcSandbox.ps1` **FAIL**: Windows blocked the unsigned exe (BUG-012). Full history: Commit Ledger in `Bug Tracker.md` |
| What works now | Live physical RAM and commit timelines, commit capacity cards, Cached/Standby/Modified/Free cards, process table with filter, sort, details and a private-bytes trend, Insights panel (sustained high commit, low available memory, rapid process growth, normal cache use), opt-in CSV/JSON export, opt-in Start with Windows, Copy summary, 1/2/5 s RAM interval, manual refresh. Runs as a standard user |
| Open bugs | BUG-012: Smart App Control can block unsigned builds. Deferred: BUG-008 (one unexplained smoke-test failure, not reproduced) and BUG-009 (an antivirus can quarantine unsigned builds when Start with Windows changes) |
| Process safety | Query-only. There is no code that closes, trims or changes a process |

2026-11-21: The overview plots **Commit utilization** below the physical RAM chart. Both charts read the same session history. The commit chart uses each sample’s own limit on a fixed 0–100% scale. Missing or inconsistent commit samples leave gaps. Interval changes and minimize/restore split the traces.

2026-11-01 commit-capacity increment: two cards show commit used / current limit as a percentage (rounded to one decimal place), and current limit minus used as IEC headroom. Both use the displayed snapshot. Missing commit or used above the current limit leaves derived capacity unavailable and shows the reason. Raw used/limit readings remain visible. Copy summary includes the same values and definitions. See `docs/audits/2026-11-01-commit-capacity.md` for that increment's commands and results.

2026-11-01 continuation: verified the previous 123-test baseline, then added an internal native memory-query seam and 23 synthetic cases covering independent API failures, invalid data, overflow, recovery, genuine zeroes and x64 layouts. Production still uses the same documented read-only APIs; no dependencies or UI behavior changed. Debug and Release each build with zero warnings/errors and pass all 146 tests. See `docs/audits/2026-11-01.md`. Phase 1 operator acceptance remains pending.

2026-10-18 audit: fixed late sampler work during shutdown (BUG-004) and repeated/disposed lifecycle handling (BUG-005). Native reads remain cooperative: an in-flight call must finish, then its late result is discarded. See `docs/audits/2026-10-18.md` for scope and remaining acceptance checks.

## Build / run / test

```powershell
dotnet restore
dotnet build VoidMemoryControl.sln -c Debug
dotnet test  VoidMemoryControl.sln -c Debug --no-build
dotnet run --project src\VoidMemoryControl.App
```

Requires the .NET 10 SDK on Windows 11 x64. The dev host uses 10.0.404 through the existing SDK roll-forward policy. Install: `winget install --id Microsoft.DotNet.SDK.10 -e --source winget`. Optional: set `DOTNET_CLI_TELEMETRY_OPTOUT=1` to stop the .NET *CLI* from sending usage data (VMC itself sends nothing). No admin rights required.

### Automated verification

After restoring dependencies, run from the repository root in PowerShell:

```powershell
.\scripts\Test-Vmc.ps1
.\scripts\Test-Vmc.ps1 -SoakSeconds 600
```

Both commands build and test Debug and Release, audit the read-only source, compare VMC's memory sources with the Windows counters behind Task Manager, and open a disposable instance of the Release build in the current Windows session. The desktop smoke test verifies live memory and process samples, chart names and roles, filtering and refresh, the RAM interval selector, minimize/restore, and clean exit. The second command also samples working set, private bytes and handle count for ten minutes at the default one-second RAM cadence. It checks that samples advance throughout the run. Resource counts are measurements for review.

Offline launch check (needs Windows Sandbox enabled; run after a Release build):

```powershell
.\scripts\Test-VmcSandbox.ps1
```

It opens a disposable Windows Sandbox with networking disabled. It maps the Release build, `scripts/` and the host .NET runtime read-only, so nothing is downloaded. Inside, it confirms that no adapter is up and no default route exists, then runs the same desktop smoke test. Results land in ignored `artifacts/sandbox/out/`, and the Sandbox shuts itself down.

Use `-Configuration Debug` to verify only Debug or `-SkipDesktop` to run without an interactive desktop. The regression suite writes TRX logs under `tests/VoidMemoryControl.Tests/TestResults/`. The desktop script only drives the VMC instance it launches and preserves the clipboard.

In the restricted agent shell, MSBuild workers/shared compiler pipes failed or timed out. Use the exact build/test flags in the Status table. Close a running app before rebuilding its configuration: Windows locks its DLLs. Preview the new build with:

```powershell
dotnet run --project src\VoidMemoryControl.App -c Debug --no-build
```

In the process panel, type an executable name or PID, click a column header to toggle sorting, and select a row for metadata. Unavailable sort values stay last in either direction. Refresh requests a new read only when a capture is idle and the window is visible. Keyboard: Alt+F focuses the filter, Alt+R refreshes; the table supports arrow-key selection. No paths are exported or logged by these controls.

Selecting a process also shows **Private bytes · this process · last 5 minutes**: a small chart and a summary such as "Private bytes over 4 min 55 s (60 readings): 312.0 MiB → 340.5 MiB (+28.5 MiB)".
- The chart is auto-scaled to that process's own range, with the low and high values printed beside it, so small changes can look large.
- The history follows one process identity (PID + creation time). A reused PID starts fresh, and a process whose creation time can't be read gets no trend.
- VMC keeps up to 60 readings (5 minutes) for each of up to 1,024 processes, in memory for this session only. It forgets a process once a complete inventory no longer lists it.
- Growth alone doesn't mean a leak, and nothing here closes or changes a process.
- In a short window the details pane scrolls, so the table always keeps room for a few rows.

The **Insights** strip at the bottom explains sustained conditions from this session's readings. It never acts on anything. An insight appears only when one of these has held in every reading for at least 60 continuous seconds, up to the latest reading:
- commit at or above 90% of its current limit
- available memory at or below 10% of total RAM

A process caution, **"A process's private bytes rose quickly"**, lists up to three processes whose private bytes rose by at least 512 MiB **and** 50 % over at least 3 minutes of continuous 5-second readings, and are still within 10 % of their highest. Each line shows name, PID, first → latest, the rise, duration, readings and highest. Growth alone is not a leak: caches, documents, browser tabs and games grow on purpose. VMC takes no action on any process. These thresholds are provisional.

A third kind is a **note**, not a caution, with a teal edge instead of amber: **"Small Free value is normal cache use"**. It appears when Free has stayed at or below 10% of RAM while Standby held at least 25%, for the same 60 seconds. It explains the common case where RAM looks full only because Windows keeps unused memory as cache.

Each insight shows its evidence: duration, reading count, start time, and latest/lowest/highest value. It also says what it cannot tell you. Otherwise the strip says it is collecting readings (any pause, minimize or interval change starts a new 60-second run), that there is no insight right now, or that the latest reading is unavailable. These thresholds are VMC heuristics, not Windows limits (`docs/adr/0002-phase2-insights.md`). Copy summary does not include insights.

**Start with Windows** (Alt+W, top right) is off by default. Checking it adds one shortcut, `Void Memory Control.lnk`, to your own Startup folder (`shell:startup`), and Windows then opens a normal VMC window when you sign in. Unchecking it removes only that shortcut. There is no admin prompt, registry run key, scheduled task, service or tray process. Task Manager → Startup apps lists it, and the status line under the checkbox says if you disabled it there.
- The shortcut starts the copy of VMC you turned it on from. If you later run a different build or move the folder, the status says the shortcut points at another location; uncheck and check again to repoint it.
- VMC never changes a different file that happens to use that name.
- Turn the option off before deleting a copy of VMC.
- Builds are unsigned. Where Windows **Smart App Control** is on, it can block VMC from starting (BUG-012). Do not turn that protection off just for VMC.
- Some antivirus products treat an unsigned program changing a Startup-folder shortcut as suspicious. One product quarantined VMC's exe when the option was changed (BUG-009). If that happens, restore the file and add an exclusion for VMC's folder only if you trust your copy, or leave the option off.

**Export** (bottom of the left column) saves this session's data to a file you choose. Nothing is written unless you click and pick a file, and nothing is uploaded.
- **Export system history…** (Alt+H) saves up to 300 RAM and commit readings, with no process data.
- **Export processes…** (Alt+O) saves every process in the latest capture, not only the filtered rows: PID, name, working set, private bytes, creation time and issues.
- In the Save dialog choose **CSV** (opens in a spreadsheet) or **JSON** (includes definitions and capture details). Values are raw bytes; empty or null means unavailable.
- **Include executable paths in process exports** (Alt+A) is off at every launch. Paths can include your user name.
- If saving fails, an existing file is left unchanged. In CSV, text starting with `=`, `+`, `-`, `@` or a tab gets a leading `'`, so a spreadsheet never runs it as a formula.

Click **Copy summary** (Alt+C), then paste into a text editor. Copy is disabled before the first sample and while a copy is in progress. It uses the last displayed sample, including unavailable values, and does not refresh memory. Confirmation names that sample's timestamp. It copies no process names, PIDs, paths or command lines. Clipboard errors show a retry message; there is no automatic copy or clipboard reading/backup. Windows paste into Notepad is operator-confirmed; persistence after VMC exits is checked automatically inside Windows Sandbox, whose clipboard is separate from yours.

**Cached, Standby, Modified, Free** break down where RAM outside "In use" sits, read from the Windows `\Memory` page-list counters:
- **Standby** is cached file and program data. Windows counts it as available and reuses it immediately when apps need memory.
- **Free** is free and zeroed pages. A small Free value next to a large standby cache is normal use, not a shortage.
- **Modified** is changed data waiting to be written to disk. It counts in VMC's In use, not in Available.
- **Cached** is standby plus modified, the same value Task Manager labels Cached.

These values are read just after Available, so standby + free can differ slightly from it. If the counters cannot be read, the cards say "unavailable" and the reason appears under the charts. The other cards are unaffected.

**Commit utilization** is derived from used / current limit, rounded to 0.1%; it can round to 100.0% while a small headroom remains. **Commit headroom** is current limit − used before formatting. Commit is memory Windows promises to back with RAM or pagefiles. The current limit can change, including when pagefiles grow. Headroom is capacity below that limit; pagefile size/occupancy and available physical RAM are separate quantities. VMC does not collect pagefile size or occupancy, infer them from RAM/commit differences, or rate system health from these cards. Tooltips name each formula and source API.

Choose **RAM interval (seconds)** above the overview cards (Alt+I focuses the selector). The choices are 1, 2 and 5 seconds, defaulting to 1 at every launch. A change or restore takes a reading on the next one-second timer pulse, then follows the selected cadence; process refresh still has its independent five-second gate. These are approximate intervals: a delayed worker/UI can skip readings without backfilling. A reading already in flight can finish with its original cadence. The chart keeps earlier readings, starts a segment at interval changes and pauses, and continues drawing at 2/5-second rates. No setting is saved.

Click **Refresh memory** (Alt+M) to request system RAM/commit readings on the next one-second pulse. The command waits for a displayed reading; repeated requests coalesce, and a busy read rejects another request with a retry message. It is disabled while minimized/hidden. The selected 1/2/5-second cadence continues from the requested reading; process refresh retains its independent schedule. Manual refresh alone does not break the chart. Copy summary still uses the last displayed sample.

After changing test framework references, restore before using `--no-restore`. The previous increment refreshed WPF test metadata using only the existing package cache:

```powershell
dotnet restore VoidMemoryControl.sln --source "$env:USERPROFILE\.nuget\packages" -m:1 -nr:false
```

## Safety model

- **Read-only by default.** Phases 0–2 contain no process-action code at all.
- No process is touched (close, kill, suspend, priority, affinity, trim) without a specific click and a visible result. Arrives only in Phase 3, behind PID + creation-time checks and confirmation.
- No OS surgery: no drivers, registry tweaks, services, pagefile edits, or cache purges.
- No hidden persistence and no network. **Opt-in** Start with Windows is a single per-user Startup-folder shortcut. It is **off by default**, written only when you check the box, visible in Task Manager → Startup apps, and removed when you uncheck it (ARCHITECTURE §6).
- Exports happen only when you click and pick a file. Executable paths are excluded unless you check the box, and nothing is uploaded.
- Honest permissions: never asks for admin to view RAM. Inaccessible values show as "unavailable," not zero.
- Per-process numbers are **not additive** to system totals.

Full rules: `AGENTS.md` §3.

## Known limitations

- Commit capacity is an instantaneous reading. Unit tests use fake clipboard writers. The real clipboard after exit is checked only inside Windows Sandbox, so the host clipboard is never replaced by tests.
- Process working sets include shared pages and do not sum to system physical use. Private bytes mean private committed memory, not private working set. Access-denied/exited rows may have no readable name/path. A capture can be partial when its budget expires; the budget cannot interrupt a native call already in progress.
- The two timelines share up to 300 session readings and plot the latest five minutes. Slower sampling can retain older readings beyond the visible window. The charts freeze with sampling while minimized or hidden.
- "In use" is total − available. It includes the modified page list (data waiting to be written to disk), which Task Manager/Resource Monitor show separately. VMC's In use therefore reads higher by that amount, about 0.13 GiB on the dev host. Total, Available and commit match the Windows counters to within 1 MiB (`.\scripts\Compare-VmcMemory.ps1`, `docs/audits/2026-11-23-task-manager-comparison.md`). VMC Total is usable RAM; Task Manager's headline figure is installed RAM, including hardware-reserved. The operator confirmed the Task Manager side-by-side on 2026-11-23, and the In use and Total tooltips and Copy summary now state these differences.
- Cached/Standby/Modified/Free come from a second source (PDH counters), read moments after `GlobalMemoryStatusEx`, so their parts don't add up exactly to Available. Compressed memory is not shown. Reading them keeps one local counter query open for the session: about 130 ms on the first reading, then about 0.01 ms, and about 100 extra handles.
- Visual legibility at different DPI settings and the spoken experience in a screen reader still need device-specific review when those surfaces change. Offline startup passed in Windows Sandbox with networking disabled (2026-11-23).

## Repository

The public repository receives snapshots of a private working copy, so one public commit can cover several development commits. Commit SHAs and tags named in `Bug Tracker.md`, `CHANGELOG.md` and `docs/` refer to that private history.

## Project docs

`AGENTS.md` (scope + invariants) · `ARCHITECTURE.md` · `Bug Tracker.md` · `CHANGELOG.md` · `HANDOFF.md` · `docs/adr/`
