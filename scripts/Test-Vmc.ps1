# Run the regression suites and an isolated smoke test of the built WPF app.
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [ValidateNotNullOrEmpty()]
    [string[]] $Configuration = @('Debug', 'Release'),
    [switch] $SkipDesktop,
    [ValidateRange(0, 3600)]
    [int] $SoakSeconds = 0
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($SkipDesktop -and $SoakSeconds -gt 0) {
    throw 'The resource soak requires the desktop smoke test.'
}

$repo = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repo 'VoidMemoryControl.sln'
$cliSettings = @{
    DOTNET_CLI_HOME = Join-Path $repo 'artifacts/dotnet-cli'
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
}
$previousSettings = @{}
Push-Location -LiteralPath $repo
try {
    foreach ($key in $cliSettings.Keys) {
        $previousSettings[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, $cliSettings[$key], 'Process')
    }

    foreach ($build in $Configuration) {
        & dotnet build $solution -c $build --no-restore -m:1 -nr:false -p:UseSharedCompilation=false
        if ($LASTEXITCODE -ne 0) { throw "$build build failed (exit code $LASTEXITCODE)." }
        & dotnet test $solution -c $build --no-build --no-restore -m:1 -nr:false --logger "trx;LogFileName=verification-$build.trx"
        if ($LASTEXITCODE -ne 0) { throw "$build test suite failed (exit code $LASTEXITCODE)." }
    }

    $source = Get-ChildItem -LiteralPath (Join-Path $repo 'src') -Recurse -File |
        Where-Object { $_.Extension -in '.cs', '.xaml', '.manifest' -and $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
    $forbidden = 'EmptyWorkingSet|SetProcessWorkingSetSize|NtSetSystemInformation|SetSystemFileCacheSize|TerminateProcess|Process\.Kill|taskkill|SuspendThread|PriorityClass|ProcessorAffinity|HttpClient|WebClient|WebRequest|Socket|Registry\.SetValue|CreateSubKey|\brunas\b|requireAdministrator|TaskScheduler|\\Run'
    $matchesFound = $source | Select-String -Pattern $forbidden
    if ($matchesFound) {
        $matchesFound | Out-Host
        throw 'The read-only source audit found forbidden calls.'
    }
    Write-Output 'PASS Read-only source audit.'

    & (Join-Path $PSScriptRoot 'Compare-VmcMemory.ps1') -Samples 1
    if ($LASTEXITCODE -ne 0) { throw "Memory source comparison failed (exit code $LASTEXITCODE)." }

    if ($SkipDesktop) {
        Write-Output 'SKIP Desktop smoke test (explicitly requested).'
    } else {
        $desktopBuild = $Configuration[-1]
        $executable = Join-Path $repo "src/VoidMemoryControl.App/bin/$desktopBuild/net10.0-windows/VoidMemoryControl.exe"
        & powershell.exe -NoProfile -NonInteractive -Mta -File (Join-Path $PSScriptRoot 'Test-VmcDesktop.ps1') -Executable $executable -SoakSeconds $SoakSeconds
        if ($LASTEXITCODE -ne 0) { throw "Desktop smoke test failed (exit code $LASTEXITCODE)." }
    }
} finally {
    foreach ($key in $previousSettings.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previousSettings[$key], 'Process')
    }
    Pop-Location
}
