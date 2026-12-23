# The village lane (Vigil, grey)

First outdoor level of Vigil: a night walk through a small village up to the chapel door.
The question of the level: what is safe when every house throws a big shadow?

Status: step 1 (the lane and its three places), the flat-camera correction (low houses, terraced slope, open manor
archway, yard and churchyard objects, cobbled floor, cool moon) and the finished **well** place (steps 1 to 7) are
complete. The yard and churchyard furnishings, the fights, the secret gate and the zip entry wait for review of the
finished well.

## Layout

Code: `src/LanternLane.Vigil.Core/Village/VillageLayout.cs`; view: `src/LanternLane.Vigil.Godot/Village/`.

| Item | Value | Check |
|------|-------|-------|
| Plot | about 70 x 26 m, floor 824 m2 in one piece (0.34 m2 sliver, < 0.05%) | `VillageLayoutTests` |
| Places | well (west), yard of the U-shaped manor (middle), churchyard (east) | each has a free disc of 3.50 m radius |
| Narrows | 4.60 / 4.61 m between the places, twice | measured at both ends of each |
| Way to the chapel door | 63.4 m on the navigation mesh | 60 to 120 m |
| Height south of the floor | never above 0.5 m | houses stand north, east and west only |
| Openings | 2.37 m alley at the well + 2.90 m open archway through the middle of the manor | `AnAlleyLeavesTheWell...`, `ManorArchwayOpens...` |

Every house block is an obstacle of the rules (`SolidWall`, id `House <name>.<n>`): its shadow is exact and it is a
wall for armoured ghosts. Props (`Well`, `Cart`, `MarketStall`, `DoorBench`, `Haycart`, `Trough`, `Logpile`, `Tomb`,
`Stone A/B/C`, `OpenGrave`) are `SolidPillar`s.

## Houses

All houses are built with `HouseBuilder` from `HousePlans` (cottage, farmhouse, chapel, split-wing U-shaped manor)
plus one terraced plan of our own (`rowhouse`) that is given to the same builder.

The camera sees nothing above about 5.2 m, so the houses are low: eaves at 2.5 m (`VillageLayout.Eaves`) and the
ridge at most 4.75 m (`VillageLayout.MaxRidge`), so that whole roofs are in the picture. Only the chapel tower is
taller. Every house obstacle keeps its footprint and is extruded to 6.4 m (`VillageLayout.RuleHeight`), so the shadows
of the rules do not change (`LowHousesKeepTheFootprintsAndShadowsOfTheRules`).

Refused plans: none (6 houses, 8 blocks).

## Reusable prop kit (`Village/Props/`)

Everything is built procedurally in code in the cut-stone style, with `MultiMeshInstance3D` for repeated parts
(fallen leaves, spilled apples, garden pickets):

- **`Paving.cs`**: worn cobble rows, curved wheel ruts, north stone gutter, wet puddles, mossy wall verges, slab rings
  around the well, trodden earth. Longest edge 0.300 m, highest point 0.019 m.
- **`PropKit.cs`**: cut-stone, timber, iron, spoked wheels, hooped barrels, woven baskets, candles, lanterns and
  `AddMultiMesh` helper.
- **`WellProp.cs`**: circular worn steps, 3-course stone ring with bevelled coping, compact shingled roof, windlass
  winch with crank and coiled rope, bucket on the rim, offerings, burnt-down candles and the lurker's shadow niche on
  the dark north-east side.
- **`WellGroups.cs`**: three story groups with calm fighting floor between them: abandoned market stall with fallen
  baskets and 36 MultiMesh apples; broken-wheel cart with collapsed wheel, broken spokes and spilled oak barrels;
  farm front door with bench, wooden rocking horse, toy blocks and two animated washing lines.
- **`WellEdges.cs`**: gnarled bare winter tree, wayside stone shrine with votive candle, MultiMesh picket fence and
  winter garden beds outside the west wall, wood stacks, rain barrel, drainpipe and swinging lane sign along the north
  walls (no straight empty wall > 3 m), and dark framing shapes <= 0.48 m south of the kerb.
- **`VillageLife.cs`**: chimney smoke, swaying sign and lamps, billowing washing, drifting autumn leaves, black village
  cat with glowing eyes that bolts when approached, and 3 perched crows (tree, wall, well roof) that fly up via
  `StartleCrows()`.
- **`YardProps.cs` & `ChurchyardProps.cs`**: manor stone archway bridge + hanging lantern, loaded hay cart, stone
  watering trough with water & spout, stacked log pile with chopping block & axe; cracked tomb with sunken lid,
  leaning carved crosses, and open grave with earth mound & spade.

## Numbers

Command (`Eye.Low`, 1920 x 1080, software OpenGL Mesa llvmpipe):

```
xvfb-run -a -s "-screen 0 1920x1080x24" "$GODOT" --rendering-driver opengl3 --resolution 1920x1080 \
  --path src/LanternLane.Vigil.Godot res://Village/VillageRoom3D.tscn -- --shot=FILE --place=well [--lantern=mid]
```

| Metric | Step 1 (empty) | Flat-camera check | Finished well | Limit |
|---|---:|---:|---:|---:|
| Draw calls (well, Eye.Low) | 16 | 74 | 143 | <= 250 |
| Draw calls (well, `--lantern=mid`) | - | - | 147 | <= 250 |
| Frame primitives (well) | 23,666 | 455,595 | 236,476 | <= 500,000 |
| World triangles (whole lane) | 22,216 | 329,135 | 294,681 | <= 500,000 |
| Software frame time (`llvmpipe`) | - | - | 134.2 ms (132.3 ms mid) | reported |
| Floor longest edge / rise | large facets | 0.300 m / 0.019 m | 0.300 m / 0.019 m | <= 0.30 m / <= 2 cm |
| Layout tests (`VillageLayoutTests`) | 9/9 | 12/12 | 15/15 | all pass |

![Finished well from Eye.Low](pictures/village-well-finished.png)
![Finished well with lit lantern in the middle](pictures/village-well-lantern-mid.png)
