# Shows an isolated, pinned test instance for a few seconds (it follows whatever is playing, read-only),
# captures -Frames screenshots of the panel and measures its CPU while the spectrum runs, then closes it.
param([string]$OutPrefix = ".impeccable/review/spectrum", [int]$Frames = 3, [string]$Config = "Release")
$root = Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition 'using System.Runtime.InteropServices; public static class Dpi2 { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'
[Dpi2]::SetProcessDPIAware() | Out-Null

$data = Join-Path $env:TEMP "npp-shot"
Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory -Force $data | Out-Null
'{ "locked": true, "startAtLogin": false, "dwellMs": 200, "hideDelayMs": 400, "glassMode": "Acrylic" }' | Set-Content (Join-Path $data "settings.json") -Encoding ascii
$exe = Get-ChildItem -Recurse "$root\src\App\bin\$Config" -Filter NowPlayingPanel.exe | Select-Object -First 1
$env:NPP_DATA_DIR = $data
$p = Start-Process $exe.FullName -ArgumentList "--pin" -PassThru
Remove-Item Env:NPP_DATA_DIR
Start-Sleep 5

$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$w = 900; $x = $screen.Width - $w
for ($i = 1; $i -le $Frames; $i++) {
  $bmp = New-Object System.Drawing.Bitmap $w, 1500
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($x, 160, 0, 0, $bmp.Size); $g.Dispose()
  $bmp.Save((Join-Path $root "$OutPrefix-$i.png")); $bmp.Dispose()
  Start-Sleep -Milliseconds 350
}
$p.Refresh(); $cpu0 = $p.TotalProcessorTime; $t0 = Get-Date
Start-Sleep 5
$p.Refresh(); $cpu = ($p.TotalProcessorTime - $cpu0).TotalMilliseconds / ((Get-Date) - $t0).TotalMilliseconds / [Environment]::ProcessorCount * 100
"CPU while spectrum runs: {0:N2}% of total ({1} logical cores); private {2:N1} MB" -f $cpu, [Environment]::ProcessorCount, ($p.PrivateMemorySize64 / 1MB)
$p | Stop-Process -Force
Get-Content (Join-Path $data "log.txt") -Tail 5
