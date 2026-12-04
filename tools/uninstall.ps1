# Stops the app, removes the startup entry and the installed files. Settings/log in %LOCALAPPDATA%\NowPlayingPanel are kept.
Get-Process NowPlayingPanel -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "NowPlayingPanel" -ErrorAction SilentlyContinue
$dest = Join-Path $env:LOCALAPPDATA "Programs\Now Playing Panel"
if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
"Uninstalled."
