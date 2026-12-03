# Waits until the user has been idle >= 60 s, then reveals the panel and clicks the LOCK button
# (harmless: no media command). Clicks only if the panel window is actually visible.
param([int]$LockX = 2972, [int]$LockY = 1465, [int]$MaxWaitMin = 45)
$root = Split-Path $PSScriptRoot -Parent
$deadline = (Get-Date).AddMinutes($MaxWaitMin)
while ([double](& "$PSScriptRoot\idle.ps1") -lt 60) {
  if ((Get-Date) -gt $deadline) { "ABORT: user never idle"; exit 2 }
  Start-Sleep 5
}
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class CT {
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  public struct POINT { public int X, Y; }
  public static bool AnyVisible(uint pid) { bool v = false; EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) v = true; return true; }, IntPtr.Zero); return v; }
}
'@
[CT]::SetProcessDPIAware() | Out-Null
$proc = Get-Process CoolMediaPlayer | Select-Object -First 1
$orig = New-Object CT+POINT; [CT]::GetCursorPos([ref]$orig) | Out-Null
$fgBefore = [CT]::GetForegroundWindow()
[CT]::SetCursorPos(3071, 960) | Out-Null; Start-Sleep -Milliseconds 700
$visible = [CT]::AnyVisible([uint32]$proc.Id)
"revealed: $visible"
if ($visible) {
  [CT]::SetCursorPos($LockX, $LockY) | Out-Null; Start-Sleep -Milliseconds 300
  [CT]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [CT]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 900
  "visible after lock click: $([CT]::AnyVisible([uint32]$proc.Id))"
  "foreground unchanged: $([CT]::GetForegroundWindow() -eq $fgBefore)"
}
[CT]::SetCursorPos($orig.X, $orig.Y) | Out-Null
Get-Content "$env:LOCALAPPDATA\CoolMediaPlayer\log.txt" -Tail 4
