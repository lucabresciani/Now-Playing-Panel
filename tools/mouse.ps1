# Scripted mouse for UI checks. Steps: move:X,Y  click:X,Y  wait:MS   (physical pixels). Restores the cursor at the end.
param([Parameter(ValueFromRemainingArguments)][string[]]$Steps)
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class MS {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  public struct POINT { public int X, Y; }
}
'@
[MS]::SetProcessDPIAware() | Out-Null
$orig = New-Object MS+POINT; [MS]::GetCursorPos([ref]$orig) | Out-Null
foreach ($s in $Steps) {
  $kind, $arg = $s -split ':', 2
  switch ($kind) {
    'move'  { $x, $y = $arg -split ','; [MS]::SetCursorPos([int]$x, [int]$y) | Out-Null }
    'click' { $x, $y = $arg -split ','; [MS]::SetCursorPos([int]$x, [int]$y) | Out-Null; Start-Sleep -Milliseconds 250
              [MS]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [MS]::mouse_event(4,0,0,0,[UIntPtr]::Zero) }
    'wait'  { Start-Sleep -Milliseconds ([int]$arg) }
  }
}
[MS]::SetCursorPos($orig.X, $orig.Y) | Out-Null
