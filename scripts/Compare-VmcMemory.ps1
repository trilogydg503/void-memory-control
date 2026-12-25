# Read-only comparison of VMC's memory sources with the counters behind Task Manager / Resource Monitor.
# Reads GlobalMemoryStatusEx and GetPerformanceInfo (the same APIs VMC uses, via VmcCompareNative.cs) and the
# local Win32_PerfRawData_PerfOS_Memory / Win32_OperatingSystem / Win32_PhysicalMemory CIM classes.
# Changes nothing, writes no files, opens no network connection. Works in Windows PowerShell 5.1 and PowerShell 7.
[CmdletBinding()]
param(
    [ValidateRange(1, 60)]
    [int] $Samples = 3,
    [ValidateRange(1, 60)]
    [int] $IntervalSeconds = 2
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not ('VmcCompare.NativeMemory' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'VmcCompareNative.cs')
}

function Format-Gib([double] $Bytes) { '{0:F2} GiB' -f ($Bytes / 1GB) }
function Format-Mib([double] $Bytes) { '{0:N0} MiB' -f ($Bytes / 1MB) }
function Write-Row([string] $Label, [string] $Value) { Write-Output ('  {0,-46} {1}' -f $Label, $Value) }

$installed = [double](Get-CimInstance Win32_PhysicalMemory | Measure-Object Capacity -Sum).Sum
$visible = [double](Get-CimInstance Win32_OperatingSystem).TotalVisibleMemorySize * 1KB
$failures = 0

for ($index = 1; $index -le $Samples; $index++) {
    # APIs, counters, APIs again: memory keeps changing, so the second API read bounds the drift.
    $api = [VmcCompare.NativeMemory]::Read()
    $perf = Get-CimInstance Win32_PerfRawData_PerfOS_Memory
    $after = [VmcCompare.NativeMemory]::Read()

    $total = [double] $api[0]; $available = [double] $api[1]; $load = $api[2]
    $commitUsed = [double] $api[3]; $commitLimit = [double] $api[4]
    $counterAvailable = [double] $perf.AvailableBytes
    $modified = [double] $perf.ModifiedPageListBytes
    $standby = [double] $perf.StandbyCacheCoreBytes + [double] $perf.StandbyCacheNormalPriorityBytes +
        [double] $perf.StandbyCacheReserveBytes
    $free = [double] $perf.FreeAndZeroPageListBytes

    $vmcInUse = $total - $available
    $taskManagerInUse = $total - $counterAvailable - $modified

    # Allowed difference: the larger of 64 MiB or twice how far the API moved across the counter read.
    $availableDrift = [math]::Abs([double] $after[1] - $available)
    $commitDrift = [math]::Abs([double] $after[3] - $commitUsed)
    $checks = @(
        @{ Name = 'Available: API vs counter'; Delta = $available - $counterAvailable; Allowed = [math]::Max(64MB, 2 * $availableDrift) }
        @{ Name = 'Available = standby + free'; Delta = $counterAvailable - ($standby + $free); Allowed = 64MB }
        @{ Name = 'Commit used: API vs counter'; Delta = $commitUsed - [double] $perf.CommittedBytes; Allowed = [math]::Max(64MB, 2 * $commitDrift) }
        @{ Name = 'Commit limit: API vs counter'; Delta = $commitLimit - [double] $perf.CommitLimit; Allowed = 64MB }
        @{ Name = 'Total: API vs OS visible memory'; Delta = $total - $visible; Allowed = 1MB }
    )

    Write-Output ''
    Write-Output ('Sample {0} of {1} at {2:HH:mm:ss}' -f $index, $Samples, (Get-Date))
    Write-Row 'Installed RAM (Task Manager, top right)' (Format-Gib $installed)
    Write-Row 'Hardware reserved (installed - usable)' (Format-Gib ($installed - $total))
    Write-Row 'VMC Total physical (usable)' (Format-Gib $total)
    Write-Row 'VMC Available' (Format-Gib $available)
    Write-Row 'VMC In use (total - available)' (Format-Gib $vmcInUse)
    Write-Row 'Modified page list' (Format-Mib $modified)
    Write-Row 'Task Manager-style In use (total-avail-mod)' (Format-Gib $taskManagerInUse)
    Write-Row 'Standby (cached) / Free' ('{0} / {1}' -f (Format-Gib $standby), (Format-Gib $free))
    Write-Row 'VMC Memory load (OS-reported)' ('{0} %' -f $load)
    Write-Row 'Commit used / limit (Task Manager Committed)' ('{0} / {1}' -f (Format-Gib $commitUsed), (Format-Gib $commitLimit))
    foreach ($check in $checks) {
        $ok = [math]::Abs($check.Delta) -le $check.Allowed
        if (-not $ok) { $failures++ }
        Write-Output ('  {0} {1,-32} delta {2} (allowed {3})' -f $(if ($ok) { 'PASS' } else { 'FAIL' }),
            $check.Name, (Format-Mib $check.Delta), (Format-Mib $check.Allowed))
    }

    if ($index -lt $Samples) { Start-Sleep -Seconds $IntervalSeconds }
}

Write-Output ''
if ($failures -gt 0) {
    Write-Output "FAIL $failures source comparison(s) exceeded tolerance."
    exit 1
}
Write-Output 'PASS VMC sources agree with the Windows memory counters within tolerance.'
Write-Output 'Task Manager-style In use is inferred (total - available - modified); confirm it on screen once.'
exit 0
