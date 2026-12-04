# Builds the release files into artifacts\:
#   NowPlayingPanel-Setup-<version>.exe           installer (needs Inno Setup 6; skipped with a warning if missing)
#   NowPlayingPanel-<version>-win-x64-portable.zip  the same self-contained app, unzip and run
# Usage: tools\build-release.ps1 [-Version 1.2.3]   (default: <Version> in src\App\NowPlayingPanel.App.csproj)
param([string]$Version)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
if (-not $Version) {
  $Version = ([xml](Get-Content "$root\src\App\NowPlayingPanel.App.csproj")).Project.PropertyGroup.Version |
    Where-Object { $_ } | Select-Object -First 1
}
$out = Join-Path $root "artifacts"
$publish = Join-Path $out "publish"
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue

dotnet publish "$root\src\App" -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -p:Version=$Version -o $publish
if ($LASTEXITCODE -ne 0) { throw "publish failed" }

$zip = Join-Path $out "NowPlayingPanel-$Version-win-x64-portable.zip"
Compress-Archive -Path "$publish\*" -DestinationPath $zip
"Portable: $zip"

$iscc = @(
  "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
  "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
  "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { Write-Warning "Inno Setup 6 not found: installer skipped (https://jrsoftware.org/isinfo.php)."; return }
& $iscc /Qp "/DAppVersion=$Version" "/DPublishDir=$publish" "$root\installer\NowPlayingPanel.iss"
if ($LASTEXITCODE -ne 0) { throw "installer build failed" }
"Installer: $(Join-Path $out "NowPlayingPanel-Setup-$Version.exe")"
