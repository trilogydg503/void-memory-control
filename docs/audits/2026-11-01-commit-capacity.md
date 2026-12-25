# 2026-11-01 — commit capacity overview

## Baseline and scope

- Clean local main at a645932; no remotes; repo-local identity verified; no running VMC instance observed. Existing four-project WPF/.NET 10 x64 app; SDK 10.0.402 on Windows build 26300. AGENTS/CLAUDE greenfield labels remain historical; Phase 1 is implemented but not signed off.
- Prior increment passed 146 tests in both configurations. This increment implements the next task from HANDOFF: snapshot-derived commit utilization/headroom and pagefile context.
- No new dependencies, native API reads, workers/timers, persistence, process actions or app network traffic. Production startup/composition and packaging are unchanged; no package was built or delivered.

## Implementation and semantics

- New `CommitCapacityReadout` computes percentage with decimal arithmetic and exact unsigned subtraction before IEC formatting. Missing commit and used-above-limit readings yield unavailable derived values with a static reason. Original used/limit cards are retained. Existing model validation rejects zero limit upstream.
- `MemoryReadout` contains capacity from that same snapshot. The existing view-model notification updates the new WPF cards; no extra state or sampling gate is introduced.
- UI includes formula/API tooltips, dynamic automation names and a visible explanation that headroom describes commit capacity. Pagefile size/occupancy are not collected or inferred. Percentages round to 0.1%, so 100.0% can coexist with a few bytes of headroom.
- Copy summary adds matching derived values and definitions using its existing snapshot/time/culture rules. Generated capacity reasons contain no raw diagnostic input. Existing privacy, bounded-output and fake clipboard tests remain applicable.
- Fifteen new test cases cover numerical boundaries, zero/full usage, culture, missing/inconsistent sources, changing limits, failure/recovery, notifications and summary content. A zero headroom means used equals current limit; invalid/missing readings never become a fabricated zero.
- API semantics checked against [PERFORMANCE_INFORMATION](https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-performance_information) and [Microsoft pagefile/commit documentation](https://learn.microsoft.com/en-us/troubleshoot/windows-client/performance/introduction-to-the-page-file). Derived formulas are documented in ARCHITECTURE §4f.

## Validation (actual Windows, restricted shell)

```powershell
dotnet build VoidMemoryControl.sln -c Debug --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
dotnet test VoidMemoryControl.sln -c Debug --no-build --no-restore -m:1 -nr:false --logger 'trx;LogFileName=commit-capacity-debug.trx'
dotnet build VoidMemoryControl.sln -c Release --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
dotnet test VoidMemoryControl.sln -c Release --no-build --no-restore -m:1 -nr:false --logger 'trx;LogFileName=commit-capacity-release.trx'
```

- Debug/Release builds: PASS, zero warnings/errors. Both suites: PASS, 161 passed, zero failed/skipped. Includes existing real-host read-only API checks; no app window or real clipboard write.
- Patches 0025/0026 applied with `python`; diffs reviewed before builds, reruns returned SKIP for every anchor, exit 0. Patch 0026 exposes the full pagefile explanation as its automation name instead of replacing it with a generic label, and updates patch 0025 to keep replay safe. Both final configurations rebuilt cleanly after that XAML adjustment.
- Forbidden-call source scan: zero matches for process/cache mutation, network clients, registry writes, elevation and scheduled tasks. `git diff --check`: PASS.
- Test results: ignored `tests/VoidMemoryControl.Tests/TestResults/commit-capacity-{debug,release}.trx`.

## Operator validation pending

Launch the latest Debug build with `dotnet run --project src\VoidMemoryControl.App -c Debug --no-build`. Check that the two new cards render and update, source/formula tooltips are available, and the pagefile explanation is readable while resizing/scrolling. Copy summary into a text editor and check the new fields/context and sample timestamp; copying does not resample. Screenshots, screen-reader behavior and native paste were not verified in this increment.

Existing no-UAC, Task Manager comparison, minimize/restore, offline startup, clipboard persistence after exit and 10+ minute whole-app resource gates remain pending. Automated success does not establish phase or release approval.
