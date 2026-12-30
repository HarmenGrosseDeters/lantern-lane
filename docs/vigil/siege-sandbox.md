# Castle Siege Vertical Slice (`Belagerung.bat` / `--siege`)

A playable 3D **Build → Defend → Repair** siege vertical slice across 3 escalating waves (plus `[F] Freies Spiel` unlimited sandbox mode) combining **Stronghold**-style castle defense, **Timberborn**-style water/dam engineering, real **`geometry3Sharp` boolean wall breaches**, and autonomous **Kampfstab friendly-fire defenders** (`[4] Stabwächter`).

## Launch and Controls

Run `Belagerung.bat` from the Windows release folder (or pass `-- --siege` to `LanternLaneVigil.exe`).

| Input | Action |
|---|---|
| `1` + left click | Fire the defensive Keep catapult (splash damage against raiders, sappers, rams, enemy catapults, dam, or walls) |
| `2` + drag | Dig terrain / open the dam saddle or moat channel |
| `Shift` + `2` + drag | Raise earth to build or patch a dam |
| `3` + left click | Place a stone block (plug breaches or dam water flow; costs `9 m³` stone in wave mode) |
| `4` + left click | Deploy a new autonomous Staff Defender (`15 m³` stone, up to `6`) or rally alive defenders to that breach |
| `B` | Breach the northern reservoir dam saddle (unleashes a flood wave across the valley) |
| `Space` | Start next wave during Build phase / fire catapult during battle |
| `F` | Toggle Free Sandbox mode (unlimited stone & earthwork, no waves) |
| `N` / `R` | Generate a new seeded valley / reset current valley |
| `WASD` / Arrows, right-drag or `Q`/`E`, wheel | Pan, rotate, zoom camera |
| `H` / `Esc` / `F11` | Toggle stats bar / help & pause / fullscreen |

CLI flags supported by `SiegeScene.tscn`: `--siege`, `--seed=N`, `--demo`, `--at=N[,M,...]`, `--shot=file.png`, `--smoke=file.txt`.

## Architecture

### Pure-C# Core (`src/LanternLane.Vigil.Core/Siege/`)
- **`SiegeTerrain.cs`**: `65×65` layered heightfield (`BaseGround`, `Ground`, `Rubble`) generating deterministic seeded valleys with flanking ridges, northern reservoir basin, earthen dam saddle, winding river, castle plateau, dry moat, raised dry catapult spur, and shared `RoadCenterX(y)` caravan road curve. Uses `gs.TerrainGridTin` and `gs.TerrainBasins` (`UpAxis = TerrainUpAxis.Z`).
- **`SiegeWater.cs`**: `64×64` 2D virtual-pipe shallow-water flow (2 substeps, proportional outflow clamp for non-negative finite depths).
- **`SiegeWall.cs`**: 25 closed manifold `DMesh3` masonry blocks (staggered curtain wall + twin flanking towers). Async off-thread impacts use `ExactMeshBoolean` (`Difference` + `Intersection`, `TrackFaceProvenance`), optional `Reducer` capping, `MeshConnectedComponents`, Voronoi half-space clipping + `ConvexHull3` rubble shatter, `MeshMeasurements.VolumeArea`, and structural support BFS (`>= 45%` underside XY overlap or grounded).
- **`SiegeNavGrid.cs`**: `64×64` navigation and Dijkstra flow-field grid derived directly from exact `DMesh3` wall triangles intersecting the pedestrian corridor `[ground + 0.30, ground + 1.80]`. Cutting a real boolean hole or collapsing a lower block immediately opens walkable breach cells to the Keep.
- **`SiegeUnits.cs`**: 3-wave `SiegeWaveDirector` managing Keep HP (`100`), Stone/Earth budgets (`140 / 90 m³`, `+85 m³` per cleared wave), Raiders (route through breaches, swept and drowned by floodwater), Sappers (dig drainage channels along wet moat banks), Battering Rams (punch real boolean holes in the curtain wall), Enemy Catapults (positioned on dry flanking spurs with aiming trajectory telegraphs), 8 wall-bound Castle Archers (go offline when their supporting wall/tower block collapses), and **autonomous Kampfstab Staff Defenders** (`SiegeStaffDefender`: 3 start in the courtyard, up to 6 max; parry incoming attacks to build 0..3 golden charges, launch raiders in 3D ballistic arcs toward enemy clusters for domino friendly-fire bowling chains or into the flooded moat!).
- **`SiegeSimulation.cs`**: Coordinates terrain, water, wall, navigation, wave director, Keep bastion catapult, splash damage, defender deployment/rally, and budgets.

### Godot 3D Scene (`src/LanternLane.Vigil.Godot/Siege/`)
- `SiegeScene.tscn`, `SiegeRoom.cs`, `SiegeMeshBuilder.cs` (crack-free indexed shared-corner water mesh + terrain palette with dirt road and rocky cliffs), `SiegeEnvironmentBuilder.cs` (seamless outer alpine mountain skirt, medieval Keep + courtyard + flickering braziers + palisade wings, dynamic tower roof caps, `MultiMeshInstance3D` pine forest kept clear of water, granite boulders), `SiegeUnitRenderer.cs` (raiders, sappers with pickaxes, wheeled battering ram, enemy catapults with aim arcs, archers, arrows, splash rings, HP bars, Staff Defenders with spinning brass staffs/charge orbs/parry flash rings, and tumbling launched enemies), `SiegeAudio.cs` (CC0 `.wav` SFX pool including parry, launch, and friendly-fire impact), `SiegeRubble.cs`, `SiegeHud.cs`.
- Shaders under `Shaders/`: `siege_terrain.gdshader`, `siege_water.gdshader`, `siege_stone.gdshader`.
- Routing: `DuelRoom3D.cs` dispatches `--siege` to `res://Siege/SiegeScene.tscn`.

## Verification Summary

- **Core unit tests** (`tests/LanternLane.Vigil.Core.Tests/SiegeSandboxTests.cs`): **11/11 passed** (`7 s`) — includes deterministic valley + `TerrainBasins`, moat flooding, boolean volume conservation + convex rubble, lower-wall collapse, rubble/block damming, bounded triangle counts, boolean breach opening walkable path to Keep, dam flood sweeping & drowning raiders, sapper bank digging, wave progression with Keep damage & repair stone reward, and autonomous Staff Defender parry/launch friendly-fire bowling.
- **Headless dispatch smoke** (`DuelRoom3D.tscn -- --siege --smoke=...`): `SMOKE_OK siege seed=7 basins=12 hits=3 breachVol=31.97 collapsed=2 moatWater=50.8 drowned=7 ffHits=0 ffKills=0 keepHp=100 maxBoolMs=734`.
- **OpenGL3 action capture** (`--demo --seed=7 --at=45,150,245,340`): 0 shader or script errors; `step 150` shows Staff Defenders bowling raiders through the freshly cut boolean breach (`launches=1, ffHits=18, ffKills=10, breached=9.4 m³, keepHp=100%`), `step 245` shows the dam flood wave rushing into the moat (`9.5 m³`) with an enemy boulder in flight, and `step 340` shows the flooded moat (`35.7 m³`), second breach (`15.6 m³`), and damaged enemy catapult.
