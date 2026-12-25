"""Patch 0033: automate "clipboard after exit" inside Windows Sandbox (Phase 1 verification; no BUG).

Adds an AutomationId to the Copy summary status text, an opt-in -ClipboardAfterExit switch to
Test-VmcDesktop.ps1 that refuses to run outside the Sandbox account (it replaces the clipboard),
and passes the switch from the in-Sandbox runner. The Sandbox clipboard is isolated from the host
(ClipboardRedirection is disabled), so the operator's clipboard is never read or replaced.
Uses the shared validate-all-then-write runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
WINDOW = ROOT / "src/VoidMemoryControl.App/MainWindow.xaml"
DESKTOP = ROOT / "scripts/Test-VmcDesktop.ps1"
SANDBOX = ROOT / "scripts/sandbox/Invoke-VmcOfflineSmoke.ps1"

EDITS = [
    (WINDOW,
     """                <TextBlock Text="{Binding Summary.Status}" Foreground="#A0A0B8" FontSize="11" MaxWidth="360"
""",
     """                <TextBlock Text="{Binding Summary.Status}" Foreground="#A0A0B8" FontSize="11" MaxWidth="360"
                           AutomationProperties.AutomationId="MemorySummaryStatus"
"""),
    (DESKTOP,
     """# Run in Windows PowerShell 5.1 with -Mta. UI Automation targets only the VMC
# window opened by this script. It does not send global input or use the clipboard.
""",
     """# Run in Windows PowerShell 5.1 with -Mta. UI Automation targets only the VMC
# window opened by this script. It does not send global input. It does not use the
# clipboard unless -ClipboardAfterExit is given, which is allowed only inside Windows Sandbox.
"""),
    (DESKTOP,
     """    [ValidateRange(0, 3600)]
    [int] $SoakSeconds = 0
)
""",
     """    [ValidateRange(0, 3600)]
    [int] $SoakSeconds = 0,
    # Copies the summary, closes VMC, then checks the clipboard. Replaces the clipboard: Sandbox only.
    [switch] $ClipboardAfterExit
)
"""),
    (DESKTOP,
     """    throw 'The desktop smoke test requires an interactive Windows session.'
}
""",
     """    throw 'The desktop smoke test requires an interactive Windows session.'
}

if ($ClipboardAfterExit -and $env:USERNAME -ne 'WDAGUtilityAccount') {
    throw 'The clipboard check replaces the clipboard, so it runs only inside Windows Sandbox.'
}
"""),
    (DESKTOP,
     """    $windowPattern.Close()
    if (-not $app.WaitForExit(10000)) { throw 'VMC did not close within 10 seconds.' }
    if ($app.ExitCode -ne 0) { throw "VMC exited with code $($app.ExitCode)." }
    Write-Output 'PASS Clean exit with code 0.'
""",
     """    if ($ClipboardAfterExit) {
        Invoke-VmcButton 'Copy system memory summary'
        $copied = Wait-For 'the Copy summary confirmation' {
            $text = Get-Text 'MemorySummaryStatus'
            if ($text -like 'Copied sample from *') { $text }
        }
        Write-Output "Copy summary reported: $copied"
    }

    $windowPattern.Close()
    if (-not $app.WaitForExit(10000)) { throw 'VMC did not close within 10 seconds.' }
    if ($app.ExitCode -ne 0) { throw "VMC exited with code $($app.ExitCode)." }
    Write-Output 'PASS Clean exit with code 0.'

    if ($ClipboardAfterExit) {
        # This runner is MTA; read the clipboard from a separate STA process after VMC has exited.
        $clip = & powershell.exe -NoProfile -NonInteractive -Sta -Command 'Get-Clipboard -Raw' | Out-String
        $expected = @(
            'system memory snapshot (read-only)'
            'Sample time (UTC): '
            'Commit headroom (current limit minus used): '
            'Source availability: physical available; commit available.'
            'GlobalMemoryStatusEx'
        )
        foreach ($line in $expected) {
            if (-not $clip.Contains($line)) { throw "The clipboard after exit is missing '$line'." }
        }
        if ($clip -match '(?i)\\.exe\\b') { throw 'The copied summary contains an executable name.' }
        Write-Output 'PASS Copy summary text remains on the clipboard after VMC exits (Sandbox clipboard).'
    }
"""),
    (SANDBOX,
     """            -File 'C:\\vmc\\scripts\\Test-VmcDesktop.ps1' -Executable 'C:\\vmc\\app\\VoidMemoryControl.exe'
""",
     """            -File 'C:\\vmc\\scripts\\Test-VmcDesktop.ps1' -Executable 'C:\\vmc\\app\\VoidMemoryControl.exe' -ClipboardAfterExit
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
