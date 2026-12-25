# Offline launch check (CLAUDE.md §6 gate 6): runs the desktop smoke test inside Windows Sandbox
# with networking disabled. The build, scripts and the host .NET runtime are mapped read-only;
# only artifacts/sandbox/out is writable. Nothing is downloaded and the host network is untouched.
# Build the configuration first (for example with scripts/Test-Vmc.ps1).
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',
    [ValidateRange(60, 1800)]
    [int] $TimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repo = Split-Path -Parent $PSScriptRoot
$appDir = Join-Path $repo "src\VoidMemoryControl.App\bin\$Configuration\net10.0-windows"
if (-not (Test-Path -LiteralPath (Join-Path $appDir 'VoidMemoryControl.exe'))) {
    throw "Build $Configuration first: $appDir\VoidMemoryControl.exe is missing."
}

$sandbox = Get-Command WindowsSandbox.exe -ErrorAction SilentlyContinue
if ($null -eq $sandbox) { throw 'Windows Sandbox is not enabled on this host.' }

$dotnetRoot = Split-Path -Parent (Get-Command dotnet.exe).Source
if (-not (Get-ChildItem -LiteralPath (Join-Path $dotnetRoot 'shared\Microsoft.WindowsDesktop.App') -Directory |
        Where-Object { $_.Name -like '10.*' })) {
    throw "No .NET 10 WindowsDesktop runtime under $dotnetRoot to map into the sandbox."
}

$work = Join-Path $repo 'artifacts\sandbox'
$out = Join-Path $work 'out'
New-Item -ItemType Directory -Force -Path $out | Out-Null
foreach ($name in 'result.txt', 'sandbox-smoke.log') {
    $old = Join-Path $out $name
    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old }
}

# Build the .wsb configuration with XmlWriter (no inline document blocks).
$wsb = Join-Path $work 'vmc-offline.wsb'
$settings = [System.Xml.XmlWriterSettings]::new()
$settings.Indent = $true
$settings.OmitXmlDeclaration = $true
$writer = [System.Xml.XmlWriter]::Create($wsb, $settings)
try {
    $writer.WriteStartElement('Configuration')
    foreach ($pair in @(
            @('Networking', 'Disable'), @('ClipboardRedirection', 'Disable'), @('AudioInput', 'Disable'),
            @('VideoInput', 'Disable'), @('PrinterRedirection', 'Disable'))) {
        $writer.WriteElementString($pair[0], $pair[1])
    }
    $writer.WriteStartElement('MappedFolders')
    foreach ($map in @(
            @($appDir, 'C:\vmc\app', 'true'), @($PSScriptRoot, 'C:\vmc\scripts', 'true'),
            @($dotnetRoot, 'C:\vmc\dotnet', 'true'), @($out, 'C:\vmc\out', 'false'))) {
        $writer.WriteStartElement('MappedFolder')
        $writer.WriteElementString('HostFolder', $map[0])
        $writer.WriteElementString('SandboxFolder', $map[1])
        $writer.WriteElementString('ReadOnly', $map[2])
        $writer.WriteEndElement()
    }
    $writer.WriteEndElement()
    $writer.WriteStartElement('LogonCommand')
    $writer.WriteElementString('Command',
        'powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\vmc\scripts\sandbox\Invoke-VmcOfflineSmoke.ps1')
    $writer.WriteEndElement()
    $writer.WriteEndElement()
} finally {
    $writer.Dispose()
}

Write-Output "Launching Windows Sandbox (networking disabled) with $Configuration build. Timeout $TimeoutSeconds s."
Start-Process -FilePath $sandbox.Source -ArgumentList "`"$wsb`""

$result = Join-Path $out 'result.txt'
$timer = [Diagnostics.Stopwatch]::StartNew()
while (-not (Test-Path -LiteralPath $result) -and $timer.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
    Start-Sleep -Seconds 5
}

$logFile = Join-Path $out 'sandbox-smoke.log'
if (Test-Path -LiteralPath $logFile) { Get-Content -LiteralPath $logFile | ForEach-Object { "  [sandbox] $_" } }
if (-not (Test-Path -LiteralPath $result)) {
    throw "No sandbox result within $TimeoutSeconds s. The Sandbox window may still be open; close it manually."
}

$exitLine = (Get-Content -LiteralPath $result -Raw).Trim()
Write-Output "Sandbox result: $exitLine (after $([int]$timer.Elapsed.TotalSeconds) s)"
if ($exitLine -ne 'exit=0') { throw 'The offline desktop smoke test failed inside Windows Sandbox.' }
Write-Output 'PASS Offline launch: desktop smoke passed in Windows Sandbox with networking disabled.'
