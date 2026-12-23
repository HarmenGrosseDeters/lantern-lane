# Rooms for the flat camera

Since 2026-12-23 Vigil is seen from lower down. This page is for whoever builds a room. The example is the choir (`Room3D/ChoirDepth.cs`),
the camera is `Room3D/Eye.cs`. Use `Eye.Low`, do not copy its numbers.

## The camera

| | value | what it does |
|---|---|---|
| angle to the fighters | 27 degrees | decides how well shapes on the floor can be read |
| direction it looks | 21 degrees down | the fighters stand in the lower half, the picture reaches the horizon |
| lens | 42 degrees upwards, 69 sideways (16:9) | |
| distance | 10.8 m, height about 5.2 m | |

North is up in the picture. The camera never turns. At the fighters the picture is about 14 m wide.

## What to build where

- **Fighting floor:** flat, exactly the outline of the rules. Things on it lie flat (up to 2 cm above the slabs). Anything higher stands within
  0.3 m of a wall or pillar, where nobody walks.
- **North, the far wall:** the most important area, it fills the upper third. The picture ends at about 5.2 m, so build at least 6.4 m high or
  close it with a roof beam; a wall of 3.7 m leaves a black strip. Put steps, an altar, windows or a gallery behind the outline of the rules.
- **East and west:** walls as high as in the north, or arches. Behind an opening there must always be something: a lower floor, a stair, the painted
  distance (`distance.gdshader`). The camera looks down, so floors that lie 1 to 2 m lower show well and balconies above 5 m do not show at all.
- **Pillars:** up and out of the picture, or they look like stumps. The lower 2.24 m are what the rules know and what breaks. `ChoirPlace.Shafts.cs`
  sets the rest on it: a shaft of 74 percent of the width, a capital from 3.62 to 3.98 m and the start of an arch to each side. Every room built with
  `ChoirPlace` gets this for its brittle pillars. A shaft turns into a grid as a whole when it hides a fighter, the ground between two of them or the
  place of a blow (`Sight.Hides`). When the pillar falls, the shaft comes down in single stones that are gone after 2 s, and the foot sinks to
  rubble of at most 0.24 m, because the fighters walk over it. A pillar of 3.4 m with a free top was tried and looked like a chess piece.
- **South:** a rail of at most 0.5 m. A wall there would cover the fight.
- **Right in front of the camera:** dark shapes only at the left and right edge and in the upper fifth, about 4.5 m from the camera. They
  follow it for 88 percent of the way (`Seen`), so that they stay at the edge.
- **Whatever can stand between camera and fighter** uses the `stone` shader with `cutaway`: it opens as a grid around each figure. Pass
  the figures every picture, as `DuelRoom3D` does. At most four.

## Light

- Lamps outside the fighting floor are weak and short, 3 to 5 m. A candle that lights up a shadow on the floor would lie to the player: only
  the lantern decides what is dark. Candles on the floor glow without giving light.
- Show pieces throw no shadow. Only the polygons of the rules do (`StoneMason.ShadowCaster`).
- Glass in a far wall needs a flatter moon, or its colours do not reach the floor.
- Colours that shine by themselves (`unshaded`) are much brighter in the strong light look. Give them a weight, about 0.4.

## Mouse

Read the mouse with `Eye.Mouse`, never with a level plane alone. Pointing at head or feet of a ghost is off by 32 degrees on a plane at this
angle, by under 5 with `Eye.Mouse` (middle of the choir fights; one in twenty up to 10).

## Limits to keep

Measured with `--headless res://Room3D/DuelRoom3D.tscn -- --check-views=15` over whole fights. Do the same for your room.

| | choir, flat | choir, from above | keep to |
|---|---|---|---|
| hunter outside the picture | 0 % | 0 % | 0 % |
| boss outside the picture | 0 % | 1.5 to 1.8 % | 1 % |
| any ghost winding up outside the picture | 0.1 to 0.2 % | 0.1 to 0.2 % | 0.5 % |
| hunter behind stone (seen through the grid) | 0 to 7.7 %, once 5.4 s on end | 0 to 2.0 % | 8 % |
| hunter behind a shaft that has opened | 0 to 14.5 % | no shafts | 20 % |

Rooms that are about hiding or cutting stone may be over the last two lines: rooms 1, 4 and 5 are (up to 45 and 63 %).
A lurker is outside the picture 8 to 25 % of the time in both views; its attack line reaches into the picture.

The choir costs 150 000 triangles and 71 draw calls. Stay under 200 000 and 100 until a real graphics card has been measured.

Not known yet: how it feels to a person over a longer time.

## The furnished Library (showcase)

The Library shows what a finished room looks like; the other five rooms stay grey until the fights have been played.
The code is in `src/LanternLane.Vigil.Godot/Villa/Library/`: `Plan/` is a plan without the engine (every piece with its footprint and
height), `LibraryFurnishing.cs` turns the plan into one mesh per material and moves what moves. Flags of `VillaRoom3D`:
`--furnish=0|1` (0 is the old style sample), `--fighters=0|1` (0 hides the hunter, ghosts and their effects, the lanterns stay),
`--hud=0|1`.

Rules the plan keeps, each checked by `LibraryFurnishingTests`:

- Anything higher than 2 cm stands within 0.3 m of an obstacle of the rules (or of the outer wall), or outside the walkable floor.
  Pieces above 2.4 m (gallery, beams, cornice, upper shelves) hang free and are not tested. Pieces bound to a cuttable pillar
  (the spiral stair, one book pile) count the pillar as their obstacle and vanish with it.
- Pillars and the east door frame reach 4.9 m or more in the cut-away layer. The south doorway has only stubs up to 0.5 m: the
  camera looks in from there (see "South" above).
- Three to four weak lamps (the fire counts as one), moonlight as the main direction, and no light that bends the rules.
- The `--check-views` numbers do not change: the dressing is not part of the rule geometry.

Pictures of one fight moment, same seed and same step: `pictures/library-{before,after}-{with,without}-fighters.png`
(`--shot=FILE --room=Library --hud=0 --furnish=0|1 --fighters=0|1`, 1920 x 1080, `Eye.Low`).
