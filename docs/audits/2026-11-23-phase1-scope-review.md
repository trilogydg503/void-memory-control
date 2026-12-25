# Phase 1 scope review — 2026-11-23

Claude Code (final authority per CLAUDE.md §0). This compares AGENTS.md §2 (Phase 0–1), §4, §5 and §6 with the source and recorded evidence at `main` after patch 0033. Legend: **DONE** (evidence cited), **DEFERRED** (out of Phase 1, with reason), **PENDING** (needs evidence before Claude Approved).

## Phase 0: research, scaffold, baseline

| Item | Status | Evidence |
|---|---|---|
| OS target, stack, dev environment, API availability | DONE | ADR 0001 (Accepted): C# / .NET 10 LTS / WPF on Windows 11 x64; ARCHITECTURE §1, §4 |
| Native integrations behind injectable interfaces | DONE | `IMemorySampler`/`IMemoryQuery`, `IProcessInventory`/`IProcessQuery`, `IClock`, `ITextClipboard`; `ArchitectureTests` keeps Core platform-free |
| Solution, layout, README, ADR, Bug Tracker, changelog, test project, reproducible local tests | DONE | Four-project sln; `scripts/Test-Vmc.ps1`, `Test-VmcDesktop.ps1`, `Test-VmcSandbox.ps1`, `Compare-VmcMemory.ps1` |
| Normal-user startup without UAC; admin-only data shown honestly | DONE | `asInvoker` manifest; host smoke `PASS Standard-user launch`; inaccessible fields show "unavailable" |

## Phase 1: read-only memory observatory

| AGENTS §2 item | Status | Evidence |
|---|---|---|
| Cards: total physical, in use / available | DONE | Cards + tooltips; counter-checked and operator-confirmed vs Task Manager (`2026-11-23-task-manager-comparison.md`) |
| Commit used / limit | DONE | Cards; counter agreement ≤1 MiB; utilization and headroom cards (2026-11-01) |
| Memory pressure | DONE | OS-reported memory load (`dwMemoryLoad`, never recomputed) and commit utilization; no "health %" by design (AGENTS §3.2) |
| Pagefile context | DONE | "COMMIT & PAGEFILES" explanation; size and occupancy deliberately not collected or inferred (ARCHITECTURE §4f) |
| Cached / standby / compressed, only when reliable | DEFERRED (optional) | Omitted. `Win32_PerfRawData_PerfOS_Memory` standby/modified counters now agree with `ullAvailPhys` (comparison script), so they are a candidate reliable source for Phase 2. Compressed has no documented counter here |
| Definition tooltip and source API on every metric | DONE | Every card and chart tooltip names its formula and API; shared constants in Core |
| Live timeline, adjustable interval (default ~1 s), bounded history | DONE | Physical and commit charts; 1/2/5 s selector (default 1); 300-point ring buffer; UIA smoke checks the selector |
| Pause polling while minimized/hidden | DONE | Smoke `PASS Sampling pauses while minimized and resumes on restore` |
| Process view: PID, name, working set, private bytes, start time, accessible path; sort and filter | DONE | `ProcessPanel`; UIA filter/refresh smoke; BUG-007 sort arrow VERIFIED |
| Per-process metrics labeled non-additive | DONE | Panel text and tooltips |
| Protected, exited, UWP/system, access-denied processes → "unavailable" | DONE | `ProcessInventoryTests` (denied/exited/field failures/PID reuse/budget); real-host query-only checks |
| Refresh, copy summary, accessible tooltips, IEC units, no network required | DONE (spoken output PENDING) | Manual memory and process refresh; Copy summary incl. post-exit clipboard in Sandbox (patch 0033); IEC formatter tests; offline Sandbox launch. Screen-reader speech not yet heard |

## AGENTS §5 UI baseline (Phase 1 parts)

| Item | Status | Notes |
|---|---|---|
| Top: identity, READ-ONLY mode, status, last sample time | DONE | Header shows identity, READ-ONLY badge and last sample time; source issues appear under the overview |
| Left: physical, commit, sparklines, cached-memory explanation | DONE | |
| Right: searchable, sortable process table with tooltips | DONE | |
| Bottom: diagnostics and details; optional session event feed | DONE / DEFERRED | Selected-process details and issues present; event feed is optional, deferred to Phase 2 |
| Responsive resizing, RDP, low-end GPU, reduced motion | DONE (basic) | MinWidth/MinHeight, independent scroll areas, no animations, software-renderable drawing |
| Dark/light OS and high-contrast needs | DEFERRED to Phase 4 | Dark palette only; themes and contrast are Phase 4 scope |

## AGENTS §6 gates and test matrix (Phase 1 relevant)

| Item | Status | Evidence / gap |
|---|---|---|
| Build, tests, unprivileged launch, repeated refresh, responsive UI, bounded VMC memory, errors surfaced | DONE | CLAUDE §6 gates 1–5 and 8 on 61292b3 (HANDOFF); BUG-002 covers surfaced errors |
| RAM/commit bounds, overflow, 32/64-bit, unit formatting | DONE | `MemorySourceFailureTests`, `MemoryModelTests`, `ByteFormatterTests` |
| Empty/inaccessible/protected/exiting/PID-reused/short-lived processes | DONE | Synthetic inventory tests |
| Minimize/restore, system time change, rapid filter/sort, process churn | DONE | UIA smoke; monotonic cadence and timeline clock tests; table tests |
| Sleep/resume, lock/unlock | **PENDING (human)** | Cannot be automated without suspending or locking the operator's session |
| Multiple displays / DPI scaling 100–200% | **PENDING (human)** | PerMonitorV2 manifest only; legibility not yet observed |
| Compare with Task Manager / Resource Monitor | DONE | Operator side-by-side 2026-11-23 |
| Offline startup | DONE | `Test-VmcSandbox.ps1`, networking disabled |
| No unsolicited outbound connections | DONE (audit + offline) | Source audit plus offline launch. Recommended hardening: assert in the host smoke that the VMC PID owns no TCP connections or UDP endpoints |
| Explorer/critical targets rejected; action confirmation matrix | DEFERRED to Phase 3 | No process actions exist (AGENTS §10.4) |
| Portable package and clean removal | DEFERRED to Phase 4 | |

## AGENTS §4 engineering items

| Item | Status | Notes |
|---|---|---|
| `IAppLog` (local-only log) | DEFERRED to Phase 3 | ARCHITECTURE listed it as Phase 1 but nothing in Phase 1 needs a log: errors are surfaced in the UI and no paths are logged. It is first required for action logging (AGENTS §2 Phase 3). ARCHITECTURE §3 corrected |
| Versioned settings schema / atomic persistence | N/A for Phase 1 | No settings are persisted (interval is session-only) |
| Pinned, licensed third-party packages | DONE | Only MSTest 4.0.2 (tests), operator-approved |

## Verdict

Phase 1 functional scope is **complete**. No open bugs. **Not yet Claude Approved.** The remaining evidence needs a person:

1. DPI legibility at 150% and 200%, plus a move between monitors with different scaling if one is available.
2. Narrator speech for the controls, cards and charts.
3. Sleep/resume and lock/unlock while VMC is open.

When those are reported clean, Claude Code can record "Claude Approved ✔" for v0.1.0 (Phase 1) in CHANGELOG and tag `vmc-v0.1.0-approved`.
