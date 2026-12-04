# Starts (or restarts) the silent fake media session. Usage: fake-media.ps1 [-Title t] [-Artist a] [-C1 #hex] [-C2 #hex] [-Stop]
param([string]$Title = "Midnight Glass", [string]$Artist = "The Test Signals", [string]$C1 = "#FF6A3D", [string]$C2 = "#7B2FF7", [switch]$Stop)
Get-Process FakeMediaSource -ErrorAction SilentlyContinue | Stop-Process -Force
if ($Stop) { return }
$exe = Get-ChildItem -Recurse "$PSScriptRoot\FakeMediaSource\bin" -Filter FakeMediaSource.exe | Select-Object -First 1
Start-Process $exe.FullName -ArgumentList "`"$Title`"", "`"$Artist`"", $C1, $C2 -WindowStyle Minimized
Start-Sleep 2
