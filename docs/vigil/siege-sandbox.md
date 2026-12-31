# 512×512 m 360° Concentric Citadel Siege (`Belagerung.bat` / `--siege`)

A playable **512×512 m** Attack-on-Titan–style **360° concentric triple-ring citadel siege** (**Build → Defend → Repair → Counter-Attack**) across **5 escalating multi-flank waves**, combining real **`geometry3Sharp` boolean wall breaches**, **5 capturable & recapturable districts**, **tactical flank-switching AI**, **3 towering Boss archetypes**, **4 corner Citadel Trebuchets**, **dual mountain reservoir dams**, a **live 360° tactical minimap radar**, and up to **24 autonomous Kampfstab friendly-fire defenders**.

## Launch and Controls

Run `Belagerung.bat` from the Windows release folder (or pass `-- --siege` to `LanternLaneVigil.exe`).

| Input | Action |
|---|---|
| `1` + left click | Fire the 4-corner Citadel Trebuchets (auto-selects the bastion facing your target flank) |
| `2` + drag | Dig terrain / open a dam rim or drainage channel |
| `Shift` + `2` + drag | Raise earth to build or patch a dam |
| `3` + left click | Place an oriented masonry block (`20 m³` stone; `14 m³` with `Basaltmauer`) |
| `4` + left click | Deploy/rally Staff Defenders (`50 m³`, up to `24`; finite HP, no free respawn) |
| `5` | Launch Counter-Attack (`150 m³` stone, reduced by `Sturmbanner`, **free 1×/wave** with `Kriegshorn`) |
| `B` / `G` | Breach NW / SE High Dam (or **re-seal** sluice when `II Ost` Waterworks, `Eisenschleusen`, or **Toybox** mode is active) |
| `V` | Toggle exact `Visibility2d` courtyard/breach sightline polygon overlay (world + minimap) |
| `M` | Toggle between **512 m Citadel** and **Kleine Festung (Toybox)** mode |
| `U` | Open **Rat der Zitadelle** 3-card upgrade draft (`1`/`2`/`3` or click) when a level-up or wave-clear draft is queued (Citadel only) |
| `F1`–`F5` | Camera presets: Overview / North / East / South / West wards |
| `F6` | Graphics setting: high / medium / low |
| `Space` | Start next wave (Build) / fire Trebuchet (Active) |
| `F` / `N` / `R` | Free Sandbox toggle (Citadel) / new seeded valley / reset |
| `WASD` / Arrows, right-drag or `Q`/`E`, wheel | Pan, rotate, zoom (`42..420 m`) |
| `H` / `Esc` / `F11` | Toggle HUD bar / help & pause (with `Weiter`, `Neustart`, `Beenden`) / fullscreen |

CLI flags: `--siege`, `--toybox` / `--small`, `--seed=N`, `--demo`, `--at=N[,M,...]`, `--shot=file.png`, `--smoke=file.txt`, `--picture=low|medium|high`, `--without=corners,glow`.

The look is a low warm evening sun with cool shade. High and medium add contact shadows (SSAO) and glow; low has neither. High smooths edges with MSAA 4×, the others with 2×, and low draws a smaller picture. Without the flag the graphics card decides, as in the villa.

## Section 2: Original Geometry-Powered Mechanics & Toybox Mode

- **Architecture as Ammunition (`EvaluateTowerStability`):** Notched watchtowers expose live tipping-direction arrows (`"Kippt → {dir}!"` / `"1 Treffer → {dir}!"`) in world space and on hover. Player-triggered topples award a `+40 m³` stone and `+90 XP` trap bonus.
- **Permanent Battlefield Rubble (`CellRubble` / `RubbleRamp`):** Topples and collapses deposit persistent mounds that turn adjacent wall cells into climbable ramps, slow non-Grappler attackers to `0.55×`, and can be cleared with `[2]` Dig for `0.35×` stone salvage.
- **Walls as Dams (`SiegeWater`):** Intact walls physically block virtual-pipe water flow; placing a buttress displaces trapped water; breaching a wall adjacent to pooled water fires a pressurized **spillway surge** knocking back nearby attackers; Sappers drain flooded outer wards.
- **Real Sightlines (`SiegeVisibility` via `Visibility2d` + `Clipper2`):** Exact 2D visibility polygon over `Offset(0.35) → Difference → Simplify(0.15) → ConstrainedDelaunayMesh2`. Intact walls block sightlines completely while breaches open `1.35×` archer murder-holes and direct-Keep enemy catapult shots (`IsDirectKeepShot`).
- **Scarred, Asymmetric Fortresses:** Repair blocks (`[3]`) are tapered timber/basalt buttress plugs boolean-fitted via `ExactMeshBoolean.Difference` against up to 4 neighboring blocks, rendered with 4-regime `siege_stone.gdshader` (`weathered`, `timber-braced`, `basalt+bronze`, `fresh break`) and 3D diagonal oak cross-brace frames.
- **Kleine Festung (`SiegeMode.Toybox` / `Belagerung Klein.bat`):** A tight single-ring valley (`R=44 m`, Keep mound `z=8.5 m`, perched NW/SE lakes, moat `R=51..65 m`) with fewer, heavier threats (5–7 units/wave, no micro-swarms, no upgrade drafts), resealable sluices by default, and 4 deep physical verbs (`[1] Kerben & Kippen`, `[2] Flut & Graben`, `[3] Strebepfeiler (18/28)`, `[V] Sichtlinie`).
- **Großbelagerung Auto (`SiegeMode.Commander` / `Belagerung Auto.bat` / `--siege --auto`):** An expanded **960×960 m** (`193×193 @ 5.0 m`) Grand Citadel (`R=156/98/46 m`, 24 watchtowers, `28 m` Great Moat) and `250+ m` countryside foreland with 4 Foreland Outposts (`R=268 m`, Districts `VI–IX`), where a deterministic `SiegeCommander` runs 100% of active-wave combat autonomously while the player commands between waves via 4 Citadel Doctrines, Sector Focus, Pre-Wave Decrees, Council Upgrades, `1×/2×/4×` speed, and an Auto-Director Camera. Full ruleset and 30-seed balance specification: [`siege-commander.md`](siege-commander.md).

## Progression & Reward Systems

- **District Specializations (I–IV):**
  - `I Nord` (**Quarry** / crane & stone blocks): `+12 m³` stone every `15 s` during active waves + settled rubble salvage (`15%`, cap `5 m³`).
  - `II Ost` (**Waterworks** / aqueduct & wheel): `3×` headwater spring refill + re-sealable NW/SE dams (`RestoreDamRim`).
  - `III Süd` (**Armory** / forge pavilion & anvil): max defender charge `4`, parry reach `6.2 m`, sprint `19.5 m/s`, archer dmg `9`.
  - `IV West` (**Foundry** / smelter chimney & crucible): `+35%` Trebuchet dmg, `+6 m` splash radius, longer Boss stagger.
- **Physics-Combo Rewards:**
  - **Wall-Collapse Crush (`Einsturz-Treffer!`):** falling/heavily breached masonry damages enemies within `20 m` (`220` normal / `420` Boss + Boss stagger), awarding `+15 m³` stone and `+45 XP`.
  - **Flood Sweep Streaks:** every 3rd drown within `4 s` awards `+10 m³` stone, `+30 m³` earth, and `+30 XP`.
  - **Domino Bowling Chains:** combo milestones `×3` and `×6` award `+6 m³` stone, `+25 XP`, and `+1` charge to the nearest defender.
  - **Exact Rubble Salvage:** settled `RigidBody3D` rubble chunks refund `15%` volume (capped at `5 m³`) when Quarry or `Meistermaurer` is active.
- **XP, Level-Up & 3-Card Citadel Council Draft (`[U]`):**
  - Pure-C# `SiegeProgression` tracks `Level`/`Xp` (`240 + (Level - 1) * 160` per level, `+8%` dmg, `+15 m³` stone, `+8%` Keep HP per level) and queues a 3-card draft on every level-up and wave clear.
  - 12 upgrades up to Rank 3 each: `Doppelsalve`, `Auto-Bastionen`, `Splittermunition`, `Eisenschleusen`, `Grabenpfähle`, `Tiefgräber`, `Basaltmauer` (`14 m³`, `-40%` crater radius on placed blocks), `Sina-Ballisten`, `Meistermaurer` (`+35 m³` stone), `Kettenstoß-Meister`, `Boss-Konter`, `Sturmbanner`.
- **Boss Stagger Windows & Relics:**
  - Bosses expose (`ExposedTimer`: `2.5×` damage, `0.35×` speed, golden halo ring + pulsing gold HP bar) from heavy Trebuchet hits, wall collapses, or full-charge / `Boss-Konter` parries, guarded by an anti-stunlock `ExposeCooldown`.
  - Defeating each Boss unlocks a permanent High Keep spire trophy & relic badge: `Gegengewicht` (`+35%` Trebuchet dmg, larger boulders), `Kriegshorn` (1× free counter-attack/wave & `+22%` defender speed), and `Titanenherz` (`+60 m³` stone & `+25%` Keep HP).
- **Endless Mode (Wave 6+):** After Wave 5 victory, players may continue into escalating Endless waves (`+70 m³` stone) with multi-Boss flanks (`BossBreaker` at Wave 7+, `BossWarlord` at Wave 9+).

## Enemy Archetypes (9 Non-Boss + 3 Bosses)

| Archetype | Silhouette / Radar | Mechanic & Counter-play |
|---|---|---|
| `Raider` | Crimson infantry / red dot | Balanced swarmer; pauses inside uncaptured outer wards only when no path to the Keep is open |
| `Sapper` | Ochre infantry + swinging pickaxe / red dot | Digs drainage trenches at wet moat banks |
| `PowderRunner` | Amber barrel + glowing lit fuse / orange dot (blue when wet) | Sprints at `14.8 m/s` to blast walls (`4.5 m` crater); **chain-explodes** adjacent enemies on FF kill (`+8 m³` stone, `+30 XP`); **floodwater extinguishes the fuse!** |
| `ShieldBearer` | Metallic tower shield (`3.2×4.4 m`) / silver square | Blocks `70%` arrow dmg (`35%` phalanx cover for allies within `12 m`), resists Staff launch below `Charge 3`, **sinks `1.6×` faster in floodwater!** |
| `Grappler` | Dark-violet winged cloak + cyan climb cable / violet dot | Scales right over intact concentric ring walls without a breach; vulnerable while landing |
| `WarShaman` | Tall robed mystic + spinning emerald crystal & `22 m` aura / emerald dot+ring | Hangs behind Bosses/allies, heals `18 HP/s` and shortens Boss `ExposedTimer` (`+8 m³` stone, `+35 XP` on kill) |
| `BatteringRam` | Wheeled timber ram | Heavy wall-smasher (`4.5 m` craters), launch-immune |
| `Breaker` | Armored iron juggernaut | Heavy wall-smasher (`4.6 m` craters), launch-immune |
| `SiegeTower` | **17 m** wheeled timber tower + twin crimson flags + hinged drawbridge / gold square | Docks on intact walls, lowers drawbridge, drops 3 `Raider`s inside every `7 s` (`+18 m³` stone, `+60 XP` on kill) |
| **Bosses (3)** | Articulated giants + pulsing crimson/gold radar marker | `Ramm-Koloss` (`1,600 HP`), `Belagerungs-Kriegsherr` (`1,400 HP`, aura & summons), `Titan-Erschütterer` (`2,800 HP`, `22 m` giant) |

## Architecture

### Pure-C# Core (`src/LanternLane.Vigil.Core/Siege/`)
- **`SiegeProgression.cs`**: Level/XP progression, scarce stone economy, 12-upgrade catalog, Fisher-Yates 3-card draft roller, Boss relics, and perk/multiplier helpers.
- **`SiegeTerrain.cs`**: `129×129` (`512×512 m`, `CellSize=4.0 m`) concentric heightfield with **Wall Maria (`R=112 m`, `z=3 m`)**, **Wall Rose (`R=66 m`, `z=11 m`)**, **Wall Sina (`R=32 m`, `z=21 m`)**, circular dry moat (`R=121..141 m`), 4 cardinal switchback ramps & land bridges, 4 siege camps (`R=192 m`), dual opposite reservoirs (NW `z=22.5 m`, SE `z=20.8 m`), snow-rimmed alpine basin, `RestoreDamRim`, and `TerrainGridTin` + `TerrainBasins` (`UpAxis = Z`).
- **`SiegeWater.cs`**: `128×128` 2D virtual-pipe shallow-water simulation (`PipeArea=16.0`, `Damping=0.992`) with scalable headwater spring inflow (`springMultiplier`).
- **`SiegeWall.cs`**: 64 closed manifold oriented `DMesh3` blocks across 3 concentric rings (16/12/8-sided + 16 watchtowers), `FlankDir` tagging, `IsBasalt` tracking with lazy `0.60×` radius crater cutting, `IsDamaged` & deduplicated `BreachSites` tracking, 2-course cardinal gate segments, **`SolidFracture` interlocking rubble** (`DefaultFractureRoughness = 0.0`), **exact volume + CoM tower toppling** (`CheckTowerStability` via `MeshMeasurements.MassProperties` over 2D support hull), tier-scoped collapse BFS, version-checked `TryCommitImpact`, unique commit-time block IDs, and `impactLock`-serialized `ApplyImpact`.
- **`SiegeNavGrid.cs`**: `128×128` two-layer navigation and Dijkstra flow-field grid targeting `(0,0)` (`halfPad = 0.28 * CellSize`) with exact unblocked reachability (`DistanceToKeep` / `FlowDir` / `HasOpenPathToKeep`), wall-penalty routing (`ApproachDistance` / `ApproachFlowDir`), and polygon-centerline `HasBreachOnFlank` across all 3 rings.
- **`SiegeUnits.cs`**: 5-wave + Endless `SiegeWaveDirector` attacking across 2 → 3 → 4 cardinal flanks with 9 non-boss enemy archetypes + 3 Bosses, flow-field wall-respecting movement with slide fallback, enemy melee combat against finite non-respawning defenders (`4` starting, `130 HP`), tier-aware catapult targeting on lower gate blocks (`Course == 0`), index-safe spawning/detonation loops, 5 specialized capturable districts, tactical flank scoring, `ExposedTimer`/`ExposeCooldown`, deduplicated FF bowling (`LastFfHitId`), `ApplyTowerToppleCrush`, scarce stone economy (`80 m³` start), and `12` starting archers.
- **`SiegeSimulation.cs`**: Coordinates 4 corner Citadel Trebuchets, toggleable dual dam-rim spillways, rubble salvage, collapse & tower-topple crush hooks, Basalt block placement, navigation, and budgets.

### Godot 3D Scene (`src/LanternLane.Vigil.Godot/Siege/`)
- `SiegeRoom.cs` (closer low-haze overview camera `camDist=205 m`, `FogDensity=0.00014`, 3D hit-section overlay flash + expanding blast sphere, `[N]` confirmation dialog wiring, strictly serialized off-thread wall cut queue with stale-snapshot retry, powder explosion puffs/shake/sound, showcase demo spawns), `SiegeEnvironmentBuilder.cs` (alpine ring to `±640 m`, High Keep + 4 Trebuchet bastions + 3 Boss relic spire trophies, 4 district specialization landmarks, ~90 `MultiMeshInstance3D` town houses, 5 animated capture flags, ~280 pines & ~160 boulders), `SiegeUnitRenderer.cs` (MultiMesh class silhouettes for `Sapper`/`PowderRunner`/`ShieldBearer`/`Grappler`, articulated `WarShaman` & `SiegeTower` rigs, golden Boss stagger halo ring), `SiegeHud.cs` (tidy 4-stat top bar: Wave/Stone/Enemies/Keep, slim non-button flat district gauges, overhead pulsing flank danger markers + off-screen edge arrows avoiding the minimap, `[N] Neu` confirmation modal, dark dull minimap water contrasting with sky-cyan/white-core defenders, red damaged wall blocks & pulsing red breach X markers, Level/XP bar, Relic badge row, high-contrast flashing gold Boss bar, pulsing `[U]` draft button, 3-card **Rat der Zitadelle** modal), `SiegeMeshBuilder.cs`, `SiegeRubble.cs` (directional tower topple physics + pitching angular velocity + rubble salvage hook), `SiegeAudio.cs`.

## Verification Summary
- **`SiegeSandboxTests`:** **25/25 passed** (`0` analyzer warnings).
  - **1-Tower Timing Trial (`Tower_notched_at_base_topples_toward_enemy_with_SolidFracture_rubble_and_measured_timing`):**
    - `CheckTowerStability` (`MassProperties` + 2D support hull): **`0.11 ms`** warm (`12.6 ms` cold)
    - `SolidFracture` flat (`Roughness = 0.0`): **`69.1 ms`** warm (`308.6 ms` cold), `5` pieces, `8` contacts, **`volDiff = 0.0000 m³`**
    - `SolidFracture` rough (`Roughness = 0.025`): **`930.2 ms`** warm (`1,120.7–1,178.2 ms` cold) → kept `DefaultFractureRoughness = 0.0`
    - 2-hit outer base notch topple: `dotOut = 1.000` (straight outward toward enemy), `totalMs = 491.7 ms`, `internalMs = 289.8 ms`, `breachSites = 2`, enemy crushed (`enemyAlive = False`)
  - **Idle-player defeat:** `time = 52.9 s`, `phase = Defeat`, `wave = 1`, `keepHp = 0.0`, `stone = 353.0 m³`, `breaches = (True, True, True)`
  - **Open-breach Keep damage:** `keepHp = 79.7`
- **Godot builds:** `Debug` and `ExportRelease` **0 errors** (0 warnings in `Siege/`).
- **Headless dispatch smoke** (`DuelRoom3D.tscn -- --siege --smoke`): `SMOKE_OK siege seed=7 size=512 basins=66 districts=5 lvl=2 xp=250 hits=2 breachVol=1161.05 collapsed=0 moatWater=125.4 bossHp=2782 bossKilled=0 keepHp=100 maxBoolMs=911`, exit code `0`, zero shader/script/exception errors.
- **OpenGL3 action capture** (`--demo --seed=7 --at=40,120,210,300`): `0` errors; visually verified crisp closer low-haze overview, clean 4-stat top bar, flat district gauges, danger markers + edge arrows, dark minimap water + red damaged/breached walls, 3D glowing hit flash, and interlocking `SolidFracture` chunks.
