# Verifies the panel never steals focus: clicks a point on the panel while Notepad is foreground.
param([int]$X, [int]$Y)
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class FT {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  public static string Who(IntPtr h) { uint pid; GetWindowThreadProcessId(h, out pid); string n = "?"; try { n = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; } catch {} return h + " " + n + " '" + Title(h) + "'"; }
  public struct POINT { public int X, Y; }
  public static string Title(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString(); }
}
'@
[FT]::SetProcessDPIAware() | Out-Null
$form = 'Add-Type -AssemblyName System.Windows.Forms; $f = New-Object System.Windows.Forms.Form; $f.Text = "CMP focus target"; $f.StartPosition = "CenterScreen"; $f.Add_Shown({ $f.Activate() }); [System.Windows.Forms.Application]::Run($f)'
$np = Start-Process powershell -ArgumentList '-NoProfile', '-Command', $form -PassThru; Start-Sleep 3
$before = [FT]::GetForegroundWindow()
"Foreground before: $([FT]::Who($before))"
$p = New-Object FT+POINT; [FT]::GetCursorPos([ref]$p) | Out-Null
[FT]::SetCursorPos($X, $Y) | Out-Null; Start-Sleep -Milliseconds 300
[FT]::mouse_event(0x2, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80
[FT]::mouse_event(0x4, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 400
$after = [FT]::GetForegroundWindow()
"Foreground after:  $([FT]::Who($after))"
[FT]::SetCursorPos($p.X, $p.Y) | Out-Null
if ($before -eq $after) { "PASS: focus unchanged" } else { "FAIL: focus moved" }
Stop-Process -Id $np.Id -Force
