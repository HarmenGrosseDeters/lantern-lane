# 3-District Vertical Citadel Siege (`Belagerung.bat` / `--siege`)

A playable **96×96 m**, **~25 m vertical-relief** Attack-on-Titan–style 3-district castle siege (**Build → Defend → Repair → Counter-Attack**) across **5 multi-pulse waves** (plus `[F] Freies Spiel` unlimited sandbox mode), combining real **`geometry3Sharp` boolean wall breaches**, **capturable & recapturable terraced districts**, **dual cliffside waterfall dams**, **Colossal Siege Breakers**, **twin alternating Citadel Trebuchets**, and up to **18 autonomous Kampfstab friendly-fire defenders**.

## Launch and Controls

Run `Belagerung.bat` from the Windows release folder (or pass `-- --siege` to `LanternLaneVigil.exe`).

| Input | Action |
|---|---|
| `1` + left click | Fire the alternating twin Citadel Trebuchets (splash damage against raiders, sappers, rams, Breakers, catapults, dams, or walls) |
| `2` + drag | Dig terrain / open a dam saddle or moat channel |
| `Shift` + `2` + drag | Raise earth to build or patch a dam |
| `3` + left click | Place a stone block (plug breaches or dam water flow; `12 m³` stone) |
| `4` + left click | Deploy a new autonomous Staff Defender (`15 m³` stone, up to `18`) or rally alive defenders |
| `5` | Launch Counter-Attack (`35 m³` stone): spawns 4 fresh Staff Defenders and orders all alive defenders to storm the lowest enemy/contested district |
| `B` | Breach the Northwest High Mountain Reservoir dam (`11.2 m` vertical waterfall into the outer moat) |
| `G` | Open the East Cliffside Sluice Cistern (second waterfall straight across District I) |
| `F1`–`F4` | Camera presets: Overview / I Tal-Bezirk / II Terrassenstadt / III Zitadelle |
| `Space` | Start next wave during Build phase / fire Trebuchet during battle |
| `F` | Toggle Free Sandbox mode (unlimited stone & earthwork, no waves) |
| `N` / `R` | Generate a new seeded valley / reset current valley |
| `WASD` / Arrows, right-drag or `Q`/`E`, wheel | Pan, rotate, zoom camera |
| `H` / `Esc` / `F11` | Toggle HUD bar / help & pause / fullscreen |

CLI flags supported by `SiegeScene.tscn`: `--siege`, `--seed=N`, `--demo`, `--at=N[,M,...]`, `--shot=file.png`, `--smoke=file.txt`.

## Architecture

### Pure-C# Core (`src/LanternLane.Vigil.Core/Siege/`)
- **`SiegeTerrain.cs`**: `81×81` (`96×96 m`, `CellSize=1.20 m`) layered heightfield (`BaseGround`, `Ground`, `Rubble` capped at `3.2 m`) generating 3 ascending terraced districts (**District I `Tal-Bezirk` at `z=2.60 m`**, **District II `Terrassenstadt` at `z=8.40 m`**, **District III `Zitadelle` at `z=15.00 m`**), switchback ramps, dry outer moat (`z=0.35 m`), shallow fordable northern river, **dual elevated reservoirs** (NW High Reservoir `z=13.80 m` and East Cistern `z=12.60 m`), sealed dam ridges, raised dry catapult spurs, and `gs.TerrainGridTin` + `gs.TerrainBasins` (`UpAxis = TerrainUpAxis.Z`).
- **`SiegeWater.cs`**: `80×80` 2D virtual-pipe shallow-water simulation (2 substeps, headwater springs for both reservoirs, proportional outflow clamp for non-negative finite depths).
- **`SiegeWall.cs`**: ~60 closed manifold `DMesh3` masonry blocks across **3 staggered curtain walls + 6 flanking towers** (**Wall Maria `y=+16`**, **Wall Rose `y=-3`**, **Wall Sina `y=-25`**). Off-thread impacts run `ExactMeshBoolean` (`Difference` + `Intersection`, `TrackFaceProvenance`), `Reducer` capping (`480` tris), `MeshConnectedComponents`, Voronoi half-space clipping + `ConvexHull3` rubble shatter, `MeshMeasurements.VolumeArea`, and tier-scoped structural support BFS with corner terrain grounding.
- **`SiegeNavGrid.cs`**: `80×80` navigation and Dijkstra flow-field grid derived from exact `DMesh3` triangles using 3-slice 2D edge proximity + `+X` ray-parity even-odd fill across the pedestrian slab `[ground + 0.35, ground + 2.35]`, so thick intact walls never leave hollow unblocked center cells while boolean breaches unlock immediately.
- **`SiegeUnits.cs`**: 5-wave multi-pulse `SiegeWaveDirector` (up to `52` raiders + `10` sappers + `3` rams + `3` **Colossal Siege Breakers** + `4` catapults in Wave 5, plus mid-wave reinforcements spawning from the north camp or enemy-captured districts). Manages **3 capturable/recapturable `SiegeDistrict` zones** (recapturing grants `+120 m³` stone + 2 fresh Staff Defenders), **18 wall-bound Archers** (6 per tier), **up to 18 autonomous Kampfstab friendly-fire defenders** (starts with 8; parry chains launch raiders into domino bowling & vertical cliff-throw slam shockwaves), and flash-flood drowning (`34/50 HP/s`).
- **`SiegeSimulation.cs`**: Coordinates terrain, water, 3-tier wall, navigation, wave director, dual alternating Citadel Trebuchets, dual dam breaches (`BreachDam`, `BreachMiddleDam`), splash damage, and counter-attack commands.

### Godot 3D Scene (`src/LanternLane.Vigil.Godot/Siege/`)
- `SiegeScene.tscn`, `SiegeRoom.cs` (twin mounted Trebuchets, sequential off-thread `ExactMeshBoolean` queue, `F1`–`F4` presets, demo & smoke runners), `SiegeMeshBuilder.cs` (3-tier vertex-colored terrain + crack-free indexed water mesh), `SiegeEnvironmentBuilder.cs` (outer alpine mountain ring, High Keep + twin Trebuchet bastions, solid-skirt District I/II cobblestone plazas, ~38 `MultiMeshInstance3D` half-timbered town houses, 3 animated capture flagpoles, dynamic tower roofs, ~180 pine trees & ~120 boulders), `SiegeUnitRenderer.cs` (`MultiMeshInstance3D` batches for raiders/sappers, defenders, staffs/orbs, archers, arrows + articulated catapults, rams, and `3.4 m` Colossal Siege Breakers), `SiegeAudio.cs`, `SiegeRubble.cs`, `SiegeHud.cs` (3-district capture strip + dual-dam & counter-attack toolbar).
- Shaders under `Shaders/`: `siege_terrain.gdshader`, `siege_water.gdshader`, `siege_stone.gdshader`.
- Routing: `DuelRoom3D.cs` dispatches `--siege` to `res://Siege/SiegeScene.tscn`.

## Verification Summary

- **Core unit tests** (`tests/LanternLane.Vigil.Core.Tests/SiegeSandboxTests.cs`): **13/13 passed** — covers deterministic valley + `TerrainBasins`, dry moat & dam breach flooding, boolean volume conservation + convex rubble, lower-wall structural collapse, rubble/block damming, bounded triangle counts, thick-wall slice occupancy & breach traversal, flash-flood drowning, sapper drainage digging, wave progression & Keep damage, autonomous Staff Defender parry/friendly-fire bowling, district capture/recapture via counter-attack, and 5-wave swarm + Colossal Breaker escalation.
- **Godot builds**: `Debug` and `ExportRelease` both succeed with **0 errors**.
- **Headless dispatch smoke** (`DuelRoom3D.tscn -- --siege --smoke=...`): `SMOKE_OK siege seed=7 basins=30 districts=3 hits=3 breachVol=150.78 collapsed=3 moatWater=224.4 drowned=4 ffHits=0 ffKills=0 keepHp=100 maxBoolMs=711`, zero shader/script/exception errors.
- **OpenGL3 action capture** (`--demo --seed=7 --at=45,140,240,340`): 0 errors; `step 45` shows all 3 intact vertical walls, walled town houses, NW reservoir, and 30 advancing enemies (`drowned=0`); `step 140` shows Wall Maria breached (`150.8 m³`, `collapsed=3`) while Wall Rose & Wall Sina remain intact; `step 240` shows dual dam breach (`moat=134.6 m³`), 12 Staff Defenders charging into District I, and `ffHits=62, ffKills=19`; `step 340` shows `moat=250.2 m³`, `ffHits=66, ffKills=24`, and `keepHp=100%`.
