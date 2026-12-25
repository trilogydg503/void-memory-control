# Run in Windows PowerShell 5.1 with -Mta. UI Automation targets only the VMC
# window opened by this script. It does not send global input. It does not use the
# clipboard unless -ClipboardAfterExit is given, which is allowed only inside Windows Sandbox.
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $Executable,
    [ValidateRange(0, 3600)]
    [int] $SoakSeconds = 0,
    # Copies the summary, closes VMC, then checks the clipboard. Replaces the clipboard: Sandbox only.
    [switch] $ClipboardAfterExit
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if (-not [Environment]::UserInteractive) {
    throw 'The desktop smoke test requires an interactive Windows session.'
}

if ($ClipboardAfterExit -and $env:USERNAME -ne 'WDAGUtilityAccount') {
    throw 'The clipboard check replaces the clipboard, so it runs only inside Windows Sandbox.'
}

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
# One window message, to the export Save dialog's own Cancel button only (see Close-VmcExportDialog). No global input.
Add-Type -Namespace VmcSmoke -Name Native -MemberDefinition '[DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);'

function Wait-For($Description, [scriptblock] $Check, [int] $TimeoutMilliseconds = 12000) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $app.Refresh()
        if ($app.HasExited) {
            throw "VMC exited while waiting for $Description (exit code $($app.ExitCode))."
        }
        try {
            $result = & $Check
            if ($result) { return $result }
        } catch {
            # A provider may be replaced between a lookup and a property read.
            if ($_.Exception.GetBaseException() -isnot [System.Windows.Automation.ElementNotAvailableException]) {
                throw
            }
        }
        Start-Sleep -Milliseconds 100
    } while ($timer.ElapsedMilliseconds -lt $TimeoutMilliseconds)
    throw "Timed out waiting for $Description."
}

function Find-Element($Property, [string] $Value) {
    $condition = [System.Windows.Automation.PropertyCondition]::new($Property, $Value)
    $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Get-Text([string] $AutomationId) {
    $element = Find-Element ([System.Windows.Automation.AutomationElement]::AutomationIdProperty) $AutomationId
    if ($null -ne $element) { $element.Current.Name }
}

function Find-Control([string] $Name) {
    Find-Element ([System.Windows.Automation.AutomationElement]::NameProperty) $Name
}

function Invoke-VmcButton([string] $Name) {
    $button = Wait-For "enabled '$Name' button" {
        $element = Find-Control $Name
        if ($null -ne $element -and $element.Current.IsEnabled) { $element }
    }
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Read-Resources {
    $app.Refresh()
    '{0,7} {1,15:F1} {2,12:F1} {3,8}' -f [int] $soakTimer.Elapsed.TotalSeconds,
        ($app.WorkingSet64 / 1MB), ($app.PrivateMemorySize64 / 1MB), $app.HandleCount
}

function Select-RamInterval([string] $Seconds) {
    $interval = Wait-For 'the RAM sampling selector' { Find-Control 'RAM sampling interval in seconds' }
    $expand = $interval.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $expand.Expand()
    $option = Wait-For "the $Seconds-second RAM interval option" {
        $condition = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $Seconds)
        $interval.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    $selection = $option.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    $selection.Select()
    $null = Wait-For "the $Seconds-second interval selection to apply" { $selection.Current.IsSelected }
    $expand.Collapse()
}

# Opens one export's Save dialog and cancels it. Never saves: in Windows Sandbox the common dialog
# ignored a programmatically set file name, so a scripted Save could write a default-named file to a
# default folder (patch 0056). The dialog's Win32 Cancel button has no UI Automation pattern in this
# client, so BM_CLICK is posted to that one button of the test instance's dialog.
function Close-VmcExportDialog([string] $Button, [string] $Title) {
    Invoke-VmcButton $Button
    $dialogCondition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $app.Id),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty, $Title))
    $dialog = Wait-For "the '$Title' Save dialog" {
        $found = $window.FindFirst([System.Windows.Automation.TreeScope]::Children, $dialogCondition)
        if ($null -eq $found) {
            $found = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
                [System.Windows.Automation.TreeScope]::Children, $dialogCondition)
        }
        $found
    }
    $cancelCondition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, '2'),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'Button'))
    $cancel = Wait-For "the '$Title' Cancel button" {
        $element = $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cancelCondition)
        if ($null -ne $element -and $element.Current.NativeWindowHandle -ne 0) { $element }
    }
    if (-not [VmcSmoke.Native]::PostMessageW([IntPtr] $cancel.Current.NativeWindowHandle, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)) { # BM_CLICK
        throw "Could not post the Cancel click to the '$Title' dialog."
    }
    $status = Wait-For "the '$Title' cancel status" {
        $text = Get-Text 'ExportStatus'
        if ($text -like 'Saved *' -or $text -like 'Export failed*') { throw "Cancel must not write; VMC reported: $text" }
        if ($text -eq 'Export canceled. Nothing was written.') { $text }
    }
    $null = Wait-For "the '$Title' dialog to close" {
        $null -eq $window.FindFirst([System.Windows.Automation.TreeScope]::Children, $dialogCondition) -and
        $null -eq [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Children, $dialogCondition)
    }
    $status
}

# Read-only: fails if the launched VMC process owns any TCP connection or UDP endpoint.
function Assert-NoNetworkEndpoints([string] $When) {
    $null = Get-Command Get-NetTCPConnection, Get-NetUDPEndpoint -ErrorAction Stop
    $tcp = @(Get-NetTCPConnection -OwningProcess $app.Id -ErrorAction SilentlyContinue)
    $udp = @(Get-NetUDPEndpoint -OwningProcess $app.Id -ErrorAction SilentlyContinue)
    if ($tcp.Count -gt 0 -or $udp.Count -gt 0) {
        ($tcp + $udp) | Format-Table -AutoSize | Out-String | Write-Output
        throw "VMC owns network endpoints $When (TCP $($tcp.Count), UDP $($udp.Count))."
    }
    Write-Output "PASS VMC owns no TCP connections or UDP endpoints ($When)."
}

$launch = [Diagnostics.ProcessStartInfo]::new((Get-Item -LiteralPath $Executable).FullName)
$launch.UseShellExecute = $false
$launch.WorkingDirectory = Split-Path -Parent $launch.FileName
$app = [Diagnostics.Process]::Start($launch)
try {
    $null = $app.Handle
    Write-Output "Started VMC test instance (PID $($app.Id), UTC $($app.StartTime.ToUniversalTime().ToString('O')))."
    $window = Wait-For 'the test instance main window' {
        if ($app.MainWindowHandle -ne [IntPtr]::Zero) {
            $element = [System.Windows.Automation.AutomationElement]::FromHandle($app.MainWindowHandle)
            if ($element.Current.ProcessId -eq $app.Id -and $element.Current.Name -eq 'Void Memory Control') {
                $element
            }
        }
    }
    $windowPattern = $window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    $token = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    if ($token.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Write-Output 'SKIP Standard-user launch verification because the test runner is elevated.'
    } else {
        Write-Output 'PASS Standard-user launch using CreateProcess.'
    }

    $firstSample = Wait-For 'a system memory sample' {
        $text = Get-Text 'MemorySampleTime'
        if ($text -match '\d{2}\D+\d{2}\D+\d{2}$') { $text }
    }
    $null = Wait-For 'the next system memory sample' {
        $text = Get-Text 'MemorySampleTime'
        $text -and $text -ne $firstSample
    }
    $null = Wait-For 'a nonempty process inventory' {
        (Get-Text 'ProcessInventorySummary') -match '^Showing [1-9]\d* of [1-9]\d*'
    }
    Write-Output 'PASS Live system samples and populated process inventory.'
    Assert-NoNetworkEndpoints 'after sampling started'

    $null = Wait-For 'the insights panel collecting status' {
        (Get-Text 'InsightsStatus') -match '^Collecting readings\. Insights need '
    }
    Write-Output 'PASS Insights panel reports that it is collecting readings after launch.'

    # Read-only: never toggled, so the smoke test cannot add or remove autostart.
    $startup = Wait-For 'the Start with Windows checkbox' { Find-Control 'Start with Windows' }
    if ($startup.Current.ControlType -ne [System.Windows.Automation.ControlType]::CheckBox) {
        throw 'Start with Windows is not exposed as a check box.'
    }
    $startupStatus = Wait-For 'the Start with Windows status' {
        $text = Get-Text 'StartupStatus'
        if ($text -and $text -notmatch '^(Checking|Updating) ') { $text }
    }
    $startupShortcut = Join-Path ([Environment]::GetFolderPath('Startup')) 'Void Memory Control.lnk'
    $toggle = $startup.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
    if (-not (Test-Path -LiteralPath $startupShortcut)) {
        if ($toggle -ne [System.Windows.Automation.ToggleState]::Off -or $startupStatus -notmatch '^Off\. ') {
            throw "Start with Windows must be off without a shortcut (toggle $toggle, status '$startupStatus')."
        }
        Write-Output 'PASS Start with Windows is off by default with no Startup shortcut (read-only; not toggled).'
    } else {
        Write-Output "INFO A Startup shortcut exists; VMC reports: $startupStatus (not toggled)."
    }

    $pageListCards = [ordered]@{ CachedValue = 'Cached'; StandbyValue = 'Standby'; ModifiedValue = 'Modified'; FreeValue = 'Free' }
    $pageListText = Wait-For 'the Cached, Standby, Modified and Free cards to show readings' {
        $values = foreach ($id in $pageListCards.Keys) { Get-Text $id }
        $ready = @($values | Where-Object { $_ -match '^\d+([.,]\d)? (B|KiB|MiB|GiB|TiB)$' })
        if ($ready.Count -eq $pageListCards.Count) {
            $i = 0
            ($pageListCards.Values | ForEach-Object { '{0} {1}' -f $_, $values[$i++] }) -join ', '
        }
    }
    Write-Output "PASS Page-list cards read from PDH counters: $pageListText."

    $chartNames = @(
        'Commit utilization history, last five minutes. Current value is shown in the Commit utilization card.'
        'Physical RAM in use history. Current value is shown in the In use card.'
    )
    foreach ($name in $chartNames) {
        $chart = Wait-For "'$name' in UI Automation" { Find-Control $name }
        if ($chart.Current.ControlType -ne [System.Windows.Automation.ControlType]::Image -or
            -not $chart.Current.IsControlElement -or -not $chart.Current.IsContentElement) {
            throw "'$name' is not exposed as an image in the accessibility tree."
        }
    }
    Write-Output 'PASS Both memory charts expose their names and image role.'

    $filter = Wait-For 'the process filter' { Find-Control 'Filter processes by name or PID' }
    $valuePattern = $filter.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $valuePattern.SetValue([string] $app.Id)
    $null = Wait-For 'a single row for the launched VMC process' {
        (Get-Text 'ProcessInventorySummary') -match '^Showing 1 of [1-9]\d*'
    }
    $initialInventory = Get-Text 'ProcessInventorySummary'
    $filteredSample = Wait-For 'the next scheduled inventory with the filter active' {
        $summary = Get-Text 'ProcessInventorySummary'
        if ($summary -match '^Showing 1 of [1-9]\d*' -and $summary -ne $initialInventory) { $summary }
    }
    # The displayed time is only precise to a second. Invoke after that second,
    # then require the result before the next scheduled five-second refresh.
    Start-Sleep -Milliseconds 1200
    Invoke-VmcButton 'Refresh process inventory'
    $null = Wait-For 'a refreshed inventory with the filter still active' {
        $summary = Get-Text 'ProcessInventorySummary'
        $summary -match '^Showing 1 of [1-9]\d*' -and $summary -ne $filteredSample
    } 3100
    $grid = Wait-For 'the process table' { Find-Control 'Read-only process memory inventory' }
    $rowCondition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::DataItem)
    $row = Wait-For 'the filtered VMC row' { $grid.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $rowCondition) }
    $rowHeight = $row.Current.BoundingRectangle.Height
    if (-not ($rowHeight -gt 0)) { throw "The filtered VMC row has no on-screen height ($rowHeight)." }
    $row.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $trend = Wait-For 'the selected process trend' {
        $text = Get-Text 'SelectedProcessTrend'
        if ($text -match '^Private bytes over ') { $text }
    }
    Write-Output "PASS Selected process trend: $trend"
    # BUG-010: the details pane must not squeeze the table down to its header.
    $gridHeight = Wait-For 'the process table to keep room for rows' {
        $height = $grid.Current.BoundingRectangle.Height
        if ($height -ge 3 * $rowHeight) { $height }
    } 3000
    Write-Output ('PASS Process table keeps {0:F0} px for rows with the trend shown (row {1:F0} px).' -f $gridHeight, $rowHeight)
    $valuePattern.SetValue('')
    Write-Output 'PASS Process filtering and refresh through WPF controls.'

    # Opt-in export (ADR 0002 step 5). Opens and cancels each Save dialog; never writes a file.
    $pathsBox = Wait-For 'the include-paths checkbox' { Find-Control 'Include executable paths in process exports' }
    $pathsState = $pathsBox.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
    if ($pathsState -ne [System.Windows.Automation.ToggleState]::Off) {
        throw "Include executable paths must be off at launch (state $pathsState)."
    }
    foreach ($exportButton in 'Export process list', 'Export system memory history') {
        $canceled = Close-VmcExportDialog $exportButton $exportButton
        Write-Output "PASS '$exportButton' opens its Save dialog; Cancel writes nothing: $canceled"
    }
    Write-Output 'PASS Include executable paths is off at launch (read-only; not toggled).'

    Select-RamInterval '5'
    $before = Get-Text 'MemorySampleTime'
    $scheduled = Wait-For 'the first 5-second-interval reading' {
        $text = Get-Text 'MemorySampleTime'
        if ($text -and $text -ne $before) { $text }
    }
    Start-Sleep -Milliseconds 1500
    if ((Get-Text 'MemorySampleTime') -ne $scheduled) {
        throw 'The reading advanced before the selected 5-second interval elapsed.'
    }
    Invoke-VmcButton 'Refresh system RAM and commit readings'
    $null = Wait-For 'a manual RAM reading before the next 5-second tick' {
        $text = Get-Text 'MemorySampleTime'
        $text -and $text -ne $scheduled
    } 2500
    Write-Output 'PASS Sampling selector and manual refresh through WPF controls.'

    $windowPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Minimized)
    $null = Wait-For 'the minimized window' {
        $windowPattern.Current.WindowVisualState -eq [System.Windows.Automation.WindowVisualState]::Minimized
    }
    # An already queued reading may still be delivered at the pause boundary.
    Start-Sleep -Milliseconds 500
    $paused = Get-Text 'MemorySampleTime'
    if (-not $paused) { throw 'Could not read the sample time while minimized.' }
    Start-Sleep -Seconds 6
    if ((Get-Text 'MemorySampleTime') -ne $paused) { throw 'Sampling advanced while minimized.' }
    $windowPattern.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Normal)
    $null = Wait-For 'a fresh sample after restore' {
        $text = Get-Text 'MemorySampleTime'
        $text -and $text -ne $paused
    }
    Write-Output 'PASS Sampling pauses while minimized and resumes on restore.'

    if ($SoakSeconds -gt 0) {
        Select-RamInterval '1'
        $soakTimer = [Diagnostics.Stopwatch]::StartNew()
        Write-Output 'Seconds  WorkingSetMiB   PrivateMiB  Handles'
        Read-Resources
        while ($soakTimer.Elapsed.TotalSeconds -lt $SoakSeconds) {
            $before = Get-Text 'MemorySampleTime'
            $wait = [math]::Min(30, [math]::Max(1, [math]::Ceiling($SoakSeconds - $soakTimer.Elapsed.TotalSeconds)))
            Start-Sleep -Seconds $wait
            $null = Wait-For 'the live sample to advance during the soak' {
                $text = Get-Text 'MemorySampleTime'
                $text -and $text -ne $before
            }
            Read-Resources
        }
        Write-Output "PASS VMC remained responsive during the $SoakSeconds-second soak. Resource readings are observations."
        if ($SoakSeconds -ge 70) {
            $insightStatus = Wait-For 'the insights panel to finish collecting' {
                $text = Get-Text 'InsightsStatus'
                if ($text -match '^(No insight right now\.|\d+ insights? from this session)') { $text }
            }
            Write-Output "PASS Insights panel left the collecting state: $insightStatus"
        }
    }

    Assert-NoNetworkEndpoints 'before close'

    if ($ClipboardAfterExit) {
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
        if ($clip -match '(?i)\.exe\b') { throw 'The copied summary contains an executable name.' }
        Write-Output 'PASS Copy summary text remains on the clipboard after VMC exits (Sandbox clipboard).'
    }
} finally {
    # Cleanup uses the retained Process object for this launch, never a lookup by name or PID.
    if (-not $app.HasExited) {
        $null = $app.CloseMainWindow()
        if (-not $app.WaitForExit(3000)) {
            Write-Warning "Ending unresponsive test instance (PID $($app.Id))."
            $app.Kill()
            if (-not $app.WaitForExit(5000)) {
                throw "The owned test instance (PID $($app.Id)) did not exit during cleanup."
            }
        }
    }
    $app.Dispose()
}
