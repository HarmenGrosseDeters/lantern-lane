# 512×512 m 360° Concentric Citadel Siege (`Belagerung.bat` / `--siege`)

A playable **512×512 m** Attack-on-Titan–style **360° concentric triple-ring citadel siege** (**Build → Defend → Repair → Counter-Attack**) across **5 escalating multi-flank waves**, combining real **`geometry3Sharp` boolean wall breaches**, **5 capturable & recapturable districts**, **tactical flank-switching AI**, **3 towering Boss archetypes**, **4 corner Citadel Trebuchets**, **dual mountain reservoir dams**, a **live 360° tactical minimap radar**, and up to **24 autonomous Kampfstab friendly-fire defenders**.

## Launch and Controls

Run `Belagerung.bat` from the Windows release folder (or pass `-- --siege` to `LanternLaneVigil.exe`).

| Input | Action |
|---|---|
| `1` + left click | Fire the 4-corner Citadel Trebuchets (auto-selects the bastion facing your target flank) |
| `2` + drag | Dig terrain / open a dam rim or drainage channel |
| `Shift` + `2` + drag | Raise earth to build or patch a dam |
| `3` + left click | Place an oriented masonry block (`14 m³` stone) |
| `4` + left click | Deploy/rally autonomous Staff Defenders (`15 m³`, up to `24`) |
| `5` | Launch Counter-Attack (`35 m³` stone): spawns 4 fresh Staff Defenders and rallies all alive defenders to recapture a fallen district |
| `B` / `G` | Breach NW High Dam / SE High Dam (carves sloping spillways straight into the circular moat) |
| `F1`–`F5` | Camera presets: Full 512 m Overview / North / East / South / West wards |
| `Space` | Start next wave (Build) / fire Trebuchet (Active) |
| `F` / `N` / `R` | Free Sandbox toggle / new seeded valley / reset |
| `WASD` / Arrows, right-drag or `Q`/`E`, wheel | Pan, rotate, zoom (`42..420 m`) |
| `H` / `Esc` / `F11` | Toggle HUD bar / help & pause / fullscreen |

CLI flags: `--siege`, `--seed=N`, `--demo`, `--at=N[,M,...]`, `--shot=file.png`, `--smoke=file.txt`.

## Architecture

### Pure-C# Core (`src/LanternLane.Vigil.Core/Siege/`)
- **`SiegeTerrain.cs`**: `129×129` (`512×512 m`, `CellSize=4.0 m`) concentric heightfield with **Wall Maria (`R=112 m`, `z=3 m`)**, **Wall Rose (`R=66 m`, `z=11 m`)**, **Wall Sina (`R=32 m`, `z=21 m`)**, circular dry moat (`R=121..141 m`), 4 cardinal switchback ramps & land bridges, 4 siege camps (`R=192 m`), dual opposite reservoirs (NW `z=22.5 m`, SE `z=20.8 m`), snow-rimmed alpine basin, and `TerrainGridTin` + `TerrainBasins` (`UpAxis = Z`).
- **`SiegeWater.cs`**: `128×128` 2D virtual-pipe shallow-water simulation (`PipeArea=16.0`, `Damping=0.992`) with headwater springs feeding both mountain lakes and perimeter drainage.
- **`SiegeWall.cs`**: 64 closed manifold oriented `DMesh3` blocks across 3 concentric rings (16/12/8-sided + 16 watchtowers), all tagged with `FlankDir`. Cardinal gate segments split into 2 vertical courses for boolean breaches and tier-scoped collapse BFS.
- **`SiegeNavGrid.cs`**: `128×128` navigation and Dijkstra flow-field grid targeting `(0,0)` using 2-slice 2D distance + `+X` ray-parity fill across arbitrarily rotated ring triangles, exposing `HasBreachOnFlank(tier, flank)`.
- **`SiegeUnits.cs`**: 5-wave `SiegeWaveDirector` attacking across 2 → 3 → 4 cardinal flanks simultaneously:
  - **5 capturable/recapturable districts:** `I Nord-Bezirk`, `II Ost-Bezirk`, `III Süd-Bezirk`, `IV West-Bezirk`, `V Zitadelle`.
  - **Tactical AI:** live flank scoring steers reinforcements away from flooded/heavily defended flanks; raiders hold inside uncaptured outer wards to unlock forward spawns and pivot to exploit open boolean breaches.
  - **3 Boss archetypes:** `Ramm-Koloss` (`1,600 HP`, `5.8 m` craters), `Belagerungs-Kriegsherr` (`1,400 HP`, `28 m` speed aura & summons, launch-resistant above 50% HP), and `Titan-Erschütterer` (`2,800 HP`, `22 m` giant, `7.2 m` craters, shallow-water resistant).
  - **Deduplicated friendly-fire bowling (`LastFfHitId`):** prevents flying raiders from multi-hitting the same Boss every physics tick.
- **`SiegeSimulation.cs`**: Coordinates 4 corner Citadel Trebuchets (`NextTrebuchetOrigin(toward)`), dual sloping dam-rim spillways (`BreachDam`, `BreachMiddleDam`), navigation, and budgets.

### Godot 3D Scene (`src/LanternLane.Vigil.Godot/Siege/`)
- `SiegeRoom.cs`, `SiegeEnvironmentBuilder.cs` (alpine ring to `±640 m`, High Keep + 4 Trebuchet bastions, ~90 `MultiMeshInstance3D` ring town houses, 5 animated capture flags, ~280 scaled pines & ~160 boulders), `SiegeUnitRenderer.cs` (`160`-raider batches + articulated `Ramm-Koloss` / `Kriegsherr` / `Titan-Erschütterer` Boss rigs), `SiegeHud.cs` (5-district strip, crimson Boss HP bar, live **360° Tactical Minimap Radar**), `SiegeMeshBuilder.cs`, `SiegeRubble.cs`, `SiegeAudio.cs`.

## Verification Summary
- **`SiegeSandboxTests`:** **10/10 passed** (512 m determinism + `TerrainBasins`, dry moat + dual dam breach flood, East flank 360° boolean volume conservation, lower-wall collapse, East breach traversal, tactical flank-pivoting AI, Boss HP/aura/Titan breach, district capture/recapture, Staff FF bowling, 5-wave 4-flank Boss escalation).
- **Godot builds:** `Debug` and `ExportRelease` **0 errors**.
- **Headless dispatch smoke** (`DuelRoom3D.tscn -- --siege --smoke`): `SMOKE_OK siege seed=7 size=512 basins=66 districts=5 hits=2 breachVol=1161.05 collapsed=0 moatWater=125.4 bossHp=1812 bossKilled=0 keepHp=100 maxBoolMs=729`, exit code 0, zero shader/script/exception errors.
- **OpenGL3 action capture** (`--demo --seed=7 --at=40,120,210,300`): 0 errors; shows all 3 concentric rings, 3 simultaneous Bosses, live minimap radar, `breached=1119.3 m³`, `moat=79.7 m³`, `defenders=16`, `ffHits=64`, `ffKills=24`, and `Ramm-Koloss` surviving cleanly (`326/1600 HP` at step 300).
