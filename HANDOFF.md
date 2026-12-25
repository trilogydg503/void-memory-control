# HANDOFF — VOID MEMORY CONTROL

Updated 2026-12-24 by Claude Code (Opus 5.6). **Phase 2 is feature-complete (ADR 0002 steps 1–5). The project now publishes to a public GitHub repository. Next: the v0.2.0 ship gate.**

## Current checkout

- Local history is private. `origin` is the public repository, which receives snapshots through `scripts/Publish-Vmc.ps1` only (`CLAUDE.md` §2). SHAs below are local commits.
- Phase 1 release: v0.1.0, commit 8ba2004, tag `vmc-v0.1.0-approved`. The version is 0.2.0 (release candidate, not approved).
- Open: BUG-012 (Medium, BLOCKED). Next bug ID: BUG-013. Deferred: BUG-008 (Low, tooling), BUG-009 (Medium, antivirus and unsigned builds). Next patch number: 0063.

## This session (2026-12-24)

- The operator asked to continue development and to start pushing to GitHub with nothing personal in the repo.
- Removed personal and machine-specific details from CLAUDE.md, README, Bug Tracker, HANDOFF, two audit records and the assembly Company metadata (patch 0057).
- Added `scripts/Publish-Vmc.ps1`, and updated `CLAUDE.md` §2 to match.
- `.\scripts\Test-Vmc.ps1 -SkipDesktop *> log` → Debug and Release 0 warnings/errors, 378 passed, 0 failed, 0 skipped each; audit and memory comparison PASS.

- Release candidate 61d8244: 600 s Release soak PASS. Working set 282.7–296.0 MiB. Private bytes 162.1–174.9 MiB, level at about 170.5 MiB for the last 3 minutes. Handles 2,093 → 2,022. Judgment: bounded.
- Fixed BUG-011, an intermittent WPF test race. After it: Debug and Release 378/378, audit, comparison and Release smoke PASS. Product code is unchanged since the soak.
- `.\scripts\Test-VmcSandbox.ps1` FAILS: the guest's Smart App Control blocks the unsigned exe (BUG-012).

## Ship gate status for v0.2.0 (not approved)

| Gates | Status |
|---|---|
| 1–5, 8 | Evidence above |
| 6 | **Pending.** Code audit and no-endpoint checks PASS. The offline launch needs signed builds or an operator run with networking disconnected |
| 7 | No open Critical/High bugs |
| 9 | Docs current |
| 10 | **Pending.** Operator checks below |

## Pending operator items

0. Offline launch (gate 6): disconnect networking, open the Release build, confirm live readings appear, close it, reconnect. Or decide on code signing.


1. In the Release build, click **Export processes…**, save as CSV and open it: no path column, names and numbers readable.
2. Check **Include executable paths**, export as JSON, and confirm `executablePath` appears.
3. Click **Export system history…**, save as CSV, and confirm one row per reading.
4. Say whether the Export card's wording and placement (bottom of the left column) work.
5. If the "private bytes rose quickly" caution ever appears, say whether its wording and thresholds (512 MiB, 50 %, 3 min) feel right. The cache-note thresholds (10 % Free, 25 % Standby) are provisional too.

## Next single task

**Finish the v0.2.0 ship gate (`CLAUDE.md` §6):** get the operator's reports above. Then rebuild and smoke-test the release commit, record "Claude Approved ✔" in CHANGELOG, and tag locally.

## Verification toolkit

| Command | Covers |
|---|---|
| `.\scripts\Test-Vmc.ps1 [-SoakSeconds 600] *> log.txt` | Builds, 378 tests, invariant audit, memory comparison, desktop smoke, optional soak. Always redirect to a file |
| `.\scripts\Test-VmcSandbox.ps1` | Offline launch in Windows Sandbox, endpoint check, clipboard after exit |
| `.\scripts\Compare-VmcMemory.ps1` | Task Manager-style breakdown and source agreement |
| `.\scripts\Publish-Vmc.ps1 [-Push]` | Personal-data checks, then a snapshot commit on the public `main` |

## Boundaries

- No process actions until Phase 3, behind PID + creation-time checks, protection checks and confirmation.
- Insights never suggest closing, trimming or purging anything.
- `WindowsShellIntegration` writes only the Startup shortcut, only on the user's click. `FileExportWriter` writes only the file the user picked. Tests and smoke never write the real Startup folder or registry value, and never save through the real dialog.
- Never touch security tools, their settings or their quarantine.
- New NuGet dependencies need operator approval. Explicit staging, Python patch scripts for existing source, and never replay historical patch scripts wholesale.
