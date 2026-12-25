# Audit 2026-11-23: VMC metrics vs Task Manager / Resource Monitor

Claude Code, Windows 11 x64 build 26300, real host, standard user token. Read-only throughout: no process, setting or file outside the repo was touched.

## Method

`scripts/Compare-VmcMemory.ps1` reads VMC's own two sources, `GlobalMemoryStatusEx` and `GetPerformanceInfo`, through `scripts/VmcCompareNative.cs`. It uses the same structs and calls as `Win32MemorySampler`. It then reads the local counters that Task Manager and Resource Monitor present:

- `Win32_PerfRawData_PerfOS_Memory`: Available, Modified page list, Standby (core/normal/reserve), Free & zero, Committed bytes and Commit limit.
- `Win32_OperatingSystem.TotalVisibleMemorySize` and the sum of `Win32_PhysicalMemory.Capacity`.

APIs are read before and after the counters. The allowed difference is the larger of 64 MiB or twice the API's own drift during the read; Total allows 1 MiB. `.\scripts\Test-Vmc.ps1` now runs one sample on every verification.

## Mapping

| Task Manager (Performance → Memory) | Windows source | VMC | Relationship |
|---|---|---|---|
| Total in top right (e.g. "24.0 GB") | Installed module capacity | not shown | VMC Total excludes hardware-reserved memory |
| Hardware reserved | installed − usable | not shown | — |
| Available | `Available Bytes` = standby + free | Available (`ullAvailPhys`) | Same quantity |
| Cached | Standby page lists (whether Task Manager also adds modified is unconfirmed) | not shown | Standby is included in VMC Available |
| In use | Resource Monitor "In Use" = total − available − modified | In use = total − available | **VMC is higher by the modified page list** |
| Committed X / Y | `Committed Bytes` / `Commit Limit` | Commit used / limit | Same quantity |
| Memory % (Processes tab) | — | Memory load (`dwMemoryLoad`) | Not compared |

Task Manager's "GB" is 1024-based, the same as VMC's GiB.

## Results (three samples 2 s apart, plus one in Windows PowerShell 5.1)

| Check | Largest delta |
|---|---|
| Available: API vs counter | 1 MiB |
| Available = standby + free | 0 MiB |
| Commit used: API vs counter | 1 MiB |
| Commit limit: API vs counter | 0 MiB |
| Total: API vs OS visible memory | 0 MiB |

Typical reading: installed 24.00 GiB, hardware reserved 0.88 GiB, VMC Total 23.12 GiB, Available 8.60 GiB, VMC In use 14.52 GiB, modified 138 MiB, Task Manager-style In use 14.38–14.39 GiB, commit 19.53 / 28.37 GiB.

## Conclusions

- VMC's Total, Available and commit used/limit match the Windows counters behind Task Manager to within measurement drift.
- VMC "In use" is defined as total − available, so it includes the modified page list: data waiting to be written to disk before the page can be reused. Task Manager and Resource Monitor count those pages separately from In use. VMC therefore reads higher by the modified list, here about 138 MiB (0.13 GiB). The gap grows when lots of data is waiting to be written out.
- Task Manager's own "In use" formula is not documented as an API. The total − available − modified mapping comes from Resource Monitor's documented categories. It needs one on-screen side-by-side check (CLAUDE.md §6 gate 10) before VMC's tooltip names Task Manager.

## Operator confirmation and follow-up

- 2026-11-23: The operator compared Task Manager → Performance → Memory with `.\scripts\Compare-VmcMemory.ps1` output and reported "Task Manager matches". This confirms the mapping above for In use, Available, Committed, installed total and Hardware reserved (CLAUDE.md §6 gate 10).
- Patch 0032 then replaced the "may differ" wording. `MemoryReadout.InUseDefinition` now feeds the In use tooltip and the Copy summary. The Total tooltip explains that it is usable RAM, below Task Manager's installed total.
