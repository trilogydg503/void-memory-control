"""Patch 0053: drive the Save dialog with targeted window messages (smoke fix for patch 0052; no BUG).

The first run of 0052 failed with "Unsupported Pattern". Windows PowerShell's managed UI Automation
client exposes the common Save dialog's Win32 controls as bare panes without Value/Invoke patterns,
and registering the client-side providers throws NullReferenceException on this host. The smoke now
finds the file-name Edit (AutomationId 1001, class Edit) and the Save Button (AutomationId 1, class
Button) through UI Automation, then sends WM_SETTEXT and BM_CLICK to those two windows only. They
belong to the test instance's own dialog; there is still no global keyboard or mouse input.
Verified first with a disposable probe instance (export saved, 266 processes, no paths).
Uses the shared runner from patch 0002.
"""
from pathlib import Path
import runpy

ROOT = Path(__file__).resolve().parents[2]
SMOKE = ROOT / "scripts/Test-VmcDesktop.ps1"

EDITS = [
    (SMOKE,
     r"""Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
""",
     r"""Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
# Window messages for the Save dialog's own Edit and Button only (see Save-VmcExport). No global input.
Add-Type -Namespace VmcSmoke -Name Native -MemberDefinition '[DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageW(IntPtr hWnd, int msg, IntPtr wParam, string lParam); [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);'
"""),
    (SMOKE,
     r"""# Saves one export through the real Save dialog, driven by UI Automation patterns only.
# $Path must be inside the disposable folder this script created.
""",
     r"""# Saves one export through the real Save dialog. The dialog's Win32 controls have no UI Automation
# patterns in this client, so the file name (WM_SETTEXT) and the Save click (BM_CLICK) are sent to
# those two windows of the test instance only. $Path must be inside the disposable folder created here.
"""),
    (SMOKE,
     r"""    $nameBox = Wait-For 'the Save dialog file name box' {
        $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, '1001'))
    }
    $nameBox.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Path)
    $saveCondition = [System.Windows.Automation.AndCondition]::new(
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, '1'),
        [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Button))
    $save = Wait-For 'the Save button' { $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $saveCondition) }
    $save.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
""",
     r"""    function Find-DialogWindow([string] $Id, [string] $Class) {
        $condition = [System.Windows.Automation.AndCondition]::new(
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id),
            [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ClassNameProperty, $Class))
        $element = $dialog.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element -and $element.Current.NativeWindowHandle -ne 0) { [IntPtr] $element.Current.NativeWindowHandle }
    }
    $nameBox = Wait-For 'the Save dialog file name box' { Find-DialogWindow '1001' 'Edit' }
    $save = Wait-For 'the Save button' { Find-DialogWindow '1' 'Button' }
    $null = [VmcSmoke.Native]::SendMessageW($nameBox, 0x000C, [IntPtr]::Zero, $Path)          # WM_SETTEXT
    if (-not [VmcSmoke.Native]::PostMessageW($save, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero)) { # BM_CLICK
        throw 'Could not post the Save click to the export dialog.'
    }
"""),
]

if __name__ == "__main__":
    runner = runpy.run_path(str(Path(__file__).with_name("0002_add_memory_timeline.py")))
    runner["main"].__globals__["EDITS"] = EDITS
    raise SystemExit(runner["main"]())
