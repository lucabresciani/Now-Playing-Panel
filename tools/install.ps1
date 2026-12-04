# Developer install from source: publishes a self-contained Release build to
# %LOCALAPPDATA%\Programs\Now Playing Panel (the folder the installer uses) and starts it.
# From there the app registers itself to start with Windows (tray menu: "Start with Windows").
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$dest = Join-Path $env:LOCALAPPDATA "Programs\Now Playing Panel"
Get-Process NowPlayingPanel -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
dotnet publish "$root\src\App" -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -o $dest
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
Start-Process (Join-Path $dest "NowPlayingPanel.exe") -ArgumentList "--background"
"Installed to $dest and started."
