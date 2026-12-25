# Runs INSIDE Windows Sandbox (launched by scripts/Test-VmcSandbox.ps1). Proves networking is off,
# runs the standard desktop smoke against the read-only mapped build, writes results to the one
# writable mapped folder, then shuts the disposable sandbox down. Never run this on the host.
$ErrorActionPreference = 'Stop'
$out = 'C:\vmc\out'
$log = Join-Path $out 'sandbox-smoke.log'
$script:exitCode = 99

if ($env:USERNAME -ne 'WDAGUtilityAccount') {
    Write-Output 'Refusing to run: this script is only for the Windows Sandbox account.'
    exit 2
}

try {
    & {
        Write-Output "Sandbox session: user $env:USERNAME, OS $([Environment]::OSVersion.VersionString), UTC $([DateTime]::UtcNow.ToString('O'))"

        $up = @(Get-NetAdapter -ErrorAction SilentlyContinue | Where-Object { $_.Status -eq 'Up' })
        $routes = @(Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue) +
            @(Get-NetRoute -DestinationPrefix '::/0' -ErrorAction SilentlyContinue)
        Write-Output "Network adapters up: $($up.Count); default routes (IPv4+IPv6): $($routes.Count)"
        if ($up.Count -gt 0 -or $routes.Count -gt 0) { throw 'Networking is not disabled in the sandbox.' }
        Write-Output 'PASS Sandbox networking disabled (no adapter up, no default route).'

        $env:DOTNET_ROOT = 'C:\vmc\dotnet'
        $runtimes = & 'C:\vmc\dotnet\dotnet.exe' --list-runtimes
        $runtimes | Where-Object { $_ -match 'WindowsDesktop' } | ForEach-Object { "Runtime: $_" }

        # Stderr lines are log text here; the exit code below decides the result (BUG-012).
        $ErrorActionPreference = 'Continue'
        & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -Mta `
            -File 'C:\vmc\scripts\Test-VmcDesktop.ps1' -Executable 'C:\vmc\app\VoidMemoryControl.exe' -ClipboardAfterExit
        $script:exitCode = $LASTEXITCODE
        Write-Output "Desktop smoke exit code: $script:exitCode"
        if ($script:exitCode -ne 0) {
            # Read-only: says which guest policy blocked an unsigned build, and never changes it.
            $policy = Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' -ErrorAction SilentlyContinue
            Write-Output "Smart App Control state (0 off, 1 on, 2 evaluation): $($policy.VerifiedAndReputablePolicyState)"
            Get-WinEvent -LogName 'Microsoft-Windows-CodeIntegrity/Operational' -MaxEvents 40 -ErrorAction SilentlyContinue |
                Where-Object { $_.Id -in 3033, 3076, 3077 -and $_.Message -match 'VoidMemoryControl' } | Select-Object -First 3 |
                ForEach-Object { "Code Integrity event $($_.Id): $($_.Message)" }
        }
    } *>&1 | Tee-Object -FilePath $log
} catch {
    "ERROR $($_.Exception.Message)" | Add-Content -LiteralPath $log
} finally {
    Set-Content -LiteralPath (Join-Path $out 'result.txt') -Value "exit=$script:exitCode"
    & shutdown.exe /s /t 5
}
