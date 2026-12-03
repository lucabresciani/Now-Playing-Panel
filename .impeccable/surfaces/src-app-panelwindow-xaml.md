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
FINISH: unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
