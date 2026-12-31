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

## Raised floors and stairs

The example is the organ loft beside the choir: rules in `Duel/Loft.cs`, stones in `Room3D/ChoirLoft.cs`, room `DuelRoom.ChoirWithLoft()`,
started with `-- --loft`.

- **In plan the upper floor lies beside the lower one, never above it.** Walking, blows and sight stay flat; only the light and the display know
  the height. Two floors that can be walked on above each other are two rooms.
- **A solid wall divides the two floors**, 1.3 m higher than the upper one, except at the stairs. So no lantern looks over it and each floor keeps
  its own light. No blow and no blade goes through it. Stones he throws fly over it.
- **Light on the stairs:** the upper step throws the shadow. From below the loft is dark, from about half way up it is lit, and from the loft the step
  shades the stairs. `DuelLoftTests` compares this with rays through the real heights.
- **Built and tested:** 1.5 m high, stairs 2.8 m long and 3 m wide, loft 3 x 3.3 m. Keep the slope (28 degrees). One loft in a room so far.
- **Stairs climb to the north**, away from the camera. To the side is not tried. To the south the wall would cover the fight.
- **The camera rises with the hunter.** `Stage.Ground` gives the height of the floor at a place; ask it for everything that stands or lies on the floor.
- **Give a reason to climb.** Standing at the top wins less (varied player 37 of 100 fights, below 78), so nobody goes there for the fight alone.
- **The camera at the stairs is written by hand** (`DuelRoom3D.Middle`): at their foot it still shows the choir, on them it looks straight up and keeps
  whoever comes up from below in the picture. `-- --loft --check-views=12` measures it. The first version hid 4 to 9 % of all blows being wound up;
  now none that can reach the hunter.
- Dropping over the wall and ladders do not exist.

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

Rooms that are about hiding or cutting stone may be over the last two lines: rooms 1, 4 and 5 are (up to 45 and 63 %), and the low crypt (Die Gruft, 10.6 to 15.9 % and 25.6 to 30.5 %, where the hunter hides behind pillars from the bell-ringer's sound).
A lurker is outside the picture 8 to 25 % of the time in both views; its attack line reaches into the picture.

The choir costs 150 000 triangles and 71 draw calls. Stay under 200 000 and 100 until a real graphics card has been measured.

Not known yet: how it feels to a person over a longer time.

## The three graphics settings

`Room3D/Picture.cs` is the one place for them. A room calls `Picture.Apply(this, Picture.Choose(saved))` once it stands, and again when the
player chooses another one. `Gloom.Air()`, `Gloom.Shafts()` and `Gloom.Roll()` follow by themselves. Wrap particles for the mood in
`Picture.Dust(...)`, and what stands in for fog in `Picture.InsteadOfFog(...)`. Never take away shadows of the lantern or markings on the floor.
Look at a new room in all three: `--picture=low`, `medium`, `high`. The shadow's edge is measured with
`res://Room3D/Courtyard3D.tscn -- --shadowcheck --picture=low`.

## Does the room hide the hunter?

`--fixed-fps 60 res://Room3D/DuelRoom3D.tscn -- --check-hunter=40 --hall --demo=pole` looks at the finished picture at every 45th step of whole fights,
with a flat figure in the hunter's place and without their enemies, and counts how much of it is to be seen. `--keep=<folder>` keeps the pictures. It
needs a picture, so not `--headless`, and `--fixed-fps 60`, because what falls does so by the engine's clock.

24 December, first with 45 steps for each picture, 40 looks each: library, crypt, conservatory (two fights), choir, courtyard and the cellar's cut-out wall show
98 to 100 % on average and never less than half. With the dissolving of stone switched off the crypt hides more than half of the hunter in 11 of 40 looks and the hall in
5, so the check notices it. In the hall the review found what that run had missed: a pillar that falls hid the hunter completely for up to a second. Its pieces now open like
a wall. At the game's own pace, over the same fight with two falling pillars: 83 % on average, 45 and 48 % at the two worst looks of 14 (the legs behind the heap).
Not in it: an enemy who stands before the hunter. In the first runs that hid them in 6 of 144 looks.

## Can one see where it goes on?

A player won the first fight in the hall and found no way out, although the door stood open: the quiet camera looked north, the door is in the east. Since then:

- Once a room is won its quiet camera turns to the door that leads on (`EntranceHall.Focus`, `Library.Quiet`), and blue flames burn beside that door, none beside a bolted one.
  `VillaWayTests` checks both the way and that the door is inside the picture. A new room needs a line there.
- Nothing may hang in front of the camera as a frame: two dark piers did, and looked as if the pillars walked along with the hunter.
- A room open to the south needs a wall there for this camera only (`ChoirPlace.South`).
- To look at a room after its fight: `--after=helper`, `kuster`, `shade` or `guard`, with `--demo=round`.
