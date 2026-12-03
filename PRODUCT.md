# Product

<!-- impeccable:product-schema 1 -->

## Platform

windows (native desktop, WinUI 3). Not web, iOS or Android. Follow Windows 11 input and accessibility conventions; the visual language is borrowed from Apple Liquid Glass by explicit user request.

## Stack

delegated: C# .NET 10 + WinUI 3 (Windows App SDK 2.7, unpackaged, self-contained). Chosen because it is the only option with real desktop blur behind large rounded corners and direct access to the Windows media and audio APIs.

## Users

A single user (the owner), on their own Windows 11 PC, single monitor. They listen to Spotify (Premium) while working in other apps and want to see and control playback without switching windows.

## Product Purpose

A personal, always-resident "now playing" panel. It is invisible until the cursor rests on the right screen edge, then emerges from that edge. It shows what is playing (Spotify first, otherwise any other playing source) and lets the user control it instantly, without ever stealing focus from the app they are working in. Success: it feels like part of the desktop, not like an application window.

## Positioning

Not a window and not a mini player: a surface that belongs to the screen edge. No taskbar button, no title bar, no window chrome.

## Operating Context

- Launches at Windows login and stays resident (tray icon for quit and settings).
- Revealed by resting the cursor on the right screen edge; hides when the cursor leaves.
- A lock toggle disables the edge reveal, for apps with many controls near the right edge.
- Must never appear over fullscreen games or videos.

## Capabilities and Constraints

- v1 (Windows media APIs): cover art, title and artist, progress bar with seek, play/pause, next, previous, and system master volume with mute.
- Shuffle and repeat toggles: through the Windows media API if Spotify exposes them, otherwise through the Spotify Web API.
- "Like" (save to Spotify library): requires the Spotify Web API (milestone M8, Premium account available).
- The volume slider controls the system master volume, not Spotify's own volume.
- UI language: Italian.

## Brand Commitments

The user explicitly asked for an Apple "Liquid Glass" aesthetic: translucent, blurred, with rounded edges that blend into what lies behind, so that the panel looks like part of the background. The look must be polished and striking.

## Product Principles

1. Never interrupt: the panel never steals focus or appears by accident.
2. Part of the desktop: no window chrome; the material, not borders, defines the shape.
3. The music is the hero: the cover art and the track carry the visual identity.
4. Instant: every control works in one gesture; the panel shows up and goes away without friction.

## Accessibility & Inclusion

Respect the Windows settings for "Animation effects" (reduced motion), "Transparency effects" (solid fallback) and High Contrast. Text stays legible on any background behind the glass.
