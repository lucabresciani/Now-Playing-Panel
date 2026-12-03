param([int]$LockX = 0, [int]$LockY = 0)
# Drives the cursor through edge-reveal scenarios and reports whether the panel window became visible.
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class ET {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
  public struct POINT { public int X, Y; }
  public static bool AnyVisible(uint pid) {
    bool vis = false;
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) vis = true; return true; }, IntPtr.Zero);
    return vis;
  }
}
'@
[ET]::SetProcessDPIAware() | Out-Null
$w = [ET]::GetSystemMetrics(0); $h = [ET]::GetSystemMetrics(1)
$proc = Get-Process CoolMediaPlayer | Select-Object -First 1
$orig = New-Object ET+POINT; [ET]::GetCursorPos([ref]$orig) | Out-Null
function Visible { [ET]::AnyVisible([uint32]$proc.Id) }
function Check($name, $expected) { $v = Visible; $ok = $v -eq $expected; "{0,-48} visible={1,-5} expected={2,-5} {3}" -f $name, $v, $expected, ($(if ($ok) {"PASS"} else {"FAIL"})) }
function Away { [ET]::SetCursorPos([int]($w/2), [int]($h/2)) | Out-Null; Start-Sleep -Milliseconds 1200 }

Away; Check "start: cursor in the middle" $false
[ET]::SetCursorPos($w - 1, [int]($h/2)) | Out-Null; Start-Sleep -Milliseconds 80;  Check "edge, 80 ms (before dwell)" $false
Start-Sleep -Milliseconds 500; Check "edge, 580 ms (after dwell)" $true
[ET]::SetCursorPos($w - 200, [int]($h/2)) | Out-Null; Start-Sleep -Milliseconds 800; Check "cursor moved onto the panel" $true
Away; Check "cursor left the panel" $false
[ET]::SetCursorPos($w - 1, 10) | Out-Null; Start-Sleep -Milliseconds 700; Check "top-right corner (close-button zone)" $false
Away
[ET]::SetCursorPos($w - 1, $h - 5) | Out-Null; Start-Sleep -Milliseconds 700; Check "bottom (taskbar band)" $false
Away
# Lock: reveal, click the lock button on the card, then the edge must stay quiet.
if ($LockX) {
  [ET]::SetCursorPos($w - 1, [int]($h/2)) | Out-Null; Start-Sleep -Milliseconds 600
  [ET]::SetCursorPos($LockX, $LockY) | Out-Null; Start-Sleep -Milliseconds 300
  [ET]::mouse_event(0x2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 60; [ET]::mouse_event(0x4,0,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 800; Check "after clicking the lock" $false
  Away
  [ET]::SetCursorPos($w - 1, [int]($h/2)) | Out-Null; Start-Sleep -Milliseconds 700; Check "edge while locked" $false
  Away
}
[ET]::SetCursorPos($orig.X, $orig.Y) | Out-Null
