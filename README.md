# Now Playing Panel

A translucent "now playing" panel for Windows 11. It stays out of sight until you rest the cursor on the right edge of the screen, then slides out to show what is playing and lets you control it, without taking focus from the app you are working in.

![Now Playing Panel on an empty Windows 11 desktop](docs/images/desktop.jpg)

## Features

- **Edge reveal.** Rest the cursor on the right screen edge and the panel slides out; move away and it hides. No window, no taskbar button, just a tray icon.
- **Never steals focus.** Clicking the panel doesn't take focus away from the app you're typing in.
- **Spotify first, any player second.** Spotify is shown when it's open; otherwise the panel follows any app that reports to Windows media controls (web browsers, the Windows Media Player app, foobar2000 and more).
- **Controls:** cover art, title and artist, seekable progress bar, previous, play/pause, next, shuffle and repeat (when the player supports them).
- **System volume and mute**, plus a picker for the audio output device (speakers, headphones, monitor...).
- **Album colours.** The glass takes its tint from the cover art.
- **Live spectrum.** Soft halos in the album's colour pulse around the cover with the music. The capture follows only the playing app when Windows allows it.
- **Stays out of the way.** It never appears over fullscreen games or videos. A lock button (and a tray option) turns the edge reveal off for apps with controls near the right edge.
- **Accessible.** Follows the light/dark theme, falls back to a solid surface when "Transparency effects" is off or High Contrast is on, and respects "Animation effects" (reduced motion). Every control has an accessible name.
- **Private.** No network access, no telemetry, no account. Settings live in `%LOCALAPPDATA%\NowPlayingPanel`.

## Requirements

| | |
|---|---|
| **OS** | Windows 11 (developed and tested on it). Windows 10 version 2004 or later should run it, but it is untested. |
| **Architecture** | x64. Windows 11 on ARM runs the x64 build through emulation (untested). |
| **Runtime** | None to install: .NET and the Windows App SDK are bundled. |
| **Disk / memory** | About 290 MB installed; about 150 MB of RAM while running. |
| **Display** | One monitor. The panel lives on the right edge of the primary screen. |
| **Player** | Spotify desktop app (Free or Premium), or any app that shows up in the Windows media flyout. |

## Install

1. Go to the [latest release](https://github.com/lucabresciani/now-playing-panel/releases/latest).
2. Download **`NowPlayingPanel-Setup-<version>.exe`** and run it. It installs for your user only and doesn't need administrator rights.
3. The panel starts right away and, from then on, at every Windows sign-in. You can turn that off from the tray icon menu ("Start with Windows").

> **Windows SmartScreen:** the installer isn't code-signed, so Windows may show "Windows protected your PC". Click **More info**, then **Run anyway**.

**Portable version:** download `NowPlayingPanel-<version>-win-x64-portable.zip`, extract it anywhere and run `NowPlayingPanel.exe`. It doesn't add Start menu entries; "Start with Windows" points to wherever you extracted it.

**Update:** run the newer installer; it replaces the old version and keeps your settings.

**Uninstall:** *Settings â†’ Apps â†’ Installed apps â†’ Now Playing Panel â†’ Uninstall*. This also removes the startup entry and the settings folder.

## Build from source

Requirements: Windows 10/11 x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Visual Studio is optional; the Windows SDK pieces come from NuGet.

```powershell
git clone https://github.com/lucabresciani/now-playing-panel.git
cd now-playing-panel
dotnet build NowPlayingPanel.slnx -c Release
dotnet test tests/Core.Tests -c Release
```

| Script | What it does |
|---|---|
| `tools\run.ps1` | Builds a Debug build and launches it (dev builds never register themselves at startup). |
| `tools\install.ps1` | Publishes a Release build to `%LOCALAPPDATA%\Programs\Now Playing Panel` and starts it. |
| `tools\uninstall.ps1` | Removes what `install.ps1` installed. |
| `tools\build-release.ps1` | Builds the portable zip and, if [Inno Setup 6](https://jrsoftware.org/isinfo.php) is installed, the installer, into `artifacts\`. |

Releases are built by GitHub Actions: pushing a tag such as `v1.0.0` runs [`release.yml`](.github/workflows/release.yml), which tests, builds the installer and the portable zip, and attaches them to a GitHub release.

## Technical overview

- **Stack:** C# on .NET 10, WinUI 3 (Windows App SDK 2.7), unpackaged and self-contained.
- **Now playing:** Windows Global System Media Transport Controls (GSMTC) sessions; Spotify takes priority over other sessions.
- **Volume and outputs:** Windows Core Audio (via NAudio) for the master volume and mute; the default output is switched through the same `IPolicyConfig` interface the Sound control panel uses.
- **Spectrum:** WASAPI loopback capture, per-process where Windows supports it, otherwise system-wide. It runs only while the panel is visible, and is drawn with the Windows composition engine.
- **Glass:** desktop acrylic on a borderless, non-activating window, tinted from the cover art.

```
src/App      WinUI 3 app: panel window, tray icon, edge trigger, glass and spectrum visuals
src/Core     UI-free logic: media sessions, volume, spectrum analysis, edge-reveal state machine, settings
tests/       xUnit tests for Core
tools/       dev scripts and a fake media source for testing
installer/   Inno Setup script
```

[DESIGN.md](DESIGN.md) documents the visual design in detail.

### Dependencies

| Package | Used for | License |
|---|---|---|
| [Microsoft.WindowsAppSDK](https://github.com/microsoft/WindowsAppSDK) | WinUI 3, windowing, acrylic | MIT |
| [WinUIEx](https://github.com/dotMorten/WinUIEx) | Window helpers and backdrops | MIT |
| [H.NotifyIcon.WinUI](https://github.com/HavenDV/H.NotifyIcon) | Tray icon | MIT |
| [NAudio.Wasapi](https://github.com/naudio/NAudio) | Core Audio volume and loopback capture | MIT |

## License

[MIT](LICENSE). Spotify is a trademark of Spotify AB; this project is not affiliated with or endorsed by Spotify.
