# Memory soak: an isolated, locked, hidden test instance follows only the fake source, which changes track
# every -Interval seconds. Samples private bytes / working set every -Every seconds for -Minutes.
# Never touches the user's instance, settings, startup entry or media (NPP_DATA_DIR + NPP_FOLLOW_ONLY).
param([double]$Minutes = 4, [double]$Interval = 1.5, [int]$Every = 15, [string]$Config = "Release", [string]$AppArgs = "--background", [switch]$Shown, [double]$QuietTail = 0)
$root = Split-Path $PSScriptRoot -Parent
$data = Join-Path $env:TEMP "npp-soak"
Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $data | Out-Null
'{ "locked": true, "startAtLogin": false, "dwellMs": 200, "hideDelayMs": 400, "glassMode": "Acrylic" }' |
  Set-Content (Join-Path $data "settings.json") -Encoding ascii

$exe = Get-ChildItem -Recurse "$root\src\App\bin\$Config" -Filter NowPlayingPanel.exe | Select-Object -First 1
if (-not $exe -or $exe.FullName -notmatch '\\bin\\') { throw "build $Config first (must run from bin\ so it never touches the Run key)" }
$fake = Get-ChildItem -Recurse "$root\tools\FakeMediaSource\bin" -Filter FakeMediaSource.exe | Select-Object -First 1

Get-Process FakeMediaSource -ErrorAction SilentlyContinue | Stop-Process -Force
$f = Start-Process $fake.FullName -ArgumentList "Soak", "Tester", "#FF6A3D", "#7B2FF7", "--cycle=$Interval" -WindowStyle Minimized -PassThru

$env:NPP_DATA_DIR = $data; $env:NPP_FOLLOW_ONLY = "FakeMediaSource"
if ($Shown) { $env:NPP_OFFSCREEN = "1"; $AppArgs = "--pin" } # rendered as shown, but outside the monitor
$p = Start-Process $exe.FullName -ArgumentList $AppArgs -PassThru
Remove-Item Env:NPP_DATA_DIR, Env:NPP_FOLLOW_ONLY, Env:NPP_OFFSCREEN -ErrorAction SilentlyContinue

$end = (Get-Date).AddMinutes($Minutes)
"time,privMB,wsMB,handles,threads"
while ((Get-Date) -lt $end -and -not $p.HasExited) {
  Start-Sleep $Every; $p.Refresh()
  "{0:HH:mm:ss},{1:N1},{2:N1},{3},{4}" -f (Get-Date), ($p.PrivateMemorySize64 / 1MB), ($p.WorkingSet64 / 1MB), $p.HandleCount, $p.Threads.Count
}
# Quiet tail: stop changing tracks (the session disappears) and watch the memory settle.
if ($QuietTail -gt 0 -and -not $p.HasExited) { $f | Stop-Process -Force -ErrorAction SilentlyContinue; "--- fake source stopped: quiet tail ---"; $end = (Get-Date).AddMinutes($QuietTail); while ((Get-Date) -lt $end -and -not $p.HasExited) { Start-Sleep $Every; $p.Refresh(); "{0:HH:mm:ss},{1:N1},{2:N1},{3},{4}" -f (Get-Date), ($p.PrivateMemorySize64 / 1MB), ($p.WorkingSet64 / 1MB), $p.HandleCount, $p.Threads.Count } }
if ($p.HasExited) { "TEST INSTANCE EXITED (code $($p.ExitCode))" } else { $p | Stop-Process -Force }
$f | Stop-Process -Force -ErrorAction SilentlyContinue
"tracks seen: " + (Select-String -Path (Join-Path $data "log.txt") -Pattern "following" | Measure-Object).Count + " follow lines"
Get-Content (Join-Path $data "log.txt") -Tail 4
