# Dev loop: stop the running instance, build, launch, optionally capture the right side of the screen.
param([string]$Shot = "", [int]$Wait = 3, [string]$AppArgs = "")
$root = Split-Path $PSScriptRoot -Parent
Get-Process NowPlayingPanel -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300
$build = dotnet build "$root\src\App" 2>&1 | Select-String -Pattern " error |Build succeeded" | Select-Object -Unique
$build
if ($build -match " error ") { exit 1 }
$exe = Get-ChildItem -Recurse "$root\src\App\bin\Debug" -Filter NowPlayingPanel.exe | Select-Object -First 1
if ($AppArgs) { $p = Start-Process $exe.FullName -ArgumentList $AppArgs -PassThru } else { $p = Start-Process $exe.FullName -PassThru }
Start-Sleep $Wait
$p.Refresh()
"Alive: $(-not $p.HasExited)  Private: $([math]::Round($p.PrivateMemorySize64/1MB)) MB"
if ($Shot) {
  Add-Type -AssemblyName System.Windows.Forms, System.Drawing
  Add-Type -TypeDefinition 'using System.Runtime.InteropServices; public static class DpiX { [DllImport("user32.dll")] public static extern bool SetProcessDPIAware(); }'
  [DpiX]::SetProcessDPIAware() | Out-Null
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $w = 900; $h = [math]::Min(1500, $b.Height)
  $bmp = New-Object System.Drawing.Bitmap $w, $h
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($b.Right - $w, [int](($b.Height - $h) / 2), 0, 0, $bmp.Size)
  $bmp.Save($Shot, [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
  "Shot: $Shot"
}
