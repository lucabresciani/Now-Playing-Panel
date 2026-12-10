---
name: Now Playing Panel
description: The record under glass. A now-playing panel of thin liquid glass that slides out of the right screen edge and takes its colour from the album.
colors:
  art-neutral: "#6E7896"
  play-orb-neutral: "#586078E6"
  glass-text-dark: "#FFFFFF"
  glass-text-secondary-dark: "#FFFFFFEB"
  glass-text-tertiary-dark: "#FFFFFFE6"
  glass-hover-dark: "#FFFFFF1A"
  glass-pressed-dark: "#FFFFFF2E"
  glass-outer-line-dark: "#00000040"
  slider-track-dark: "#FFFFFF38"
  slider-track-hover-dark: "#FFFFFF47"
  slider-value-dark: "#FFFFFFF2"
  acrylic-tint-dark: "#101014"
  solid-plate-dark: "#202024"
  glass-text-light: "#101014F2"
  glass-text-secondary-light: "#101014C7"
  glass-text-tertiary-light: "#101014A6"
  glass-hover-light: "#00000014"
  glass-pressed-light: "#00000024"
  glass-outer-line-light: "#0000001F"
  slider-track-light: "#00000026"
  slider-track-hover-light: "#00000033"
  slider-value-light: "#101014E6"
  acrylic-tint-light: "#FAFAFC"
  solid-plate-light: "#EEEEF2"
  slider-thumb: "#FFFFFF"
typography:
  title:
    fontFamily: "Segoe UI Variable, Segoe UI, sans-serif"
    fontSize: "20px"
    fontWeight: 600
    letterSpacing: "-0.01em"
  body:
    fontFamily: "Segoe UI Variable, Segoe UI, sans-serif"
    fontSize: "14px"
    fontWeight: 500
  label:
    fontFamily: "Segoe UI Variable, Segoe UI, sans-serif"
    fontSize: "12px"
    fontWeight: 500
rounded:
  card: "28px continuous (left corners only)"
  edge-fillet: "20px concave"
  rim: "26.4px continuous"
  art: "18px"
  full: "9999px"
spacing:
  card-padding: "28px 28px 20px 28px"
  edge-gap: "0px"
  title-top: "18px"
  progress-top: "10px"
  transport-top: "8px"
  volume-top: "6px"
  transport-gap: "22px"
  volume-gap: "10px"
  utility-gap: "4px"
  source-inset: "8px"
components:
  glass-card:
    rounded: "{rounded.card}"
    padding: "{spacing.card-padding}"
    width: "360px"
    height: "624px"
  art-frame:
    backgroundColor: "{colors.glass-hover-dark}"
    rounded: "{rounded.art}"
    size: "304px"
  button-glass-icon:
    textColor: "{colors.glass-text-dark}"
    rounded: "{rounded.full}"
    size: "40px"
  button-glass-icon-hover:
    backgroundColor: "{colors.glass-hover-dark}"
  button-glass-icon-pressed:
    backgroundColor: "{colors.glass-pressed-dark}"
  button-glass-icon-small:
    textColor: "{colors.glass-text-secondary-dark}"
    rounded: "{rounded.full}"
    size: "32px"
  button-transport:
    textColor: "{colors.glass-text-dark}"
    rounded: "{rounded.full}"
    size: "48px"
  play-orb:
    backgroundColor: "{colors.play-orb-neutral}"
    textColor: "{colors.glass-text-dark}"
    rounded: "{rounded.full}"
    size: "64px"
  slider-hairline:
    backgroundColor: "{colors.slider-track-dark}"
    height: "3px"
---

# Design System: Now Playing Panel

Native WinUI 3 app. Tokens live in `src/App/PanelWindow.xaml` theme dictionaries (`Dark`, `Light`, `HighContrast`) and in code (`PanelWindow.xaml.cs`, `PanelWindow.Binding.cs`, `Glass/PinnedAcrylicBackdrop.cs`, `Glass/ArtColor.cs`). Units are DIP; the frontmatter writes them as `px`. Colours in the frontmatter are CSS `#RRGGBBAA`; the XAML source writes the same values as `#AARRGGBB`.

Evidence: the shipped code and two dark-theme captures (`.impeccable/review/panel-dark-over-white.png`, `.impeccable/review/panel-dark-v2.png`; "FakeMediaSource" there is a test player, in use the label names the playing app such as Spotify). Light theme and High Contrast exist in code but were **not captured**; their values below are what the code sets, not an observed look.

## Overview

**Creative North Star: "The Record Under Glass"**

One 360×624 sheet of thin, smoky desktop acrylic grows out of the right screen edge: flush against it, with Apple continuous corners on its left and a concave fillet where it meets the edge. The cover art is its light source: the album's colour bleeds through the glass as a radial wash, glows under the art, fills the play orb and inks the active toggles. Apart from that colour the panel is achromatic: white ink on smoke (dark) or near-black ink on milk (light). It has no window chrome. The rim of light and the material define the shape, not a border.

The panel is dense and quiet. It has six stacked rows, round controls with no chrome at rest, hairline sliders, and three text sizes. Motion is physical: a critically damped spring brings the card in, and it leaves the way it came.

**Key Characteristics:**
- Six glass layers: backdrop, solid plate (fallback), wash A/B, specular, outer line, rim.
- The album colour is the only accent; nothing else is chromatic.
- Every control is a circle (32, 40, 48, 64 DIP).
- Segoe UI Variable at 20/14/12 and Segoe Fluent Icons, the platform's own faces.
- The panel honours the Windows animation, transparency and High Contrast settings.

## Colors

The panel is achromatic glass with one borrowed hue, the album's.

### Primary
- **Borrowed Album Colour** (runtime): `ArtColor.Pick` averages a 24×24 downsample of the cover, weighting each pixel by `0.03 + sat² × max`, then scales the result so its brightest channel is 0.82. It drives the wash, the art shadow, the play orb and the active toggle ink.
- **Slate Neutral** (`art-neutral`): stands in for the album colour when there is no art or decoding fails.
- **Deep Orb** (`play-orb-neutral`): the play orb with no art. With art, the orb is the album colour deepened so its brightest channel is at most 120, at alpha E6.

### Neutral
- **Smoke Ink** (`glass-text-dark`, `-secondary-dark` 92 %, `-tertiary-dark` 90 %): title, then artist, then times, volume and the output picker's chevron on dark glass.
- **Milk Ink** (`glass-text-light` 95 %, `-secondary-light` 78 %, `-tertiary-light` 65 %): the same three roles on light glass.
- **Hover / Pressed Disc** (`glass-hover-*`, `glass-pressed-*`): the only fill a glass button ever shows. The art placeholder reuses the hover value.
- **Outer Line** (`glass-outer-line-*`): a 1 DIP edge that separates the card from bright content behind it.
- **Slider Track / Value / Thumb** (`slider-*`): the hairline track (hover raises its alpha) and the value fill. The thumb is white in both themes.
- **Acrylic Tint / Solid Plate** (`acrylic-tint-*`, `solid-plate-*`): the backdrop tint, and the opaque plate used when glass is not allowed (the plate also serves as the acrylic fallback colour).

### Named Rules
**The Borrowed Colour Rule.** The only hue on the panel comes from the playing album. Nothing has a fixed brand accent, and with no art the panel uses the slate neutral.

**The Deepen-and-Lift Rule.** The album colour is always adjusted to the surface it sits on. The play orb is deepened to a brightest channel of 120 at alpha E6. On dark glass, active toggle ink is lifted to a brightest channel of 235 (left alone if already ≥ 220), and the wash is multiplied by 0.6 so it tints the smoke rather than greying it. On light glass, toggle ink is deepened to a brightest channel of 110. In High Contrast, toggle ink is the system Highlight colour.

## Typography

**Text Font:** Segoe UI Variable (the WinUI default; it is never set explicitly).
**Icon Font:** Segoe Fluent Icons (`Icons` resource).

**Character:** The Windows system face at medium and semibold weights, close to Liquid Glass's vibrancy weights without importing a foreign typeface.

### Hierarchy
- **Title** (600, 20, character spacing -10, one line, ellipsis): the track title.
- **Body** (500, 14, one line, ellipsis): the artist, 1 DIP below the title.
- **Label** (500, 12): elapsed and remaining time (the remaining time is prefixed "-"), the volume percentage (a right-aligned 26 DIP column), and the output device name. Times and the volume value use tabular numerals (`Typography.NumeralAlignment="Tabular"`), so ticking digits never shift.
- **Icon sizes:** 16 in 40 DIP buttons, 14 in 32 DIP buttons, 20 for previous and next, 24 for the play glyph (nudged 2 DIP right), and 72 for the art placeholder.

### Named Rules
**The Three Sizes Rule.** Text comes in 20, 14 and 12 only. Hierarchy comes from size, weight and ink opacity, never from colour.

## Layout

- **Window:** 8 DIP margin + 360 card, 624 + 2 × 20 DIP tall (the body plus a fillet above and below), placed flush against the right edge of the work area under the cursor and vertically centred. The OS window never moves; only the card translates, so the screen edge clips the glass as it slides. The window region follows the glass, so clicks in the margin and in the fillet bites reach the app below, and hovering a fillet counts as hovering the panel. An open menu is added to the region so the cut margins never clip it, and a scaling change while the panel is open places it again. On a work area shorter than the panel the window shrinks and a `Viewbox` scales the whole panel down to fit, rather than covering the taskbar.
- **Card:** 360×624 DIP. The direction contract asked for 600, but the six rows at contract sizes need about 608 DIP, so the card grew and the spare space sits above the bottom-pinned utility row. `PanelWindow.CardHeight` is the body; `PanelWindow` sets the `Card` height (body + 2 × fillet) and every fillet-dependent margin in code, so the XAML values are only design-time placeholders.
- **Padding:** 28 top, 28 left, 28 right, 20 bottom, leaving a 304 DIP content column.
- **Rows, top to bottom:**
  1. Art, 304×304.
  2. Title and artist, 18 above.
  3. Progress slider with times beneath, 10 above; the times are pulled up 2 DIP.
  4. Transport row, 8 above: centred, 22 apart, previous 48, play orb 64, next 48.
  5. Volume row, 6 above: mute 32, slider, value; 10 between columns.
  6. Utility row, pinned to the bottom (star row): shuffle, repeat, like (hidden until the Web API milestone), the output picker right-aligned with an 8 DIP left margin, and the lock at the far right; 4 between columns.
- **Optical edge:** 32 DIP buttons at the start or end of a row take a -6 DIP outer margin, so their glyphs line up with the 28 DIP text edge.

## Elevation & Depth

Depth comes from the glass layers and one coloured glow. Nothing uses a structural drop shadow.

### Silhouette
- **Body:** 360×624, flush against the screen edge: its right side has no corners and no edge line.
- **Left corners:** Apple continuous corners, radius 28: the curve eases in over 1.53 × 28 DIP of each edge instead of jumping from straight to a circle (UIKit's three-Bézier construction, `Glass/PanelShape`).
- **Edge fillets:** where the top and bottom edges meet the screen edge they bend into it along a concave 20 DIP quarter circle, so the sheet reads as part of the edge. They exist only while the sheet is docked: they cannot travel with it (the window region that cuts them stays put), so they are absent while it slides and grow from 0 to 20 DIP over 160 ms, cubic ease-out, as it comes to rest.
- **How it is built:** the system blur only takes rectangles with circular corners, so the body's blur has circular left corners (radius 28; it differs from the continuous curve by under half a DIP, hidden under the edge lines) and each fillet has a 20 DIP square of blur. The window region cuts the quarter disc out of each square. A region edge is not anti-aliased; at 200 % that is a half-DIP step, covered by the outer line and the rim except at the fillet's last 30°, where those lines stop so no seam runs along the screen's last pixel column.
- Every other layer (plate, wash, specular, edge lines) is a XAML `Path` on the same silhouette.

### Glass stack (bottom to top, all on the silhouette)
1. **Backdrop:** thin `DesktopAcrylicController`, pinned to its active look (`IsInputActive = true`) because the panel never takes focus. Dark: tint `acrylic-tint-dark`, tint opacity 0.45, luminosity 0.66. Light: tint `acrylic-tint-light`, tint opacity 0.24, luminosity 0.64. These are clearer than the first build (0.62 / 0.85 dark), at the owner's request: more of the desktop shows through. The fallback colour is the theme's solid plate.
2. **Solid plate:** `solid-plate-*`, shown only in High Contrast or when Windows transparency effects are off.
3. **Wash A / Wash B:** a radial gradient, centre and origin at 40 % of the body's height (0.5, 0.4 of the body), radius 0.95 × 0.6 of the body. Stops are album colour at alpha 80 (0), 40 (0.6) and 00 (1). Layer opacity is 0.6 with art and 0.3 without. The two layers cross-fade on track change.
4. **Specular band:** a vertical gradient over the body of white at alpha 24 (0), 08 (0.12) and 00 (0.3); the top fillet takes the first stop.
5. **Outer line:** 1 DIP just inside the edge, `glass-outer-line-*`. Open along the screen edge.
6. **Rim of light:** 1.25 DIP, inset 1 (its centre line 1.6 DIP in), open along the screen edge. A diagonal gradient (top-left to bottom-right) of white at alpha A6 (0), 26 (0.28) and 0D (0.62), then warm white #FFF4E6 at alpha 4D (1).

### Shadow Vocabulary
- **Art glow:** a composition drop shadow, blur 56, offset (0, 18), opacity 0.85, coloured by the album and animated to each new colour over 700 ms. The caster is inset 20 DIP from the art. It is visible only behind real cover art, never behind the translucent placeholder.

### Named Rules
**The Honest Glass Rule.** When glass is not allowed it becomes an opaque plate, not a faded fake. With transparency off, the solid plate appears and the wash still carries the music. In High Contrast, the wash, specular band, rim and art glow are all removed, and the plate uses the system Window colour.

## Shapes

- The sheet has Apple continuous corners of radius 28 on the left, no corners on the screen edge, and 20 DIP concave fillets into the edge. The rim follows the same outline 1 DIP inside.
- The art has radius 18.
- Every control is a full circle, except the output picker, a pill of radius 16.
- The sliders are 3 DIP lines with 12 DIP round thumbs and no thumb border.
- There are no rectangles with visible edges inside the card and no dividers.

## Components

### Glass Icon Buttons
*No chrome at rest; a soft glass disc answers the pointer.*
- **Sizes:** standard 40 (glyph 16); small 32 (glyph 14, secondary ink) for mute, shuffle, repeat, like and lock; transport 48 (glyph 20) for previous and next.
- **States:**
  - Rest: no fill.
  - Hover: `glass-hover-*` disc.
  - Pressed: `glass-pressed-*` disc and the glyph at 0.8 opacity.
  - Disabled: the glyph at 0.35 opacity.
- **Focus:** the system focus visual, at margin -2, following the round disc (CornerRadius 999). The panel is never the foreground window, so after the one start-up activation focus rests on an invisible, chrome-less sink and no stray ring is drawn.
- **High Contrast:** the disc stays Window-coloured, and hover or press draws a 2 DIP Highlight ring instead of a fill.
- **Toggles (shuffle, repeat):** active means the glyph takes the album-derived ink (see the Deepen-and-Lift Rule), and the UIA name gains ": attiva".

### Output Picker
*Where the sound is going, and a click to send it elsewhere.*
- **Place:** the utility row, right-aligned before the lock. It replaced the source label ("Spotify"): the source is evident from the art and title, the output was not visible anywhere.
- **Pill:** 32 DIP high, radius 16, padding 10 / 9. Same states as the glass icon buttons, drawn as a pill: no chrome at rest, `glass-hover-*` fill with its 1 DIP stroke on hover, `glass-pressed-*` and content at 0.8 on press, 0.35 when disabled. Press dip as everywhere.
- **Content (7 apart):** a 14 DIP glyph (headphones E7F6 when the device name says headphones, headset, earbuds, AirPods or cuffie, else speakers E7F5), the device name (Label, secondary ink, trimmed with an ellipsis), and an 8 DIP chevron-up E70E in tertiary ink.
- **Name:** Windows names an endpoint "Endpoint (Adapter)". If the endpoint part is generic (Speakers, Altoparlanti, Headphones, Digital Output...) the adapter is shown ("AirPods4 di Luca", "Realtek(R) Audio"); otherwise the endpoint part is ("DELL U2720Q"). With no device: "Nessuna uscita". The tooltip and UIA name give the full Windows name: "Uscita audio: Headphones (AirPods4 di Luca). Clic per cambiarla".
- **Menu:** a native MenuFlyout opening above the pill, right-aligned, drawn inside the window (`ShouldConstrainToRootBounds`). Radius 14, max width 300, a near-opaque `menu-glass-fill` plate (dark #F2242428, light #F7F5F5F8) with a 1 DIP `menu-glass-line` hairline: in-window acrylic has nothing to blur in this transparent window and was illegible. One toggle item per active output, each with its glyph, the current default checked; two outputs of one adapter keep their full Windows names. The list is re-read every time the menu opens.
- **Switching:** choosing an item makes it the Windows default output for every role (console, multimedia, communications), as the Sound settings do. The pill shows the new name at once and the volume row rebinds to the new device. The menu closes when the panel hides.

### Play Orb
*The primary action: the album colour under glass.*
- **Size:** 64 DIP circle, with a white glyph.
- **Fill:** the album colour deepened to a brightest channel of 120, at alpha E6.
- **Sheen:** a vertical gradient of white at alpha 59 (0) to 00 (0.55). Its opacity is 0.75 at rest and 1 on hover.
- **Rim:** 1 DIP diagonal, white at alpha CC to 26.
- **Pressed:** 0.85 opacity. **Disabled:** 0.4 opacity.
- **High Contrast:** system ButtonFace fill, ButtonText glyph and 1 DIP ButtonText rim (the white rim is dropped), no sheen, and a 2 DIP Highlight ring on hover and press.
- **Behaviour:** the glyph flips the moment the orb is clicked and reverts if the session rejects the command.

### Live Spectrum (translucent halos around the cover)
*The music made visible, with restraint: halos of the album's one colour breathing out of the record. The owner's reference is the layered visualizers of the trap/EDM channels, asked for "finer, more refined, fewer colours".*
- **The cover steps back:** while the halos run, the art and its shadow ease to 80 % (450 ms, ease-out) and return to full size when the music stops. On every kick they grow a further 5 % × bass², where bass is the loudest of the four lowest bands.
- **Form:** four solid waves around the art's outline, riding the scaled art's edge, all in one colour and each translucent.
  - From back to front they reach 1.25, 0.95, 0.68 and 0.42 × 24 DIP at full level.
  - Their opacity is 10, 15, 22 and 32 %, so where they overlap the colour deepens toward the art and fades outward in soft steps.
  - At silence each is a hairline (4, 3, 2 and 1 DIP).
  - Each wave behind trails the one in front by 3 frames (about 50 ms), so the edges ripple as the music moves.
- **Colour:** the album ink (the Deepen-and-Lift Rule: lifted on dark glass, deepened on light).
- **Drawing:**
  - *Bars:* a wave is 240 overlapping round-ended bars, 9 DIP wide, on the outward normal. They start 8 DIP under the art, and each corner gets a 70 DIP share of the bars so the 90° fan stays solid.
  - *Flattening:* each wave is drawn opaque, off-screen, into a live VisualSurface, and only that picture is translucent. Overlapping bars therefore never show as darker seams.
  - *Expressions:* lengths and positions are composition expressions over property sets (one per wave for the 30 band levels, one for the art's scale). A frame writes a few numbers on the UI thread. No Win2D.
- **Layout of the spectrum:** mirrored. Lows are at the top centre and highs at the bottom centre, with both sides identical. Neighbouring bands are blended (two passes of a 1-2-1 kernel) and cosine-interpolated between bars.
- **Signal and levels:**
  - WASAPI loopback of the playing app, falling back to the whole output; a 2048-point FFT into 30 log bands, 45 Hz to 14 kHz, with a +3 dB/octave tilt.
  - A band's level is 0.6 × shape (against a peak relaxing at 9 dB/s, over a 30 dB floor, squared) + 0.7 × punch (rise over its own one-second average, full at 10 dB).
  - The smoother uses a 40 ms attack and a 250 ms release, capped at about 60 fps.
- **When it runs:** only while the panel is shown, the music is playing, Windows animations are on and High Contrast is off. Otherwise the audio client is closed, the frame callback is unhooked and the art is at full size. With animations off it is absent, not frozen.
- **Cost:** with music playing, about 2.5–3 % of total CPU (16 logical cores).

### Hairline Sliders (progress, volume)
- **Track:** 3 DIP, `slider-track-*` (hover uses `slider-track-hover-*`).
- **Value fill:** `slider-value-*`, solid ink on hover or press.
- **Thumb:** a 12 DIP white dot with no outer ring.
- **Hit band:** 24 DIP tall, with 10 DIP before and after the content.
- No value tooltip.

### Art Frame
- 304 DIP square, radius 18, using uniform-to-fill.
- With no art, it shows the placeholder fill and the 72 DIP glyph E C4F in tertiary ink.

### Motion (all components)
- **Show:** a spring on Translation, damping 1.0 (critically damped), period 55 ms. It starts from wherever the card is, so it can be interrupted. No fade: the sheet is solid and the screen edge reveals it. No overshoot either, because the sheet is joined to the edge and an overshoot would pull it away for a moment. When the sheet is visibly at rest (380 ms in, within about 3 DIP) the fillets grow into the edge over 160 ms.
- **Hide:** the fillets drop at once, then a spring back into the edge (card width + 8), damping 1.0, period 40 ms, at full opacity. The window is hidden after 420 ms (220 ms with animations off).
- **Wash:** a 700 ms opacity cross-fade between A and B. On show, the wash blooms in 90 ms after the card starts moving.
- **Press dip:** scale 0.92 around the centre on pointer press, transitioning over 140 ms, and back to 1 on release, capture loss or exit.
- **Windows "Animation effects" off:** no spring and no dip; the card cross-fades in and out in place over 200 ms, fillets included, and the wash appears at once.

### Accessibility
- **Contrast:** the floor is 4.5:1 for every text run. In the dark theme, over a pure white window (the worst case), the brightest glass behind text measured #676769: about 5.6:1 for full ink, 5.1:1 for secondary and 4.9:1 for tertiary. The light theme and High Contrast were not measured or captured.
- **UIA names** are in English, and stateful names update live ("Pause" / "Play" / "Open Spotify", "Unmute", "Unlock panel", "...: on").
- **Decorative elements** (art image, placeholder glyph) are `AccessibilityView="Raw"`. The glass layers are not hit-testable.

## Do's and Don'ts

### Do:
- **Do** take every accent from the playing album through `ArtColor`, and adjust it to its surface (orb deepened to a brightest channel of 120 at E6; toggle ink lifted to 235 on dark, deepened to 110 on light).
- **Do** keep the six-layer glass stack in its order, all on the one silhouette (`Glass/PanelShape`): flush to the edge, continuous radius-28 corners, 20 DIP fillets.
- **Do** make every control a circle, with no chrome at rest and a disc only on hover or press.
- **Do** keep text to 20/600, 14/500 and 12/500 in Segoe UI Variable, and icons in Segoe Fluent Icons.
- **Do** gate every animation on the Windows animation setting, and swap the glass for the solid plate when transparency is off or High Contrast is on.
- **Do** change the panel's size through the constants in `PanelWindow` (`CardWidth`, `CardHeight`, `Flare`): the code derives the `Card` height, margins and window region from them.

### Don't:
- **Don't** introduce a fixed brand accent (for example, the green of a mini-Spotify); the album supplies the colour.
- **Don't** use flat rectangular buttons, list rows or dividers on the glass.
- **Don't** lighten dark glass with the wash; on dark glass it is multiplied by 0.6 so it tints the smoke.
- **Don't** show the art glow behind the translucent placeholder.
- **Don't** add bounce or overshoot to the show or hide springs (both damping 1.0): the sheet must never leave the edge.
- **Don't** draw an edge line along the screen edge or let the fillet lines reach the screen's last pixel column.
