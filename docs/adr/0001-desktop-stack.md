# ADR 0001 — Desktop UI stack

- Status: **Accepted** 2026-10-16. The scaffold builds with 0 warnings and `dotnet test` passes on SDK 10.0.402, real Windows 11 host.
- Date: 2026-10-16

## Context

VMC is a Windows 11 x64 desktop utility: unprivileged, offline, low overhead, and portable-friendly. Its memory APIs are `GlobalMemoryStatusEx`, `GetPerformanceInfo`, and `GetProcessMemoryInfo`, all reachable via P/Invoke.

## Options

| Option | Pros | Cons |
|---|---|---|
| **WPF on .NET 10 LTS** | Mature, simple unpackaged/portable deploy, strong MVVM + data binding, easy custom dark theming, works over RDP / low-end GPUs | Older styling model; no built-in Fluent controls |
| WinUI 3 (Windows App SDK) | Modern Fluent look | Packaging/runtime-deployment friction, heavier dependency, less mature tooling for unpackaged apps |
| WinForms | Minimal | Weak theming, poor fit for the VOID visual identity |

## Decision

Use **WPF on .NET 10 (LTS, supported into late 2028)**, target `net10.0-windows`, with no third-party UI packages. .NET 8 was considered, but its support ends in November 2026, so starting on it would force an early migration. Keep Win32 interop in `VoidMemoryControl.Windows` behind Core interfaces.

## Consequences

- Dev host has SDK 10.0.402 (installed 2026-10-16, BUG-001).
- Portable framework-dependent or self-contained publish is straightforward, which makes desktop/Startup shortcuts simple `.lnk` files.
