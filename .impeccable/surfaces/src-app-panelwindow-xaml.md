---
version: 1
slug: "src-app-panelwindow-xaml"
primary_target: "src/App/PanelWindow.xaml"
related_targets: []
---

# Surface: edge panel (PanelWindow)

Scope: the single surface of the app, the now-playing panel revealed from the right screen edge. Visitor mode: Operate (glance, then control playback without leaving the current app).
Audience/job: the owner, mid-task in another app, checks what is playing and controls it in one gesture. Content: cover art, title, artist, progress with seek, prev/play-pause/next, system volume and mute, shuffle, repeat, like (Web API), lock toggle. Constraints: no window chrome, never steals focus, Italian copy, respects reduced motion, transparency off, and High Contrast.

## Direction contract
THESIS: the record under glass. The cover art is the panel's light source: a thin, clear sheet of liquid glass floats 12 px off the screen edge and picks up the colour of the music behind it. It refuses the category default, a dark rectangular mini-Spotify with a green accent and list rows.
OWN-WORLD: clear, thin glass (thin acrylic, low tint) bordered by a rim of light (bright top-left, dim at the sides, warm bottom-right) and a soft specular band at the top. The only accent is a wash of the album's dominant colour bleeding through the glass and onto the play orb. Type is Segoe UI Variable with vibrancy weights. Icons are Segoe Fluent Icons. Controls are round glass orbs and pills, with no flat buttons.
STORY: the user reads the track at a glance, acts in one click, and moves away. The panel leaves the way it came in.
FIRST VIEWPORT: a 360×600 DIP card, radius 28, vertically centred on the work area, 12 px from the right edge. From the top:
- the art is 304 px square, radius 18, with a shadow tinted by its colour;
- the title is 20 semibold and the artist 14 at 72 %;
- the progress hairline has tabular times;
- the transport row has prev, a 64 px glass play orb (primary action, centre) and next;
- the volume row has a speaker glyph and a slider;
- the utility row has shuffle, repeat, heart, and the lock at the far right.
FORM: pinned by the brief (Apple Liquid Glass, user-specified); no concept-seed roll; Operate mode; code-led. Seed key: pinned-by-brief.
Signature interaction: the panel materialises from the edge. The glass slides in on a critically damped spring while its colour wash blooms in, and the motion can be interrupted mid-flight. On a track change the wash cross-fades to the new album's colour.
ADAPTATIONS (accepted at finish review, 2026-12-03):
- The glass is joined to the screen edge instead of floating 12 px off it (owner's request, 2026-12-10). It sits flush, with Apple continuous corners on the left and a concave 20 DIP fillet into the edge top and bottom, so it reads as emerging physically from the edge. The show spring lost its overshoot and the slide its fade for the same reason. The fillets appear only once the sheet has docked and drop before it leaves.
- The card is 360×624, not 600. The six rows at contract sizes need about 608 DIP, and the spare space sits above the bottom-pinned utility row. `PanelWindow` derives the `Card` height (body + 2 × fillet) and the fillet margins from its constants.
- The utility row also carries the output picker (a glass pill with the current output device and a menu to switch it) to the left of the lock. It replaced the earlier source label ("Spotify") at the owner's request on 2026-12-04.
- Dark glass uses tint 0.45 and luminosity 0.66, cleared from the first build's 0.62 / 0.85 at the owner's request to show more desktop. Over a pure white window, text holds at least 4.9:1 (tertiary ink was raised to 90 % for it).
- The artist line is 92 % opacity rather than 72 %, for legibility on the glass.
ADDITION (requested by the owner, 2026-12-03, revised the same day): a live spectrum of four translucent halos in the album's one colour around the cover. Each is wider and fainter than the one in front and trails it slightly, so the colour deepens toward the art and fades outward in soft steps. The layering is in the spirit of the trap/EDM visualizers the owner named, kept "fine and refined, fewer colours". While music plays the cover steps back to 80 % to give them room, which the owner explicitly accepted, and it pulses with the kick. Earlier takes (thin bars, a glowing line, multicolour solid waves) were rejected. Nothing sits under text. Absent with animations off or in High Contrast.
FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
