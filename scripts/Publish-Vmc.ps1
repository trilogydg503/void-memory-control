# Publishes the committed tree to the public GitHub repository as one clean snapshot commit.
#
# Local history holds private author details and stays on this computer. This script never pushes a
# local branch, commit or tag. It takes the files of HEAD, checks them for personal data, wraps them in
# a new commit with a GitHub no-reply author and a UTC date on top of the public main, and pushes only
# that commit. Without -Push it does every check and stops before pushing.
#
# Extra words to block can be listed one per line in vmc-private-terms.txt inside the shared .git
# folder. That file is never tracked or published.
[CmdletBinding()]
param(
    # Text file with the public commit message. Default: the message of HEAD.
    [string] $MessageFile,
    [switch] $Push
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$publicUrl = 'https://github.com/trilogydg503/void-memory-control.git'
$publicName = 'trilogydg503'
$publicEmail = '53981802+trilogydg503@users.noreply.github.com'
$trackingRef = 'refs/remotes/origin/main'

function Invoke-Git {
    $output = & git @args
    if ($LASTEXITCODE -ne 0) { throw "git $($args[0]) failed (exit code $LASTEXITCODE)." }
    $output
}

# git grep exits 1 for "no match" and above 1 for a real error, which must never read as clean.
function Search-Tree([string[]] $Options, [string] $Pattern) {
    $output = & git grep --no-color -n -a @Options -e $Pattern HEAD -- .
    if ($LASTEXITCODE -gt 1) { throw "git grep failed (exit code $LASTEXITCODE)." }
    @($output)
}

$repo = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $repo
$temp = [IO.Path]::GetTempFileName()
$previousEnv = @{}
try {
    if (Invoke-Git status --porcelain) { throw 'Commit or remove local changes first; only committed files are published.' }
    if ((Invoke-Git remote get-url origin) -ne $publicUrl) { throw "Remote 'origin' is not $publicUrl." }
    if ((Invoke-Git remote get-url --push origin) -ne $publicUrl) { throw "The push URL of 'origin' is not $publicUrl." }

    if ($MessageFile) { $message = Get-Content -LiteralPath $MessageFile -Raw -Encoding UTF8 }
    else { $message = (Invoke-Git log -1 --format=%B HEAD) -join "`n" }
    if ([string]::IsNullOrWhiteSpace($message)) { throw 'The public commit message is empty.' }

    # Private values are read from this computer at run time, so this file never contains them.
    $email = (& git config user.email) -as [string]
    $terms = @($env:USERNAME, $env:COMPUTERNAME, (& git config user.name), $email)
    if ($email) { $terms += $email.Split('@') }
    $termFile = Join-Path (Invoke-Git rev-parse --path-format=absolute --git-common-dir) 'vmc-private-terms.txt'
    if (Test-Path -LiteralPath $termFile) { $terms += Get-Content -LiteralPath $termFile -Encoding UTF8 }
    $terms = @($terms | Where-Object { $_ -and $_.Trim().Length -ge 3 } | ForEach-Object { $_.Trim() } |
        Where-Object { $_ -ne $publicName -and $_ -ne $publicEmail } | Sort-Object -Unique)

    $problems = [Collections.Generic.List[string]]::new()
    $paths = @(Invoke-Git -c core.quotepath=off ls-tree -r --name-only HEAD)
    for ($i = 0; $i -lt $terms.Count; $i++) {
        # Report the location, not the private value.
        foreach ($hit in Search-Tree @('-i', '-F') $terms[$i]) {
            $problems.Add("private term $($i + 1) in $(($hit -split ':', 4)[1..2] -join ':')")
        }
        if ($message.IndexOf($terms[$i], [StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $problems.Add("private term $($i + 1) in the commit message")
        }
        foreach ($path in $paths) {
            if ($path.IndexOf($terms[$i], [StringComparison]::OrdinalIgnoreCase) -ge 0) { $problems.Add("private term $($i + 1) in the file name $path") }
        }
    }

    $emailPattern = '[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}'
    $profilePattern = '[A-Za-z]:[\\/]+Users[\\/]+[A-Za-z0-9._-]+'
    $allowed = '^(noreply@(anthropic|github)\.com|[^@]+@users\.noreply\.github\.com|[A-Za-z]:[\\/]+Users[\\/]+(someone|Public))$'
    foreach ($pattern in $emailPattern, $profilePattern) {
        # Only text files (-I): compressed images can match an address pattern by chance.
        foreach ($hit in Search-Tree @('-I', '-i', '-o', '-E') $pattern) {
            $parts = $hit -split ':', 4
            if ($parts[3] -notmatch $allowed) { $problems.Add("e-mail address or user folder in $($parts[1]):$($parts[2])") }
        }
        foreach ($match in [regex]::Matches($message, $pattern, 'IgnoreCase')) {
            if ($match.Value -notmatch $allowed) { $problems.Add('e-mail address or user folder in the commit message') }
        }
    }
    if ($problems.Count -gt 0) {
        $problems | ForEach-Object { Write-Output "BLOCKED $_" }
        throw "Publish blocked: $($problems.Count) possible personal detail(s). Nothing was pushed."
    }
    Write-Output "PASS $($paths.Count) files and the commit message hold no known personal data ($($terms.Count) private terms checked)."

    # Sign in through the GitHub CLI for these two commands only; no git configuration is changed.
    $auth = @('-c', 'credential.helper=', '-c', 'credential.helper=!gh auth git-credential')
    $remoteHead = Invoke-Git @auth ls-remote origin refs/heads/main
    $parent = $null
    if ($remoteHead) {
        Invoke-Git @auth fetch --quiet --no-tags origin "+refs/heads/main:$trackingRef"
        $parent = Invoke-Git rev-parse $trackingRef
        if ((Invoke-Git rev-parse 'HEAD^{tree}') -eq (Invoke-Git rev-parse "$parent^{tree}")) {
            Write-Output 'Nothing to publish: the public main already has these files.'
            return
        }
    }

    [IO.File]::WriteAllText($temp, $message.Trim() + "`n", [Text.UTF8Encoding]::new($false))
    $now = '{0} +0000' -f [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $identity = @{
        GIT_AUTHOR_NAME = $publicName; GIT_AUTHOR_EMAIL = $publicEmail; GIT_AUTHOR_DATE = $now
        GIT_COMMITTER_NAME = $publicName; GIT_COMMITTER_EMAIL = $publicEmail; GIT_COMMITTER_DATE = $now
    }
    foreach ($key in $identity.Keys) {
        $previousEnv[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, $identity[$key], 'Process')
    }
    $parentArgs = @(if ($parent) { '-p', $parent })
    $snapshot = Invoke-Git commit-tree 'HEAD^{tree}' @parentArgs -F $temp

    # Last check on exactly what the push would make reachable.
    $history = @(Invoke-Git log '--format=%an|%ae|%cn|%ce' $snapshot | Sort-Object -Unique)
    $expected = "$publicName|$publicEmail|$publicName|$publicEmail"
    $foreign = @($history | Where-Object { $_ -ne $expected -and $_ -ne "$publicName|$publicEmail|GitHub|noreply@github.com" })
    if ($foreign.Count -gt 0) { throw 'The public history has a commit with an unexpected author. Nothing was pushed.' }
    Write-Output "PASS All $(@(Invoke-Git rev-list $snapshot).Count) public commit(s) use only the no-reply identity."

    if (-not $Push) {
        Write-Output "DRY RUN Snapshot $snapshot is ready. Nothing was pushed; add -Push to publish."
        return
    }
    Invoke-Git @auth push --no-follow-tags origin "${snapshot}:refs/heads/main"
    Invoke-Git update-ref $trackingRef $snapshot
    Write-Output "PUBLISHED $snapshot to $publicUrl main."
} finally {
    foreach ($key in $previousEnv.Keys) { [Environment]::SetEnvironmentVariable($key, $previousEnv[$key], 'Process') }
    Remove-Item -LiteralPath $temp -ErrorAction SilentlyContinue
    Pop-Location
}
