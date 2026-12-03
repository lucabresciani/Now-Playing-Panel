# Publishes a self-contained Release build to %LOCALAPPDATA%\Programs\CoolMediaPlayer and starts it.
# From there the app registers itself to start with Windows (tray menu: "Avvia con Windows").
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$dest = Join-Path $env:LOCALAPPDATA "Programs\CoolMediaPlayer"
Get-Process CoolMediaPlayer -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
dotnet publish "$root\src\App" -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -o $dest
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
Start-Process (Join-Path $dest "CoolMediaPlayer.exe") -ArgumentList "--background"
"Installed to $dest and started."
