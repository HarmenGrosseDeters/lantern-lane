# Castle Siege Sandbox (`Belagerung.bat` / `--siege`)

A focused first-step 3D sandbox testing two core questions before building waves or menus:

1. Does cutting real holes into a castle wall with collapsing masonry and floodable moats feel good?
2. Does exact boolean fracturing stay responsive when computed in the background while projectiles and rubble are in motion?

## Launch and Controls

Run `Belagerung.bat` from the Windows release folder (or pass `-- --siege` to `LanternLaneVigil.exe`).

| Input | Action |
|---|---|
| `1` + left click (or `Space`) | Fire the catapult at the hovered wall block or terrain point |
| `2` + drag | Dig terrain / open the dam saddle or moat channel |
| `Shift` + `2` + drag | Raise earth to build or patch a dam |
| `3` + left click | Place a stone block (plug breaches or dam water flow) |
| `B` | Breach the northern reservoir dam saddle |
| `N` | Generate a new seeded valley (`seed + 1`) |
| `R` | Reset the current valley seed |
| `WASD` / Arrows | Pan camera |
| Right-drag or `Q` / `E` | Rotate camera |
| Mouse wheel | Zoom |
| `H` | Toggle top stats bar |
| `Esc` | Help / pause overlay |
| `F11` | Toggle fullscreen |

CLI flags supported by `SiegeScene.tscn`: `--siege`, `--seed=N`, `--demo`, `--at=N[,M,...]`, `--shot=file.png`, `--smoke=file.txt`.

## What the Simulation Uses

### Core (`src/LanternLane.Vigil.Core/Siege/`)
- **`SiegeTerrain.cs`**: `65×65` heightfield (`64×64` cells, `CellSize = 0.75 m`, separate `BaseGround`, `Ground`, and `Rubble` layers) generating deterministic seeded valleys with flanking ridges, an elevated northern reservoir, an earthen dam saddle, a winding river channel, a raised castle plateau, a pre-dug dry moat separated by an earthen plug, and a dry catapult spur. Runs `gs.TerrainGridTin` and `gs.TerrainBasins` (`UpAxis = TerrainUpAxis.Z`) to detect trapped reservoir basins.
- **`SiegeWater.cs`**: 2D virtual-pipe shallow-water solver (`64×64`, 2 substeps per step) with proportional outflow clamping so depths stay finite and non-negative. Seeds the elevated reservoir and shallow river while leaving the moat dry until breached or dug open.
- **`SiegeWall.cs`**: Modular closed manifold `DMesh3` masonry wall (`25` initial blocks: staggered 6-bay × 3-course curtain wall + twin 3-course flanking towers). Impact cuts run on a thread-safe snapshot using:
  - `ExactMeshBoolean` (`Difference` and `Intersection` with `TrackFaceProvenance = true`) separating weathered stone (`Group 0`) from freshly fractured limestone (`Group 1`).
  - `Reducer` pass when a damaged block exceeds 850 triangles (target 600 triangles, keeping groups, accepted only if closed).
  - `MeshConnectedComponents` to detach severed fragments.
  - Voronoi half-space clipping with `ConvexHull3` to shatter ejected volume into convex rubble pieces.
  - `MeshMeasurements.VolumeArea` to track exact removed stone volume.
  - Structural support BFS requiring accumulated underside XY overlap of at least `45%` of a block's footprint (or resting on ground) so unsupported upper courses collapse.
- **`SiegeSimulation.cs`**: Coordinates terrain, water, wall, catapult ballistic arcs, terrain craters, dam breaching, moat connection, and block placement.

### Godot 3D Scene (`src/LanternLane.Vigil.Godot/Siege/`)
- `SiegeScene.tscn`, `SiegeRoom.cs`, `SiegeMeshBuilder.cs`, `SiegeRubble.cs`, `SiegeHud.cs`.
- Shaders under `Shaders/`: `siege_terrain.gdshader` (vertex-colored matte terrain with triplanar grain and wetness), `siege_water.gdshader` (depth-tinted translucent water with flow-driven foam and glint), and `siege_stone.gdshader` (weathered ashlar courses vs. pale fractured interior limestone by face group).
- Routing: `DuelRoom3D.cs` dispatches `--siege` to `res://Siege/SiegeScene.tscn`.

## Verification Summary

- **Core tests** (`tests/LanternLane.Vigil.Core.Tests/SiegeSandboxTests.cs`): 6/6 passed:
  - Deterministic seeded valley and `TerrainBasins` reservoir detection (`12` basins, `1330` TIN triangles).
  - Digging a channel floods the dry moat cleanly (`0.00 -> 49.5 m3`) with finite non-negative depths.
  - Exact boolean catapult impact preserves volume (`244.355` before, `240.757` after, `3.572` rubble, `0.0265 m3` diff, `11` closed convex pieces with fresh `Group 1` tagging).
  - Lower-wall hit collapses unsupported upper course (`25 -> 23` blocks, `1` collapsed, `27.90 m3` breached).
  - Rubble mound and placed block physically dam water flow (`36.1 m3` open vs. `16.7 m3` blocked).
  - Repeated hits keep triangle count bounded (`212 / 284 / 470` tris, all closed).
- **Headless smoke** (`--smoke` via `DuelRoom3D.tscn -- --siege`): `SMOKE_OK siege seed=7 basins=12 hits=3 breachVol=31.97 collapsed=2 moatWater=50.4 maxBoolMs=761`.
- **OpenGL3 demo capture** (`--demo --seed=7 --at=20,105,175,240`): 0 shader or script errors; `step 20` dry moat (`0.0 m3`), `step 105` dam breached (`3.1 m3`), `step 175` boolean crater + flying rubble (`23.4 m3` moat, `15.3 m3` breached, `342 ms`), `step 240` full breach + collapsed upper course + flooded moat (`40.2 m3` moat, `28.6 m3` breached, `1` collapsed, `452 ms`).
