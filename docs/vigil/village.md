# The village lane (Vigil, grey)

First outdoor level of Vigil: a night walk through a small village up to the chapel door.
The question of the level: what is safe when every house throws a big shadow?

Status: step 1 (the lane and its three places), the flat-camera correction (low houses, terraced slope, open manor
archway, yard and churchyard objects, cobbled floor, cool moon), PR 65 detailed lane houses (`HouseDetail` +
`HouseView.Add`) and the finished **well** place (steps 1 to 7) are complete. The yard and churchyard furnishings,
the fights, the secret gate and the zip entry wait for review of the pictures.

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

All houses near the lane are built with `HouseBuilder` and `Detail = new HouseDetail(seed, trade)` and drawn through
`HouseView.Add(...)` on visual layer 2 (`VillageSlope.Surroundings`), with varied trades (`Farmer`, `Herbalist`,
`Baker`, `Innkeeper`, `Widow`), `HousePalette.Slate` by default and `HousePalette.Rust` on two roofs (`farm` and
`tall2`). Houses down the slope stay plain.

The camera sees nothing above about 5.2 m, so the houses are low: eaves at 2.5 m (`VillageLayout.Eaves`) and the
ridge at most 4.75 m (`VillageLayout.MaxRidge`), so that whole roofs are in the picture. Only the chapel tower is
taller. Every house obstacle keeps its footprint and is extruded to 6.4 m (`VillageLayout.RuleHeight`), so the shadows
of the rules do not change (`LowHousesKeepTheFootprintsAndShadowsOfTheRules`).

Details left out under low eaves (`WallHeight = 2.5 m`, overhang eaves ≈ 2.25 m, plate ≈ 2.15 m):
- Upper-storey windows and balconies (skipped by `HouseDetailing` when `plate < 3.0 m`).
- Door porch canopy (skipped by `HouseDetailing` when `plate < 2.5 m`; replaced by a hung bracket lantern beside the door).
- `Baker`/`Innkeeper` hanging trade sign at `z = 2.62 m` (guarded with `eaves >= 2.62` in `HouseDetailing.cs` so it does
  not clip into the low roof overhang).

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
  winter garden beds outside the west wall, rain barrel and swinging lane sign at the alley corner, and dark framing
  shapes <= 0.48 m south of the kerb.
- **`VillageLife.cs`**: chimney smoke, swaying sign and lamps, billowing washing, drifting autumn leaves, black village
  cat with glowing eyes that bolts when approached, and 3 perched crows (tree, wall, well roof) that fly up via
  `StartleCrows()`.
- **`YardProps.cs` & `ChurchyardProps.cs`**: manor stone archway bridge + hanging lantern, loaded hay cart, stone
  watering trough with water & spout, stacked log pile with chopping block & axe; cracked tomb with sunken lid,
  leaning crosses, and open grave with earth mound & spade.

## Numbers

Command (`Eye.Low`, 1920 x 1080, software OpenGL Mesa llvmpipe):

```
xvfb-run -a -s "-screen 0 1920x1080x24" "$GODOT" --rendering-driver opengl3 --resolution 1920x1080 \
  --path src/LanternLane.Vigil.Godot res://Village/VillageRoom3D.tscn -- --shot=FILE --place=well [--props=0] [--lantern=mid]
```

| Metric | Step 1 (empty) | Flat-camera check | Step 3 (detailed houses) | Step 4 (finished well) | Limit |
|---|---:|---:|---:|---:|---:|
| Draw calls (well, Eye.Low) | 16 | 74 | 75 | **143** | <= 250 |
| Draw calls (well, `--lantern=mid`) | - | - | - | **147** | <= 250 |
| Frame primitives (well) | 23,666 | 455,595 | 229,271 | **241,768** | <= 500,000 |
| World triangles (whole lane) | 22,216 | 329,135 | 331,958 | **341,986** | <= 500,000 |
| Software frame time (`llvmpipe`) | - | - | 132.8 ms | **133.5 ms** (133.3 ms mid) | reported |
| Floor longest edge / rise | large facets | 0.300 m / 0.019 m | 0.300 m / 0.019 m | **0.300 m / 0.019 m** | <= 0.30 m / <= 2 cm |
| Tests (`VillageLayout` + `House*`) | 9/9 | 12/12 | 165/165 | **165/165** | all pass |

![After step 3: detailed houses, plain slope, red hunter coat](pictures/village-well-step3-houses.png)
![After step 4: finished well, three groups, edges and movement](pictures/village-well-finished.png)
