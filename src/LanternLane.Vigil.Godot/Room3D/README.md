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

After `--`: `--room=1` to `9` chooses the room, `--demo=pupil` plays the small ones, `--demo=adapting`, `salter`, `glare`, `lantern`, `sneak` or `newcomer` (only does what the lessons have shown) lets a practice player fight, `--show=cut`, `shadow`, `salt`, `glare`, `throw`, `throw-wall` or `throw-glare` plays one idea, `--seed=N`,
`--shot=file.png --at=N` makes a picture after N steps, `--log` prints events and times.

| File | What it shows |
|---|---|
| `ChoirPlace` | floor, walls, windows, the door of a small room; pillars and rubble, rebuilt from the polygon of the rules after each cut |
| `ChoirPlace.Shafts`, `Sight` (core) | the shafts, capitals and arch starts on the pillars for the flat camera, when they open for the view, and how they come down |
| `ThrownStones` | the blocks of a broken pillar: they lie about, hang over his head with a rim of cold light, fly and shatter |
| `StoneStock`, `StoneSolid` | what a heavy blow makes of a pillar, as closed solids, prepared for every place it can land |
| `BlowMarks` | the last 20 heavy blows: slabs sink and lean by up to 7 cm, never upwards, and cracks run out; only for show |
| `Hunter3D.Moves` | the hunter's poses for each state |
| `HunterBody`, `SkinnedFigure`, `Skinning` | the hunter as one body on 29 bones: rounded shapes meshed and reduced with geometry3Sharp, bone weights from heat on the mesh |
| `HunterMotion`, `HunterMoves`, `Motion/` | how the hunter moves: keys over the rules' time (`Track`), feet that stay where they are put (`Gait`). No Godot types, tested in `HunterMotionTests` |
| `HunterPaint`, `hunter.gdshader` | the drawing in `Characters/hunter/turnaround.png` laid on the body at rest; without it, plain painted skins |
| `Warden3D`, `Lurker3D` | the two ghosts; each point of the plate lies straight above its point in the rules |
| `WardenPlate`, `iron.gdshader` | the bell of the verger: panels, bands, rivets, hem and dents over the polygon of the rules, rebuilt aside after each cut. Its marks go by the place on the piece, so no texture and no unwrapping is needed and a cut does not shift them |
| `DuelMenu` | the pause, rooms, keys, picture |
| `DuelEffects` | shadow edges, stroke, swept areas, salt, seal |
| `DuelSounds` | recordings from `Sounds` ([sources](Sounds/SOUNDS.md), all CC0) with computed layers under them; loudness, pitch and delay of each layer stand in one table |
| `DuelAmbience` | wind, an organ that darkens while a ghost is near, a heartbeat when the light is low |

Ghosts and rooms still to be built: [`docs/vigil/design-sheets.md`](../../../docs/vigil/design-sheets.md).

## The exact duel (a trial)

`res://Room3D/ExactDuel3D.tscn` (or `-- --exact` from the fight room): a slow duel seen from the side, where a blow counts where the blade
meets the body. Rules in `LanternLane.Vigil.Core/Exact`: `Body` (17 rigid parts per fighter), `ExactHits` (a rounded line around each
part first, then geometry3Sharp's `MeshSweepCollision` of the blade against that part), `Moves`, `ExactDuel`, `DuelMind` (the opponent
and the practice players of `ExactDuelTests`). The display only draws what the rules say. `-- --demo` lets the rules play both, `--seed=N`,
`--shot=file.png --at=N`; H shows the shapes that count.

It starts with lessons (`DuelSchool`): the shadow shows one kind of blow at a time, longer, and nobody falls; three met in a
row bring the next. Then a slower first fight with all four, then the shadow as it is (`--stage=0..5`, Tab skips the lessons).
A guard of the right height (`Moves.Answers`), raised before the blow leaves its wind-up, always stops it; the drawn blade is
turned onto the striker's. A hit says what was missing.

Space jumps, Shift rolls (towards A/D). Nothing protects in them: a blow misses only where the body is not. A miss by less than
14 cm makes the next blow twice as fast. In the game the player counts a little slimmer than drawn, the shadow a little fuller,
and a press up to 0.22 s too early still counts.

The blade is a hunting sabre (`BladeShape.Sabre`; what is hit and what is drawn follow the same curve, `SabreDraw`). E takes
the lantern's light on its edge for three blows. Where a blade went in, a line stays on the body and fades over 20 s (`Cut`):
light on the shadow, shadow on the hunter. They are looks only.

Open ideas, not built: a second cut across a glowing one taking more (tried: it did not change which blows are wise to choose),
a shadow wound dimming the lantern until it fades, other blade shapes.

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

## A figure from a drawing

1. One folder per figure: `Characters/NAME/turnaround.png`, front, left side and back beside each other, standing in an A-pose with empty
   hands on a plain ground, all equally tall.
2. Its shapes and bones in code, like `HunterBody`. This part is made by hand for each figure.
3. Compare the outlines: `-- --dump-figure=/tmp/f.obj --shot=/tmp/x.png`, then `tools/vigil/outline_fit.py /tmp/f.obj
   Characters/NAME/turnaround.png overlay.png`, and change the shapes until they match (the hunter: 1.5 to 2 cm apart on average).
4. Store the finished figure, so the game does not build it at the start: `godot --headless --path src/LanternLane.Vigil.Godot
   -- --bake-figure=$PWD/src/LanternLane.Vigil.Godot/Characters/NAME/figure.bin`. Do this after every change to its shapes or bones;
   `HunterFigureTests` fails when the stored figure and the code differ.

## A figure that moves

`Track` and `Gait` know nothing of the hunter, so the next figure uses them with its own keys. A move is a list of keys over the
time the rules count; while a blow lands the blade is pinned to where the rules have it (`HunterMoves.Aimed`). Walking and running are
made by hand. For motion capture, [100STYLE](https://www.ianxmason.com/100style/) (CC BY 4.0, needs a credit) has walk, run and idle.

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
- **Cloth.** The ghosts are flat patterns, filled by `QualityMesh2` and moved as cloth over a few spheres.

## Measured on 2026-12-22 (software rendering, no graphics card)

- Shadow: 24 lamp places, 1,066,344 pixels, 0.017 % differ, at most 1.4 cm from the edge in the rules (one pixel is 2.1 cm).
- Strong light (2026-12-23, 3,041,400 pixels): 0.136 % differ, median 1.8 cm, 99 % within 12.3 cm, at most 18.7 cm. A lamp of 0.05 is why the
  edge is soft; a larger one moves it (0.3: median 11 cm). The plain light in the same run: 0.018 %, at most 1.5 cm.
- Bounced light takes 0.4 to 0.8 s to prepare for the choir, too long for a fight. A fallen pillar keeps its old share: at 40 times the
  strength used, the picture differed by 73 of 255 at most, so at the strength used by about 2.
- Camera, whole fights of practice players (2026-12-23, `--headless ... -- --check-views=20`): numbers in the page above. The choir has
  150 000 triangles and 71 draw calls from below, 66 000 and 42 from above. No real graphics card has been measured, and no person's opinion.
- Breaking a pillar (2026-12-23, exported release build without a window, 4 cores, real time): the pieces come with the blow, 0 ms late in
  all chance hits of five fights; computed only when the ghost aimed they were up to 0.96 s late. `StoneStock` works out all 32 ways a pillar can break in
  about 11 s on one quiet thread when the first room opens. Bar set beforehand: at most 8 ms more in any picture than usual (2.2 to 2.6 ms).
  Once the stock is full the pictures of a bite took 5.5 to 8.1 ms. While it fills, 99 of 100 pictures stay under 11 ms, and those of a
  break took 8.5 to 13.2 ms, so the bar is missed there by up to 3 ms. The graphics card's share has not been measured.
- The libraries must be built as Release for the export (`LibraryConfiguration` in the project file). Before 2026-12-23 they ran
  unoptimised in every exported build: a usual picture took 3.5 ms instead of 2.5.
- Two mesh formats on one shader (with and without UV) hung Godot 4.8 in Forward+ while the room was built. So the floor, whose UV holds the
  middle of each slab, has a shader of its own: `slabs.gdshader`.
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

## Recorded motion

The hunter walks and runs from one stride each of the 100STYLE recordings (Mason, Starke, Komura, CC BY 4.0;
`../Motions/CREDITS.md`). The way covered plays the stride, a standing foot stays where it was set down, and everything with a
hit moment (cuts, glare, hurt, fall) is still keyed to the rules. `-- --old-walk` shows the walk as it was,
`-- --demo=stroll --close=hunter` walks, stands, sneaks and runs in front of a close camera.

## The drowned water carrier

`DrownedBody.cs` is the body (fields on bones, stored in `Characters/drowned/figure.bin`, remade with `--bake-drowned=`),
`Drowned3D.cs` the poses, the loose hair, the bucket on its rope and the running water. `-- --yard --demo=newcomer --close` films it.
