# Stops the app, removes the startup entry and the installed files. Settings/log in %LOCALAPPDATA%\CoolMediaPlayer are kept.
Get-Process CoolMediaPlayer -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "CoolMediaPlayer" -ErrorAction SilentlyContinue
$dest = Join-Path $env:LOCALAPPDATA "Programs\CoolMediaPlayer"
if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
"Uninstalled."
