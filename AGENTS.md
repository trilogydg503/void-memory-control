# AGENTS.md — VOID MEMORY CONTROL

> Project status: Phase 2 (explainable insights) in progress; Phase 1 shipped as v0.1.0. See `README.md` Status  
> Platform: Windows 11 desktop (x64), Windows 10 only if explicitly approved later  
> Owners: Codex + Claude Code, alternating agents. **Claude Code is the final authority** (operator directive 2026-11-23); see §0 and `CLAUDE.md` §0  
> Mission: Build a fast, trustworthy, visually distinctive desktop RAM observability and *opt-in* process management app. **Never manufacture free RAM at the expense of stability.**

## 0. Agent startup contract (EVERY SESSION)

1. Read this file completely, then `CLAUDE.md`, `README.md`, `ARCHITECTURE.md`, `Bug Tracker.md`, `HANDOFF.md`, and `CHANGELOG.md`, in that order. **`CLAUDE.md` is binding on every agent and is the final authority after the operator.** If it conflicts with this file, `CLAUDE.md` wins (operator directive 2026-11-23). Its git, commit, patching and ship-gate rules apply to you too. The §3 invariants below remain in force for every agent; only the operator can relax them.
2. Inspect repository, branch, git status, last commits, dependency manifests, executable entry points, current architecture, tests, and packaging. **Do not assume the files or app already exist.**
3. Report baseline and any contradictions before edits. Never discard user changes, reset branches, or overwrite another agent's in-progress work.
4. Plan the smallest safe increment, identify affected invariants and tests, then implement. If the user says *inspect only*, do not modify files.
5. Finish with tests, documentation, a fresh handoff, and a concise outcome report. Do not claim a test passed if it was not run.

## 1. Product vision and non-goals

**Working name:** VOID MEMORY CONTROL (VMC). A dark, compact, responsive utility with crisp typography, optional VOID-inspired glow, live RAM metrics, process ownership clarity, and a safe way to respond when a user explicitly wants to stop a memory-heavy app.

Core principle: Windows uses unused RAM as cache/standby memory; high usage is not automatically a problem. Memory compression, cache reclaim, and working set trimming are OS concerns. The app must **measure accurately, explain simply, and avoid snake-oil “boost” claims**.

**Explicit non-goals:** background mass termination; periodic forced trimming; blanket standby-list purges; registry “optimizations”; disabling SysMain, Defender, updates, paging, or memory compression; clearing critical process working sets; hidden elevation; driver installation; kernel hooks; process injection; undocumented Windows interfaces as required dependencies; telemetry or ads.

## 2. Scope and phased delivery

### Phase 0 — Research, scaffold, and baseline
- Confirm OS target, build stack, dev environment, and API availability. Recommended stack: **C# / .NET 8+ with WPF** (or WinUI 3 only if justified by reliable packaging and tests). Keep native Windows integrations behind injectable interfaces.
- Establish solution, project layout, README, architecture decision record, Bug Tracker, changelog, unit test project, CI or reproducible local test scripts.
- Confirm normal-user app startup works without UAC. Determine how admin-only information is represented without coercing elevation.

### Phase 1 — Read-only Memory Observatory (MVP)
- Overview cards for total physical RAM, in-use/available, commit used/limit, memory pressure, pagefile context, and optional cached/standby/compressed values **only when reliably available**. Label each metric with a definition/tool tip and source API.
- Live timeline with adjustable sampling interval (default ~1 second while foregrounded) and bounded history; pause polling while minimized/hidden where sensible.
- Process view: PID, executable name, working set, private bytes / private working set when source supports it, process start time, and accessible path; sort and filter. Distinguish categories: **per-process memory metrics are not additive to total physical use**.
- Gracefully handle protected, exited, UWP/system, and access-denied processes. Display “unavailable,” not fake zeroes.
- Refresh, copy summary, accessible tooltips, proper unit formatting (IEC MiB/GiB consistently), no network required.

### Phase 2 — Explainable recommendations
- Surface evidence-based insights, not “RAM health” percentages: sustained high commit, low available memory, rapid per-process growth, heavy pressure, and normal cached RAM usage.
- Every insight links to observable metrics, includes uncertainty, and avoids diagnosing a leak from one snapshot.
- Add a per-process trend view and optional local CSV/JSON export with explicit path selection and clear privacy notice (process names/paths can be sensitive).

### Phase 3 — Deliberate process action
- Process action workflow is **opt-in and disabled by default** until tested. First implement a read-only action preview.
- For eligible user-owned, non-protected processes offer: show details, open file location, and **request graceful close** where possible. If no graceful close path exists, explain that rather than promising one.
- **Force terminate** is an advanced, per-process, explicit confirmation step that states possible data loss. Never force-close Windows core services, shell infrastructure, security tools, the app itself, or protected/critical processes. Build a conservative blocklist plus runtime protection checks, but never rely on a blocklist alone.
- Verify PID **and process creation time** immediately before any action to guard against PID reuse. Confirm actual state after an action; log errors accurately. No “kill all,” no automatic scheduling, no stealth.
- Never elevate silently. If elevated control is ever offered, document exactly why it is needed and require user approval; default experience must not need admin rights.

### Phase 4 — Polish and distribution
- VOID-inspired visual themes (Crimson/Phosphor/Abyssal optional), buttery animations when enabled, reduced-motion support, scaling 100–200%+, keyboard access, contrast and screen-reader labeling.
- Tray mode optional, unambiguous quit behavior, no hidden watchdog or auto-start without opt-in. Cap background resource use and timers.
- Signed packaging if signing material is provided; otherwise clearly unsigned installer/portable build. Uninstall removes app-owned data without touching OS configuration.

## 3. Protected invariants — NO EXCEPTIONS

1. **Safety first:** do not terminate, suspend, alter priority/affinity, trim, or manipulate any process without a specific user gesture and clear result.
2. **No illusion:** never equate high RAM usage with poor performance; never claim RAM was “optimized” or calculate savings from estimates. Display current OS-reported readings separately from before/after deltas.
3. **No OS surgery:** no kernel driver, security bypass, registry cleaner, service tweaks, pagefile manipulation, global cache or standby clearing.
4. **No hidden persistence:** no autostart, scheduled task, service, tray residency, update checker, network traffic, or analytics by default.
5. **Privacy:** local-first; no process inventory uploads. Exports require user action and destination choice; avoid writing full paths or command lines to routine logs.
6. **Reliability:** timeouts/cancellation; stale PID protection; exception isolation per process; no blocking UI thread; no infinite polling, unbounded memory history, timer proliferation, or thread leakage.
7. **Honest permissions:** no admin demand to view RAM; inaccessible metrics/actions are labeled as such, not bypassed.
8. **Audio/gaming-aware:** never kill or trim the foreground game, audio streamer, browser, recording app, or any other process on behalf of a guessed “optimization.”
9. **Reversibility:** only user-approved process close actions (inherently not reversible) after a warning. App settings changes must be reversible; no destructive defaults.
10. **No HEREDOC** in implementation/patch workflows. For Windows scripts prefer PowerShell commands, checked-in `.ps1` scripts, or small explicit Python patch scripts; no giant inline shell heredocs or fragile bulk regex rewriting.

## 4. Engineering discipline

- Keep sampling, OS access, business rules, process guard, and UI view models separate. No Windows API calls buried in click handlers.
- Depend on documented supported Windows interfaces where practical; cite APIs and define how each quantity is computed. For example, system physical/commit data may use `GlobalMemoryStatusEx` and performance counters where available; process figures may use `GetProcessMemoryInfo` with permission checks. Validate units and semantic differences on real Windows 11.
- Use narrow interfaces (`IMemorySampler`, `IProcessInventory`, `IProcessActionService`, `IClock`, `IAppLog`) to enable synthetic tests. Sampling and actions are independently testable.
- Default sampler is read-only. Do not add `EmptyWorkingSet`, global standby purge, or blanket `taskkill` as a feature.
- Enforce capped sample buffers, reasonable frequency, concurrency gates, cancellation on exit, and no busy loops.
- Handle changing process lists, unexpected exits, protected processes, PID recycling, WMI/perf-counter failures, sleep/resume, and multi-monitor DPI changes.
- Versioned settings schema and atomic persistence with safe defaults; secrets not required. No surprise external dependencies.
- Third-party packages must be justified, license checked, and pinned. No unreviewed downloaded executables.
- Small, focused diffs; no unrelated formatting churn; never modify user files beyond repo scope; never `git reset --hard`, force push, or delete without explicit instruction.

## 5. UI layout baseline

- **Top:** VOID MEMORY CONTROL identity, current mode `READ-ONLY` or `MANUAL CONTROL`, system status and last sample time.
- **Main left:** physical RAM in use and available; commit pressure; sparklines; explanation of cached memory.
- **Main right:** searchable process table with sortable columns, accessible units, tooltips for each measurement.
- **Bottom:** diagnostic explanations, action preview/details, optional session event feed (local only).
- Design for responsive resizing, low-end GPUs, remote desktop, reduced motion, and dark/light OS accessibility needs. Cosmetic effects must not compromise accuracy or responsiveness.

## 6. Testing and safety gates

**Required before merging each phase:** build succeeds; unit tests pass; app launches unprivileged; no crashes under repeated refresh; UI remains responsive; memory used by VMC does not grow unbounded; errors are surfaced not swallowed.

Test matrices:
- RAM totals/commit bounds on normal and high-memory systems; numerical overflow; 32/64-bit conversions; unit formatting.
- Empty, inaccessible, protected, exiting, PID-reused, and extremely short-lived processes; explorer.exe and other critical targets explicitly rejected.
- Sleep/resume, lock/unlock, multiple displays, scaling, minimize/restore, system time change, rapid filter/sort and process churn.
- Action confirmation canceled; graceful close refuses/exits/times out; forced action denied, stale process, permission denied; verify nothing happens without a click.
- User-owned apps with unsaved work: manual interactive test ONLY, with disposable test processes and clear operator approval. **Do not kill real work to test.**
- User-facing metrics should be compared with Windows Task Manager/Resource Monitor while acknowledging differences in definitions and sampling.
- Offline startup; no unsolicited outbound connections; portable package and clean removal.

Automated tests use fake process providers for potentially dangerous cases. End-to-end process termination tests require an agent-created disposable test process only; record exact commands and confirm termination before cleanup.

## 7. Bug Tracker protocol

Maintain `Bug Tracker.md` with monotonically increasing IDs (`BUG-001` onward). Each issue must include: severity, state, observed vs expected, steps to reproduce, environment, root cause if verified, files affected, fix commit, tests, and regression status. Do not mark `FIXED` until the relevant test is executed. Record blocked and deferred items honestly; never recycle bug IDs. If file absent, create it with header and `Next available: BUG-001`.

## 8. Documentation and handoff protocol

After a meaningful work session update:
- `README.md`: how to run, build, test, safety model, and limitations.
- `ARCHITECTURE.md`: system boundaries, API semantics, privilege boundary, diagrams as needed.
- `CHANGELOG.md`: user-visible changes.
- `Bug Tracker.md`: open/fixed issues, real test evidence.
- `HANDOFF.md`: exact current state, commits, changed files, commands/tests and results, unresolved issues, next smallest safe task.

When rotating Codex ↔ Claude Code, new agent reads `HANDOFF.md` then confirms claims independently. Prevent documentation drift: update docs in same commit as behavioral changes.

**Authority and protected text (operator directive 2026-11-23):**
- Claude Code is the final authority. It gives the final "Claude Approved" sign-off (`CLAUDE.md` §6). Work by any other agent is not phase-complete until Claude Code has reviewed it.
- Do **not** edit `CLAUDE.md` §0, §2, §3, §4, §6 or its §8 shell rules, or this "Authority and protected text" block, without an explicit operator instruction in chat. Put proposed wording in `HANDOFF.md` for the operator and Claude Code instead. Appending a dated lesson to `CLAUDE.md` §11 is allowed.
- Operator requests that touch these rules (for example "make verification more automated") are implemented in scripts and docs. They are not a license to reword the rules themselves.

## 9. Agent behavior and user checkpoints

- If a live manual test is needed, **STOP and explicitly tell the operator what to launch/click**; wait for the user to perform it before claiming test completion. Never assume the user is at the desktop.
- For risky actions, prefer a demo using a disposable process and read-only preview first.
- State blockers and missing dependencies, do not fake screenshots, benchmarks, test logs, or packaging results.
- Run tests before finalizing; report exact command, PASS/FAIL/SKIP, and whether validation was performed on actual Windows.
- Request permission before choosing invasive permissions, killing a non-test process, installing a service, adding autostart, changing system settings, or downloading dependencies from untrusted sources.

## 10. First-agent assignment

1. Inventory the machine/toolchain and repository; report findings without assuming existing code.
2. Decide and document Windows desktop UI stack; scaffold a minimal read-only app and test project.
3. Implement only basic physical RAM/commit sampling with definitions and graceful API error handling.
4. Build and run unit tests; **do not introduce any process-killing functionality in the first phase**.
5. Create/update the five supporting documents listed above and leave a usable `HANDOFF.md` for the next coding agent.

**Definition of success:** A stable, accurate Windows memory observatory first; user-controlled process actions only once the protection model and tests have earned them.
