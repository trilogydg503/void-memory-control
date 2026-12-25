# CLAUDE.md — VOID MEMORY CONTROL

> Claude Code operating manual. Auto-loaded every session.
> Created: 2026-10-16 · Now: Phase 2 (explainable insights) in progress; Phase 1 shipped as v0.1.0. See `README.md` Status
> Platform: Windows 11 x64 · Stack: C# / .NET 10 / WPF
> 🌊 The Undertow Flows · 🧄🐱 Sometimes the Rollback is the Phase

---

## 0. Authority order

1. **Operator instructions in chat** (the human)
2. **This file**: the final authority among agent documents. Claude Code operating rules + operator directives (git, commits, patching, ship gate)
3. **`AGENTS.md`**: product scope, safety invariants and shared workflow; binding wherever this file is silent
4. **`HANDOFF.md`**: claims from the previous agent. **Verify independently before trusting.**

**Claude is the final authority** (operator directive, 2026-11-23). If this file and `AGENTS.md` conflict, this file wins. Claude Code gives the final "Claude Approved" sign-off (§6). Work by Codex or any other agent is not phase-complete until Claude Code has reviewed it. Final authority does not loosen safety: the `AGENTS.md` §3 invariants (summarized in §7) stay binding on every agent, and only the operator can relax them. The operator directives in §2, §3, §4, and §6 were issued by the operator on 2026-10-16 (§6 amended 2026-11-23: automation first, human gate only when needed) and are binding.

**Directive sections (§0, §2, §3, §4, §6, and the shell rules in §8) change only on an explicit operator instruction in chat.** Record the date and the instruction in §11. If another agent edited them, treat those edits as claims to confirm with the operator, not as new directives. Agents may append to §11 freely.

**Prime directive:** Measure honestly. Touch nothing without a click. Never manufacture free RAM at the expense of stability. This is an observatory first, not a "RAM booster."

---

## 1. Session boot sequence (EVERY session, no skipping)

1. Read in order: `AGENTS.md` (fully), `README.md`, `ARCHITECTURE.md`, `Bug Tracker.md`, `HANDOFF.md`, `CHANGELOG.md`. A missing file is information, not an error.
2. Read-only recon (PowerShell):
   ```powershell
   Get-Location
   git status --short --branch
   git log --oneline -10
   git config --local user.name
   git config --local user.email
   git remote -v            # only origin = the public GitHub repo (see §2)
   git tag --list "vmc-*"
   dotnet --list-sdks
   python --version
   ```
3. **Report the baseline before any edit**: branch, HEAD, dirty files, SDKs, contradictions between docs and reality.
4. Plan the **smallest safe increment**. Name the invariants (AGENTS §3) and tests it touches.
5. If the operator says **"inspect only"**, modify nothing. Not even docs.
6. Never discard, overwrite, or "clean up" uncommitted changes you did not make. Ask.

---

## 2. Private vault, public snapshots 🔒

Operator directive 2026-12-24: "Start pushing to my github for this project", and make sure nothing personal about the operator is in the repo.

- **Local history is private and stays local.** Its commits carry the operator's own author details. Never push a local branch, commit or tag.
- **The public repo is `origin` = `https://github.com/trilogydg503/void-memory-control.git`.** It receives snapshots only, on `main`.
- **The only way to publish is `.\scripts\Publish-Vmc.ps1`** (dry run), then `.\scripts\Publish-Vmc.ps1 -Push`. It checks HEAD's files and the message for personal data, then pushes one new commit with a no-reply author and a UTC date. Never run `git push` by hand, and never work around a `BLOCKED` result: remove the detail, commit, and run it again.
- Publish after the last commit of a session, once build and tests pass.

### Keep personal data out of every tracked file and commit message
Never write the operator's name, handle, e-mail, Windows user name, computer name, `C:\Users\<name>` paths, security software or its settings, other apps they run, or anything visible in their screenshots or folders. Write "the operator", "a third-party antivirus", "a process". Patch scripts are published too, so locate a private value by its surroundings instead of quoting it. Extra words to block go in `vmc-private-terms.txt` in the shared `.git` folder, which is never tracked.

### Identity
The repo-local `user.name` and `user.email` are already set for local commits. Leave them alone, never use `--global`, and never write their values in a file. If either is missing, ask the operator.

### Forbidden without explicit operator instruction
- `git remote add`, any `git push` other than through `Publish-Vmc.ps1`, `git pull`, `git clone` of anything external, and `gh` commands that change something on GitHub
- `git config --global ...` or `--system ...`
- `git reset --hard`, `git push --force`, `git rebase` of committed history, `git commit --amend` on an existing commit
- `git clean -fdx`, deleting branches or tags
- Rewriting authorship or dates of local commits

If `git remote -v` prints anything other than that `origin`, STOP and report it. Do not remove it yourself.

### Branching
- Default branch: `main`.
- Optional feature branches: `vmc/p<phase>-<slug>` (e.g., `vmc/p1-commit-sampler`). Merge locally with `git merge --no-ff`.

---

## 3. Commit Law ⚖️ (operator directive)

**Commit at the end of every meaningful unit of work.** Uncommitted work at session end is a failure.

### Every commit MUST include updates to:
| File | What changes in it, every time |
|---|---|
| `README.md` | The **Status** block: current phase, date, last build/test result, what works now |
| `Bug Tracker.md` | Bug state changes, **and** a new row in the **Commit Ledger** table, even when no bug changed |

### Also required when applicable
| File | When |
|---|---|
| `CHANGELOG.md` | Any user-visible change |
| `ARCHITECTURE.md` | Any boundary, API, metric definition, or privilege change |
| `HANDOFF.md` | Last commit of every session (full refresh per AGENTS §8) |
| `CLAUDE.md` | When a new rule, gotcha, or hard-won lesson emerges. This file is meant to get sharper over time |

### Staging: explicit paths only, never `git add -A` / `git add .`
```powershell
git add -- README.md "Bug Tracker.md" CHANGELOG.md src\path\File.cs
```
**`"Bug Tracker.md"` has a space. Always quote it.**

### Pre-commit gate (run before every commit)
```powershell
$staged = @(git diff --cached --name-only)
$missing = @('README.md','Bug Tracker.md') | Where-Object { $staged -notcontains $_ }
if ($missing) { Write-Host "COMMIT BLOCKED - not staged: $($missing -join ', ')" -ForegroundColor Red }
else { Write-Host "Gate OK: $($staged.Count) files staged" -ForegroundColor Green }
```
If blocked, update and stage the missing docs. Never bypass the gate.

### Commit message format
```
[P<phase>] <area>: <imperative summary> (BUG-NNN if any)

What: <what changed>
Why: <reason / invariant served>
Tests: <exact command> -> <N passed, N failed, N skipped> | NOT RUN (<reason>)
Env: Windows 11 x64 real host | sandbox | not verified on Windows
Docs: README, Bug Tracker[, CHANGELOG, ARCHITECTURE, HANDOFF, CLAUDE]
```
No heredocs. Use repeated `-m` flags, or write the message with the Write tool to `.git\VMC_COMMIT_MSG.txt` (inside `.git`, never tracked) and run `git commit -F .git\VMC_COMMIT_MSG.txt`.

### Broken builds
Do not commit a broken build to `main`. If a checkpoint is unavoidable, prefix the subject with `[WIP]`, record the failure as a bug in `Bug Tracker.md`, and say so in the commit body.

### Commit SHAs in docs
A commit cannot contain its own SHA. Record the SHA in the **next** commit (Commit Ledger and the bug's "Fix commit" field), and in `HANDOFF.md` at session end.

---

## 4. Patching: the PY Script Method 🐍🐛 (operator directive)

**All patches and bug fixes to existing source files go through a small, explicit Python patch script.** No heredocs. No sed/awk. No bulk regex rewrites. No giant inline shell blocks.

| Situation | Tool |
|---|---|
| Brand-new file | Write tool |
| Bug fix / patch to existing code or config | **PY patch script** |
| Doc status lines (README Status, Bug Tracker rows, HANDOFF) | Edit tool is acceptable |

### Rules
- Location: `scripts/patches/NNNN_<short_desc>.py` (4-digit, monotonically increasing, never reused). Reference the BUG ID in the docstring.
- One logical change per script. Multiple files are fine if they are the same fix.
- Anchors must match **exactly once**. Zero or many matches means abort, write nothing.
- **Idempotent:** re-running on a patched file prints `SKIP`, exits 0.
- Preserve encoding (UTF-8 BOM if present) and line endings (CRLF or LF).
- Exit non-zero on any failure. Print exactly what was done.
- After running, **review `git diff`** before building. Then build + test.
- Commit the patch script alongside the fix as an audit trail.

### Template
```python
"""Patch NNNN: <what it fixes> (BUG-NNN)."""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
TARGET = ROOT / "src" / "VoidMemoryControl.Core" / "Sampling" / "ExampleSampler.cs"

# Exact text to find (must occur exactly once) and its replacement.
OLD = """    var x = 1;
"""
NEW = """    var x = 2;
"""


def main() -> int:
    if not TARGET.exists():
        print(f"ABORT: missing {TARGET}")
        return 2
    data = TARGET.read_bytes()
    bom = data.startswith(b"\xef\xbb\xbf")
    text = data.decode("utf-8-sig")
    nl = "\r\n" if "\r\n" in text else "\n"
    old = OLD.replace("\r\n", "\n").replace("\n", nl)
    new = NEW.replace("\r\n", "\n").replace("\n", nl)

    # Idempotency check (skipped for pure deletions, where NEW is inside OLD).
    if new not in old and new in text:
        print(f"SKIP: already applied to {TARGET.relative_to(ROOT)}")
        return 0

    hits = text.count(old)
    if hits != 1:
        print(f"ABORT: anchor matched {hits} times (need exactly 1). Nothing written.")
        return 1

    out = text.replace(old, new, 1).encode("utf-8")
    if bom:
        out = b"\xef\xbb\xbf" + out
    TARGET.write_bytes(out)
    print(f"PATCHED: {TARGET.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
```
Run: `python scripts\patches\NNNN_short_desc.py` then `git diff`.

---

## 5. Rollback is a Phase 🧄🐱

Backing out a bad change that restores stability is a **successful outcome**, not a failure. Treat it as real work.

- Undo committed work with **`git revert <sha>`** (a new commit). Never rewrite history.
- A revert commit obeys Commit Law: README Status + Bug Tracker (bug state → `REOPENED` or `REVERTED`, with reason) + Commit Ledger row.
- Uncommitted experiments: `git restore -- <file>` **only for files you changed this session**. If unsure who changed it, ask.
- Mark known-good states with local annotated tags:
  `git tag -a vmc-p<phase>-good-YYYYMMDD -m "<what was verified>"`
- When a fix fights back twice, stop, revert to the last good tag, log what was learned in `Bug Tracker.md` and here in `CLAUDE.md` (§10), and propose a smaller step.

---

## 6. Claude Approved ✅: the ship gate (operator directive)

**Nothing ships unless it's Claude Approved.** "Ships" means any phase completion, release tag, or package build handed to the operator.

| # | Gate | Evidence required |
|---|---|---|
| 1 | Build clean | `dotnet build` 0 errors; warnings reviewed and listed |
| 2 | Tests pass | `dotnet test` output with exact counts |
| 3 | Launches unprivileged | Automated: desktop smoke reports `PASS Standard-user launch` (a `SKIP` from an elevated runner leaves this gate pending) |
| 4 | UI stays responsive under repeated refresh | Automated: every desktop smoke and soak check passes on the build being shipped; results in HANDOFF |
| 5 | VMC's own memory bounded | Automated: 10+ minute soak on the build being shipped. Record the working set, private bytes and handle numbers and your judgment in HANDOFF. A trend that keeps rising is a blocker, not an observation |
| 6 | No network traffic | Code audit (step 8) **and** a launch with networking disconnected (disconnected VM, or operator-run). Pending until both exist |
| 7 | No open Critical/High bugs for this phase | `Bug Tracker.md` |
| 8 | Invariant grep audit clean | See below |
| 9 | Docs current | README, ARCHITECTURE, CHANGELOG, Bug Tracker, HANDOFF |
| 10 | Human-only checks | Operator report for anything that changed this phase and that automation cannot observe: on-screen rendering, DPI legibility, screen-reader speech, clipboard after exit, Task Manager side-by-side |

### Invariant grep audit
Search `src/` for: `EmptyWorkingSet`, `SetProcessWorkingSetSize`, `NtSetSystemInformation`, `SetSystemFileCacheSize`, `TerminateProcess`, `Process.Kill`, `taskkill`, `SuspendThread`, `PriorityClass`, `ProcessorAffinity`, `HttpClient`, `WebClient`, `WebRequest`, `Socket`, `Registry.SetValue`, `CreateSubKey`, `runas`, `requireAdministrator`, `TaskScheduler`, `\Run`.

- Phases 0–2: **every hit is a blocker.**
- Phase 3+: `TerminateProcess` / `Process.Kill` / close-request calls are allowed **only** inside the `IProcessActionService` implementation, behind PID + creation-time verification, the protection checks, and an explicit user confirmation. Any other hit is a blocker.

When every gate passes, record it in `CHANGELOG.md` under the version as **"Claude Approved ✔"** with the evidence, and tag: `git tag -a vmc-vX.Y.Z-approved -m "Claude Approved: <summary>"`.

**Automation first.** Run `.\scripts\Test-Vmc.ps1 -SoakSeconds 600` for gates 1–5 and 8. Ask the operator only for what automation cannot observe. Give them exact steps (what to launch, where to look, what they should see) and wait for their report.

If any gate lacks evidence (NOT RUN, SKIP, or waiting on the operator), it is **not approved**. Say exactly which gate is pending.

---

## 7. Safety invariants: quick reference

Full text is in `AGENTS.md` §3. Highlights:

- **No process touched** (terminate, suspend, priority, affinity, trim) without a specific user gesture and a visible result.
- **No "RAM freed" claims**, no savings estimates, no "health %." Cached/standby memory is useful.
- **No OS surgery:** no drivers, registry tweaks, service changes, pagefile edits, standby purges, working-set trimming.
- **No hidden persistence:** no autostart, tasks, services, tray residency, updaters, or network by default.
- **Honest permissions:** never demand admin to view RAM. Show "unavailable," never fake zeros.
- **Process identity = PID + creation time**, re-verified immediately before any action.
- **Never** target the foreground game, audio streamer, browser, recorder, `explorer.exe`, security tools, critical or protected processes, or VMC itself.
- **Per-process numbers are not additive** to system totals. Say so in the UI.
- Phase 0–1: **zero process-killing code.** Not stubbed, not hidden behind a flag. Absent.

---

## 8. Project mechanics

### Proposed layout (confirm against reality first)
```
VOID-MEMORY-CONTROL/
  AGENTS.md  CLAUDE.md  HANDOFF.md  README.md  ARCHITECTURE.md  "Bug Tracker.md"  CHANGELOG.md
  docs/adr/
  src/VoidMemoryControl.App/       WPF shell, views, view models only
  src/VoidMemoryControl.Core/      models, insights, formatting, interfaces (no Win32)
  src/VoidMemoryControl.Windows/   Win32/perf-counter implementations behind interfaces
  tests/VoidMemoryControl.Tests/   fake samplers/inventories, unit tests
  scripts/                         .ps1 helpers
  scripts/patches/                 PY patch scripts (§4)
```

### Commands (once scaffolded)
```powershell
dotnet restore
dotnet build VoidMemoryControl.sln -c Debug
dotnet test  VoidMemoryControl.sln -c Debug --no-build
dotnet run --project src\VoidMemoryControl.App
```

### Engineering rules (from AGENTS §4, condensed)
- Interfaces: `IMemorySampler`, `IProcessInventory`, `IProcessActionService`, `IClock`, `IAppLog`. No Win32 calls in click handlers or view models.
- Document every metric: source API, formula, units. IEC units (MiB/GiB) consistently.
- Capped history buffers, a single sampling timer, cancellation on exit, no UI-thread blocking, per-process exception isolation.
- Third-party packages: justified, license-checked, version-pinned. Ask before adding any.

### Windows / Claude Code shell notes
- PowerShell for commands; Python for patches; Write tool for new files. **No heredocs, anywhere.**
- Quote paths with spaces, especially `"Bug Tracker.md"`.
- You cannot see the screen. **Never claim a GUI was visually verified.** UI Automation results are scripted interaction evidence, so record them as "UIA PASS", not as visual confirmation. When a visual or other human check is needed, tell the operator exactly what to launch and look at, wait for their report, then record it as operator evidence with the date.
- Process-action tests use only an agent-spawned disposable target (a dedicated test fixture exe under `tests/`). Record the exact command, PID, and start time, and confirm it exited. **Never kill real work to test.**

---

## 9. Doc templates

### `Bug Tracker.md` skeleton
```markdown
# Bug Tracker — VOID MEMORY CONTROL

Next available: BUG-001

## Open
## Fixed
## Deferred / Blocked

## Commit Ledger
| Date | Commit subject | SHA (filled next commit) | Bugs touched | Tests |
|---|---|---|---|---|
```

### Bug entry (all fields required, per AGENTS §7)
```markdown
### BUG-NNN — <title>
- Severity: Critical | High | Medium | Low
- State: OPEN | IN PROGRESS | FIXED | VERIFIED | REOPENED | REVERTED | DEFERRED | BLOCKED
- Observed:
- Expected:
- Steps to reproduce:
- Environment: Windows 11 build / .NET SDK / real host or sandbox
- Root cause: (verified only; otherwise "unconfirmed")
- Files affected:
- Patch script: scripts/patches/NNNN_*.py
- Fix commit:
- Tests: exact command + result
- Regression status:
```
Never mark `FIXED` until the relevant test was **actually run**. Never recycle IDs.

### `README.md` must always contain
Project summary · **Status block** (phase, date, last build/test result, what works) · how to build/run/test · safety model · known limitations · "not a RAM booster" statement.

---

## 10. Session end ritual

1. Build + test. Report the exact commands and PASS/FAIL/SKIP. State whether it ran on real Windows.
2. Update README Status, Bug Tracker (+ Commit Ledger), CHANGELOG, ARCHITECTURE as needed.
3. Refresh `HANDOFF.md` using its §8 template: branch, HEAD, changed files, results, blockers, **next single task**, items needing operator permission.
4. Run the pre-commit gate, then commit.
5. Short outcome report to the operator. No inflated claims.

---

## 11. Lessons learned (append as they happen)

> Add hard-won gotchas here, dated, one or two lines each. This section is how the next session avoids the last session's pain.

- 2026-10-16: Project bootstrapped from AGENTS.md + HANDOFF.md. No code, no repo inspected yet. First task: AGENTS §10 (inventory → stack ADR → read-only RAM/commit sampler → tests → docs).
- 2026-10-16: Host had no .NET SDK. Installed SDK 10.0.402 via `winget install --id Microsoft.DotNet.SDK.10 -e --source winget`. A shell opened before the install won't see `dotnet`: refresh with `$env:Path = [Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')`. Stack is .NET 10 LTS (net8 support ends Nov 2026).
- 2026-10-16: Operator requested a desktop shortcut + autostart. Policy: per-user Startup-folder `.lnk`, **opt-in, default off**, no `\Run` key / Task Scheduler. See HANDOFF §5 and ARCHITECTURE §6.
- 2026-10-16: .NET 10 `dotnet new sln` makes `.slnx` by default. Use `--format sln` to keep `VoidMemoryControl.sln`. `dotnet new mstest` pulls MSTest 4.0.2; pin it as `[4.0.2]`. Don't put `<Platforms>x64</Platforms>` in Directory.Build.props (it breaks the sln's Any CPU mapping); `PlatformTarget` x64 is enough.
- 2026-10-16: WPF `Run.Text` binds TwoWay by default. Binding it to a get-only/record property throws at runtime, so always add `Mode=OneWay`. (`TextBlock.Text` is OneWay already.)
- 2026-10-16: A patch spanning several files: put all edits in one script, validate every anchor first, then write (see `scripts/patches/0001_*.py`). That way a bad anchor can't leave a half-applied patch.
- 2026-10-16: The first `dotnet test` run after a build can report ~10 s on one test. That's test-host warm-up, not the code under test. Measure inside the test (Stopwatch + `TestContext.WriteLine`) before you blame an API.
- 2026-10-16: BUG-003 (tooling): a pure-deletion replacement can be inside its old anchor. A rerun may skip only if the old anchor is absent and the new result appears exactly once; keep the existing addition/replacement check too. Historical patch scripts target a particular revision and are not migrations to bulk replay over newer source.
- 2026-10-16: Adding `UseWPF` to tests changes implicit imports (`System.IO` needs an explicit using) and requires restore to refresh the WindowsDesktop runtime reference before `--no-restore` builds. A stale test runtimeconfig can compile but crash loading WindowsBase. Cached-only restore worked: `dotnet restore VoidMemoryControl.sln --source "$env:USERPROFILE\.nuget\packages" -m:1 -nr:false`. Clipboard worker tests must inject fake writers, never replace the operator's clipboard; shut down the worker dispatcher for WPF OLE cleanup.
- 2026-11-23: WPF `DataGrid` clears every column's `SortDirection` when `ItemsSource` is replaced. With view-model sorting, re-apply the arrow after each reset (BUG-007). Don't use `DependencyPropertyDescriptor.AddValueChanged` for per-control hooks. Its tracker table is process-wide, and the MSTest method-level parallel STA tests went flaky (green alone, red together). Use the control's own events, such as `grid.Items` `CollectionChanged`. UI Automation does not expose WPF header sort arrows, so they need a visual check.
- 2026-11-23: Operator clarified the intent: "make it more automated and human gate when only needed." In d4aec04, Codex had rewritten §6/§8 beyond that, removing "not approved unless every gate has evidence" and "never claim visual verification". On operator instruction, Claude restored both and kept automation as the default evidence. It added gate 10 (human-only checks), made a disconnected launch mandatory for gate 6, and added the §0 rule that directive sections change only on an explicit operator instruction.
- 2026-11-23: Operator directive: "Claude is the final authority." CLAUDE.md now outranks AGENTS.md (§0), and Claude Code gives the final sign-off. AGENTS.md §0/§8 were updated to match, so Codex sees the rule in the file it reads first. Safety invariants were unchanged.
- 2026-11-23: Windows Sandbox has no .NET 10. Map the host `dotnet` folder read-only and set `DOTNET_ROOT` inside, rather than downloading runtime packs for a self-contained publish (`scripts/Test-VmcSandbox.ps1`). The Sandbox account is elevated, so the desktop smoke's standard-user check SKIPs there; gate 3 must come from the host run. Other sandbox services on a host are not the Windows Sandbox; leave them alone.
- 2026-11-23: The .NET SDK embeds the git HEAD SHA in ProductVersion (`0.1.0+<sha>`). A release build made from uncommitted changes names the previous commit. For an approval, commit first, then build, smoke-test and tag that exact commit. v0.1.0 did the soak on identical uncommitted source, then rebuilt and smoke-tested the release commit before tagging.
- 2026-11-25: With the shared runner (0002), a pure deletion (`new == ""`) aborts on rerun. Anchor the deletion on a neighboring line that stays, so `new` is non-empty and inside `old` (see 0036). The MSTest 4 analyzers warn (MSTEST0037) on `Assert.AreEqual(n, list.Count)`; use `Assert.HasCount` so the build stays at 0 warnings.
- 2026-11-25: Task Manager's Startup apps toggle doesn't delete the Startup `.lnk`; it writes `HKCU\...\Explorer\StartupApproved\StartupFolder` (odd first byte = disabled). Checking for the file alone would report "On" while Windows skips it, so VMC reads that value too (read-only). Shell tests must inject the Startup folder and that state, never the real ones. Smoke tests may read the setting but never toggle it.
- 2026-11-25: Never pipe `Test-Vmc.ps1` through `Select-Object -Last N`. When the script throws, the buffered output is lost, and one desktop smoke failure became undiagnosable (BUG-008). Redirect everything to a file (`*> log`), then read the tail. PDH (`PdhAddEnglishCounterW`, no NuGet) reads the `\Memory` page-list counters in-process: the first read is about 130 ms, later reads about 0.01 ms, at a cost of about 100 handles. Open the query once, close it on any failure, and dispose it after the sampling loop stops.
- 2026-11-25: BUG-010. A WPF Grid gives its `Auto` rows their full height first, so a lone `*` row can shrink to zero when content grows elsewhere in the window (here the Insights panel). Give primary content a `MinHeight` and let secondary panes share star space and scroll. A `ScrollViewer` stretches its child to the viewport, so read content height from a top-aligned child. Layout regressions can be unit-tested: link the `.xaml` as a `<Page>` in the test project, then Measure/Arrange it off-screen on an STA thread (`ProcessPanelLayoutTests`).
- 2026-11-25: Windows PowerShell's managed UI Automation client sees the common Save dialog's Win32 controls as bare `Pane`s with no Value/Invoke patterns. `ClientSettings.RegisterClientSideProvider*` threw NullReferenceException on this host. Find the Edit (`AutomationId` 1001, class `Edit`) and the Button (1, `Button`) through UIA, then send `WM_SETTEXT` / post `BM_CLICK` to those two HWNDs only (`Save-VmcExport`). That is still not global input. Probe dialogs with a disposable instance, and never print folder listings: the dialog opens on the operator's Documents folder.

- 2026-12-24: Operator directive: push to GitHub with nothing personal in the repo. §1 step 2, §2 and the header changed to match: local history stays private, and `scripts/Publish-Vmc.ps1` publishes checked snapshots. SHAs in the Commit Ledger and docs refer to local commits and do not exist on GitHub.
- 2026-12-24: BUG-011. WPF's shared XAML type cache is not safe when several STA threads load XAML for the first time together. Mark test classes that load XAML or build WPF controls `[DoNotParallelize]`. Measure an intermittent failure with repeated fresh processes before and after the fix; one green rerun proves nothing.
- 2026-12-24: BUG-012. The Sandbox guest can have Smart App Control on, which blocks unsigned builds. In Windows PowerShell 5.1, redirected native stderr with `ErrorActionPreference = 'Stop'` ends the block at the first line and hides the cause; use `Continue` around the native call and judge by exit code.

---

🦾🧄😺
