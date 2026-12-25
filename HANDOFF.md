# HANDOFF — VOID MEMORY CONTROL

Updated 2026-12-24 by Claude Code (Opus 5.6). **Phase 2 is feature-complete (ADR 0002 steps 1–5). The project now publishes to a public GitHub repository. Next: the v0.2.0 ship gate.**

## Current checkout

- Local history is private. `origin` is the public repository, which receives snapshots through `scripts/Publish-Vmc.ps1` only (`CLAUDE.md` §2). SHAs below are local commits.
- Phase 1 release: v0.1.0, commit 8ba2004, tag `vmc-v0.1.0-approved`. The version is still 0.1.0.
- No open bugs. Next bug ID: BUG-011. Deferred: BUG-008 (Low, tooling), BUG-009 (Medium, antivirus and unsigned builds). Next patch number: 0059.

## This session (2026-12-24)

- The operator asked to continue development and to start pushing to GitHub with nothing personal in the repo.
- Removed personal and machine-specific details from CLAUDE.md, README, Bug Tracker, HANDOFF, two audit records and the assembly Company metadata (patch 0057).
- Added `scripts/Publish-Vmc.ps1`, and updated `CLAUDE.md` §2 to match.
- `.\scripts\Test-Vmc.ps1 -SkipDesktop *> log` → Debug and Release 0 warnings/errors, 378 passed, 0 failed, 0 skipped each; audit and memory comparison PASS.

## Pending operator items (gate 10, human-only)

1. In the Release build, click **Export processes…**, save as CSV and open it: no path column, names and numbers readable.
2. Check **Include executable paths**, export as JSON, and confirm `executablePath` appears.
3. Click **Export system history…**, save as CSV, and confirm one row per reading.
4. Say whether the Export card's wording and placement (bottom of the left column) work.
5. If the "private bytes rose quickly" caution ever appears, say whether its wording and thresholds (512 MiB, 50 %, 3 min) feel right. The cache-note thresholds (10 % Free, 25 % Standby) are provisional too.

## Next single task

**v0.2.0 ship-gate run (`CLAUDE.md` §6):** set the version to 0.2.0, commit, run the automated gates on that commit (600 s soak, Sandbox), get the operator's checks above, then record "Claude Approved ✔" and tag.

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
