# The village lane (Vigil, grey)

First outdoor level of Vigil: a night walk through a small village up to the chapel door.
The question of the level: what is safe when every house throws a big shadow?

Status: step 1 (the lane and its three places) plus the correction for the flat camera (low houses, the slope, the
floor, the light). The well's props come next; the yard and the churchyard wait. The fights, the secret gate and the
zip entry follow after review of the pictures.

## Layout

Code: `src/LanternLane.Vigil.Core/Village/VillageLayout.cs`; view: `src/LanternLane.Vigil.Godot/Village/`.

| Item | Value | Check |
|------|-------|-------|
| Plot | about 70 x 26 m, floor 830 m2 in one piece | `VillageLayoutTests` |
| Places | well (west), yard of the U-shaped manor (middle), churchyard (east) | each has a free disc of 3.5 m radius |
| Narrows | 4.6 m between the places, twice | measured at both ends of each |
| Way to the chapel door | 65 m on the navigation mesh | 60 to 120 m |
| Height south of the floor | never above 0.5 m | houses stand north, east and west only |
| Alley | 2.4 m wide between the farm and the low cottage at the well, then stairs down the slope | `AnAlleyLeavesTheWellBetweenTwoHousesAndGoesDownTheSlope` |

Every house block is an obstacle of the rules (`SolidWall`, id `House <name>.<n>`): its shadow is exact and it is a
wall for armoured ghosts. Props (well, carts, crates, gravestones) are `SolidPillar`s.

## Houses

All houses are built with `HouseBuilder` from `HousePlans` (cottage, farmhouse, chapel, manor scaled to a U-shaped
yard) plus one terraced plan of our own (`rowhouse`) that is given to the same builder.

The camera sees nothing above about 5.2 m, so the houses are low: eaves at 2.5 m (`VillageLayout.Eaves`) and the
ridge at most 4.75 m (`VillageLayout.MaxRidge`), so that whole roofs are in the picture. Only the chapel tower is
taller. The look is lowered, the rules are not: every house obstacle keeps its footprint and is extruded to 6.4 m
(`VillageLayout.RuleHeight`), so the shadows of the rules did not change
(`LowHousesKeepTheFootprintsAndShadowsOfTheRules`).

Refused plans: none (6 houses, 7 blocks). If a plan is refused, the layout lists it in `VillageLayout.Refusals`
(house, block, roof used, reason, outline, wall height, slope, gables) and the builder's fallback roof is used; the
view prints each one as `village: refused plan ...`.

## Around the lane

- **Slope** (`VillageSlope.cs`): behind the lane the ground drops in terraces to -2.6 m, -5.0 m and the valley at
  -7.8 m, with coursed retaining walls, lower houses (lit windows, chimney smoke), a stream with two footbridges, yews
  and mist. Seen through the gaps instead of a sky.
- **Edges**: the lane ends in a low wall (0.95 m) with piers and an iron railing, not in high blank walls.
- **Floor** (`Props/Paving.cs`): cobbles in worn rows, slab rings around the well, trodden earth where stones are
  missing. No facet is longer than 0.30 m and nothing rises more than 2 cm.
- **Light**: the floor is lit only by the lantern (render layer 1); the surroundings (layer 2) get a cool blue moon
  from one side and weak warm lamps, and cast no shadows on the floor, so its darkness stays the one of the rules.

## Pictures

Real camera (`Eye.Low`, 1920 x 1080):

```
xvfb-run -a -s "-screen 0 1920x1080x24" "$GODOT" --rendering-driver opengl3 --resolution 1920x1080 \
  --path src/LanternLane.Vigil.Godot res://Village/VillageRoom3D.tscn -- --shot=FILE --place=well|yard|churchyard
```

At the well the scene prints:

```
village floor: 11772 cobbles, 207 slabs, 177792 triangles in 9 strips, longest edge 0.300 m, highest 0.019 m
village shot: 74 draw calls, 455595 primitives, world 329135 triangles
```

Before the correction it printed `village shot: 16 draw calls, 23666 primitives, world 22216 triangles`.

![The well with the low houses, the slope and the light, before props](pictures/village-well-check.png)
