# Vigil in real 3D

The rules stay flat (`LanternLane.Vigil.Core`, x east, y north). This folder only shows them, with a camera tilted by 50 degrees.

## The fight room

`res://Room3D/DuelRoom3D.tscn` is playable: open the project in Godot, open this scene and press F6. `DuelSimulation` decides everything,
`DuelRoom3D` shows it.

| Key | What it does |
|---|---|
| WASD, mouse | walk, aim |
| left button, tap | strike |
| left button, hold and move | draw the cut, let go to strike |
| right button | glare: a bright cone towards the mouse. Whoever is about to strike with it in the eyes breaks off, covers them and reels round; the golden arc shows the open side. Too early, and the flame sinks for half a second |
| space | dodge |
| E (or shift), once on, once off | salt line while walking; it also ends with the pouch; back to its start or to a wall closes it |
| Q, tap, with a charged lantern | the flash, when three good glares have charged the lantern; it dazzles whoever stands in the light |
| Q, once closed, once open | the lantern (`DuelGrip`; the key page can turn both back into holding; charged, a longer press closes): walk slowly and unheard; opened close to a ghost that is searching, it startles it, if the last answers to its blows were not all alike |
| Esc, R, F11 | pause (begin again, choose a room, change the keys, picture fine or plain), again at the end, full screen |

These keys are only the start: `DuelMenu` lets every action have another key or mouse button, and hints name the player's own keys
(`DuelKeys`, `{dodge}` in a text stands for the key). Keys, the room reached and the picture setting are kept in `user://duel_profile.json`.

Eight small rooms come first (`DuelRooms`): light, dodge, glare, cut, shadow, salt, sneaking, flash. Each has a door that opens only for
what the room teaches. `DuelPupil` is the practice player for them: it knows what the earlier rooms have taught and reads the card.
The tests ask that it gets through with the card (19 of 20) and not without (at most 1 of 20). It cannot say whether a text is understood.
Whoever goes straight to the verger gets the lessons inside the fight (`DuelLessons`).

The picture setting "fein" draws 1.5 times the points of the screen in each direction with an 8192 shadow map, "einfach" 0.85 times with 2048.

There are two kinds of light. The plain one (`gl_compatibility`) is the usual one. The strong one (`StrongLight`, Forward+) adds haze in which
beams stand, coloured beams under the windows (`WindowBeams`), softer shadows and weak bounced light (VoxelGI). "Licht" in the pause restarts
the game with the other one, `--rendering-method forward_plus` starts it directly. F3 or `-- --frames` shows how long the graphics card needs
for a picture.

After `--`: `--room=1` to `9` chooses the room, `--demo=pupil` plays the small ones, `--demo=adapting`, `salter`, `glare`, `lantern`, `sneak` or `newcomer` (only does what the lessons have shown) lets a practice player fight, `--show=cut`, `shadow` or `salt` plays one idea, `--seed=N`,
`--shot=file.png --at=N` makes a picture after N steps, `--log` prints events and times.

| File | What it shows |
|---|---|
| `ChoirPlace` | floor, walls, windows, the door of a small room; pillars and rubble, rebuilt from the polygon of the rules after each cut |
| `Hunter3D.Moves` | the hunter's poses for each state |
| `Warden3D`, `Lurker3D` | the two ghosts; each point of the plate lies straight above its point in the rules |
| `DuelMenu` | the pause, rooms, keys, picture |
| `DuelEffects` | shadow edges, stroke, swept areas, salt, seal |
| `DuelSounds` | recordings from `Sounds` ([sources](Sounds/SOUNDS.md), all CC0) with computed layers under them; loudness, pitch and delay of each layer stand in one table |
| `DuelAmbience` | wind, an organ that darkens while a ghost is near, a heartbeat when the light is low |

Ghosts and rooms still to be built: [`docs/vigil/design-sheets.md`](../../../docs/vigil/design-sheets.md).

## The courtyard and the checks

A Windows zip that starts straight into this room: `tools/vigil/export_windows.sh <godot>` (the text file and the
starter for the two older rooms come from `docs/vigil/zip`; the program opens those rooms with `-- --rooms`).

| Start | What it does |
|---|---|
| `res://Room3D/Courtyard3D.tscn` | the courtyard, standing still |
| `-- --walk` | the hunter walks around the pillar (for films, `--from=N` skips N frames) |
| `-- --behind` | the hunter behind a wall |
| `-- --shadowcheck` (square window) | compares the drawn shadow with the visibility polygon of the rules |
| `-- --aimcheck` | aiming error with the mouse, floor plane against chest height |

## How it holds together

- **Shadows.** Each obstacle throws its shadow from an invisible prism with exactly the polygon of the rules, higher than the lantern.
  The lantern burns at the point the rules look from. All edges are vertical, so uneven paving does not move the shadow's edge.
- **Camera.** `Eye.Low` is the standard, `Eye.High` the view from above of the first versions (F2 switches, `--view=high`). How to build a room
  for it: [docs/vigil/rooms-for-the-flat-camera.md](../../../docs/vigil/rooms-for-the-flat-camera.md). The choir has depth around the
  fighting floor (`ChoirDepth.cs`): apse, aisle, valley and the shapes in front are only for show and throw no shadow.
- **Mouse on a ghost.** At a low angle the level plane at chest height is not enough (see the numbers below): `Eye.Mouse` takes the ghost
  wherever the view ray passes through its body.
- **Broken stone.** `StoneBreak` (rules) says what a heavy blow bites off; a stump under 0.9 square metres comes down. `StoneSolid` turns it into
  closed solids with the exact boolean of geometry3Sharp: drum minus a ragged column, and the part taken out cut into convex cells. At no
  height is the column wider than the bite of the rules, so the stump stands where its shadow says. The flying pieces are only for show;
  what hits a ghost is decided by the flat pieces of the rules.
- **Mouse.** Read it with `Stage.MouseAt` on a plane at chest height, not on the floor.
- **Walls** in front of a figure turn into a fine grid (`stone.gdshader`).
- **Cloth.** The hunter's cloak and the ghosts are flat patterns, filled by `QualityMesh2` and moved as cloth over a few spheres.

## Measured on 2026-12-22 (software rendering, no graphics card)

- Shadow: 24 lamp places, 1,066,344 pixels, 0.017 % differ, at most 1.4 cm from the edge in the rules (one pixel is 2.1 cm).
- Strong light (2026-12-23, 3,041,400 pixels): 0.136 % differ, median 1.8 cm, 99 % within 12.3 cm, at most 18.7 cm. A lamp of 0.05 is why the
  edge is soft; a larger one moves it (0.3: median 11 cm). The plain light in the same run: 0.018 %, at most 1.5 cm.
- Bounced light takes 0.4 to 0.8 s to prepare for the choir, too long for a fight. A fallen pillar keeps its old share: at 40 times the
  strength used, the picture differed by 73 of 255 at most, so at the strength used by about 2.
- Camera, whole fights of practice players (2026-12-23, `--headless ... -- --check-views=20`): numbers in the page above. The choir has
  137 000 triangles and 61 draw calls from below, 66 000 and 42 from above. No real graphics card has been measured, and no person's opinion.
- Breaking a pillar (2026-12-23, exported release build without a window, 4 cores): computing the solid pieces takes 0.25 to 0.45 s. It runs
  beside the game from the moment the ghost aims at the stone (1.15 s before the blow), the finished parts are built over the next pictures.
  The picture in which the blow lands takes 7 to 8 ms, the usual one 2.2 ms. The bar set beforehand: at most 8 ms more. The graphics card's
  share has not been measured.
- Most pillars are hit by chance, by a heavy blow at the hunter that is fixed only 0.18 s before it lands (600 practice fights). Eight such
  blows in the exported program: the pieces came 0 to 0.2 s after the blow, mostly 0.13 s. Until then the old stone stays, while its
  shadow has changed already.
- Cleaning up memory held the game for 20 to 30 ms every two seconds. The game now cleans up after every 8 MB: 99 of 100 pictures take less
  than 6 ms. `PublishReadyToRun` spares the first use of most code its compile time.
- Aim at a figure 3 m away: up to 12.9 degrees off with the floor plane, 0 with the chest plane.
- 105,000 triangles in 29 draw calls; two steps of both cloths and redrawing the figures take 3 ms per frame optimised.
- Fight room in a Debug build, as started from the editor: 3.4 ms per step of rules and figures and 2.4 ms per drawing. The time on a real
  graphics card has not been measured.

## Wishes for geometry3Sharp

- A bevel is made from a mitred inset and the ring between. There is no straight skeleton, so a bevel wider than the shape fails, and
  roofs cannot be made.
- A way to give a polygon thickness with bevelled edges, quality triangles on top and sides, and shared edge points. Here top, bevel
  and sides are meshed separately and only meet along straight lines.
- `QualityMesh2` reports which points are on the border only through the edges; a flag per vertex would save a pass.
