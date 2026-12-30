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
| `5` | Launch Counter-Attack (`35 m³` stone, reduced by `Sturmbanner`, **free 1×/wave** with `Kriegshorn` relic) |
| `B` / `G` | Breach NW / SE High Dam (or **re-seal** sluice when `II Ost` Waterworks or `Eisenschleusen` is active) |
| `U` | Open **Rat der Zitadelle** 3-card upgrade draft (`1`/`2`/`3` or click) when a level-up or wave-clear draft is queued |
| `F1`–`F5` | Camera presets: Full 512 m Overview / North / East / South / West wards |
| `Space` | Start next wave (Build) / fire Trebuchet (Active) |
| `F` / `N` / `R` | Free Sandbox toggle / new seeded valley / reset |
| `WASD` / Arrows, right-drag or `Q`/`E`, wheel | Pan, rotate, zoom (`42..420 m`) |
| `H` / `Esc` / `F11` | Toggle HUD bar / help & pause (with `Weiter`, `Neustart`, `Beenden`) / fullscreen |

CLI flags: `--siege`, `--seed=N`, `--demo`, `--at=N[,M,...]`, `--shot=file.png`, `--smoke=file.txt`.

## Progression & Reward Systems

- **District Specializations (I–IV):**
  - `I Nord` (**Quarry** / crane & stone blocks): `+25 m³` stone every `15 s` during active waves + settled rubble salvage.
  - `II Ost` (**Waterworks** / aqueduct & wheel): `3×` headwater spring refill + re-sealable NW/SE dams (`RestoreDamRim`).
  - `III Süd` (**Armory** / forge pavilion & anvil): max defender charge `4`, parry reach `7.8 m`, sprint `19.5 m/s`, archer dmg `15`.
  - `IV West` (**Foundry** / smelter chimney & crucible): `+35%` Trebuchet dmg, `+6 m` splash radius, longer Boss stagger.
- **Physics-Combo Rewards:**
  - **Wall-Collapse Crush (`Einsturz-Treffer!`):** falling/heavily breached masonry damages enemies within `20 m` (`220` normal / `420` Boss + Boss stagger), awarding `+40 m³` stone and `+45 XP`.
  - **Flood Sweep Streaks:** every 3rd drown within `4 s` awards `+25 m³` stone, `+30 m³` earth, and `+30 XP`.
  - **Domino Bowling Chains:** combo milestones `×3` and `×6` award `+15 m³` stone, `+25 XP`, and `+1` charge to the nearest defender.
  - **Exact Rubble Salvage:** settled `RigidBody3D` rubble chunks refund `35%` volume (capped at `12 m³`) when Quarry or `Meistermaurer` is active.
- **XP, Level-Up & 3-Card Citadel Council Draft (`[U]`):**
  - Pure-C# `SiegeProgression` tracks `Level`/`Xp` (`240 + (Level - 1) * 160` per level, `+8%` dmg, `+40 m³` stone, `+8%` Keep HP per level) and queues a 3-card draft on every level-up and wave clear.
  - 12 upgrades up to Rank 3 each: `Doppelsalve`, `Auto-Bastionen`, `Splittermunition`, `Eisenschleusen`, `Grabenpfähle`, `Tiefgräber`, `Basaltmauer` (`-40%` crater radius on placed blocks), `Sina-Ballisten`, `Meistermaurer`, `Kettenstoß-Meister`, `Boss-Konter`, `Sturmbanner`.
- **Boss Stagger Windows & Relics:**
  - Bosses expose (`ExposedTimer`: `2.5×` damage, `0.35×` speed, golden halo ring + pulsing gold HP bar) from heavy Trebuchet hits, wall collapses, or full-charge / `Boss-Konter` parries, guarded by an anti-stunlock `ExposeCooldown`.
  - Defeating each Boss unlocks a permanent High Keep spire trophy & relic badge: `Gegengewicht` (`+35%` Trebuchet dmg, larger boulders), `Kriegshorn` (1× free counter-attack/wave & `+22%` defender speed), and `Titanenherz` (`+150 m³` stone & `+25%` Keep HP).
- **Endless Mode (Wave 6+):** After Wave 5 victory, players may continue into escalating Endless waves with multi-Boss flanks (`BossBreaker` at Wave 7+, `BossWarlord` at Wave 9+).

## Enemy Archetypes (9 Non-Boss + 3 Bosses)

| Archetype | Silhouette / Radar | Mechanic & Counter-play |
|---|---|---|
| `Raider` | Crimson infantry / red dot | Balanced swarmer; pauses inside uncaptured outer wards to flip control |
| `Sapper` | Ochre infantry + swinging pickaxe / red dot | Digs drainage trenches at wet moat banks |
| `PowderRunner` | Amber barrel + glowing lit fuse / orange dot (blue when wet) | Sprints at `14.8 m/s` to blast walls (`3.8 m` crater); **chain-explodes** adjacent enemies on FF kill (`+20 m³` stone, `+30 XP`); **floodwater extinguishes the fuse!** |
| `ShieldBearer` | Metallic tower shield (`3.2×4.4 m`) / silver square | Blocks `70%` arrow dmg (`35%` phalanx cover for allies within `12 m`), resists Staff launch below `Charge 3`, **sinks `1.6×` faster in floodwater!** |
| `Grappler` | Dark-violet winged cloak + cyan climb cable / violet dot | Scales right over intact concentric ring walls without a breach; vulnerable while landing |
| `WarShaman` | Tall robed mystic + spinning emerald crystal & `22 m` aura / emerald dot+ring | Hangs behind Bosses/allies, heals `18 HP/s` and shortens Boss `ExposedTimer` (`+20 m³` stone, `+35 XP` on kill) |
| `BatteringRam` | Wheeled timber ram | Heavy wall-smasher (`3.8 m` craters), launch-immune |
| `Breaker` | Armored iron juggernaut | Heavy wall-smasher (`4.6 m` craters), launch-immune |
| `SiegeTower` | **17 m** wheeled timber tower + twin crimson flags + hinged drawbridge / gold square | Docks on intact walls, lowers drawbridge, drops 3 `Raider`s inside every `7 s` (`+45 m³` stone, `+60 XP` on kill) |
| **Bosses (3)** | Articulated giants + pulsing crimson/gold radar marker | `Ramm-Koloss` (`1,600 HP`), `Belagerungs-Kriegsherr` (`1,400 HP`, aura & summons), `Titan-Erschütterer` (`2,800 HP`, `22 m` giant) |

## Architecture

### Pure-C# Core (`src/LanternLane.Vigil.Core/Siege/`)
- **`SiegeProgression.cs`**: Level/XP progression, 12-upgrade catalog, Fisher-Yates 3-card draft roller, Boss relics, and perk/multiplier helpers.
- **`SiegeTerrain.cs`**: `129×129` (`512×512 m`, `CellSize=4.0 m`) concentric heightfield with **Wall Maria (`R=112 m`, `z=3 m`)**, **Wall Rose (`R=66 m`, `z=11 m`)**, **Wall Sina (`R=32 m`, `z=21 m`)**, circular dry moat (`R=121..141 m`), 4 cardinal switchback ramps & land bridges, 4 siege camps (`R=192 m`), dual opposite reservoirs (NW `z=22.5 m`, SE `z=20.8 m`), snow-rimmed alpine basin, `RestoreDamRim`, and `TerrainGridTin` + `TerrainBasins` (`UpAxis = Z`).
- **`SiegeWater.cs`**: `128×128` 2D virtual-pipe shallow-water simulation (`PipeArea=16.0`, `Damping=0.992`) with scalable headwater spring inflow (`springMultiplier`).
- **`SiegeWall.cs`**: 64 closed manifold oriented `DMesh3` blocks across 3 concentric rings (16/12/8-sided + 16 watchtowers), `FlankDir` tagging, `IsBasalt` tracking with lazy `0.60×` radius crater cutting, 2-course cardinal gate segments, and tier-scoped collapse BFS.
- **`SiegeNavGrid.cs`**: `128×128` navigation and Dijkstra flow-field grid targeting `(0,0)` using 2-slice 2D distance + `+X` ray-parity fill across arbitrarily rotated ring triangles, exposing `HasBreachOnFlank(tier, flank)`.
- **`SiegeUnits.cs`**: 5-wave + Endless `SiegeWaveDirector` attacking across 2 → 3 → 4 cardinal flanks with 9 non-boss enemy archetypes + 3 Bosses, index-safe spawning/detonation loops, 5 specialized capturable districts, tactical flank scoring, `ExposedTimer`/`ExposeCooldown`, deduplicated FF bowling (`LastFfHitId`), Quarry income, Auto-Bastion shots, and combo bounties.
- **`SiegeSimulation.cs`**: Coordinates 4 corner Citadel Trebuchets, toggleable dual dam-rim spillways, rubble salvage, collapse crush hooks, Basalt block placement, navigation, and budgets.

### Godot 3D Scene (`src/LanternLane.Vigil.Godot/Siege/`)
- `SiegeRoom.cs` (powder explosion puffs/shake/sound + showcase demo spawns), `SiegeEnvironmentBuilder.cs` (alpine ring to `±640 m`, High Keep + 4 Trebuchet bastions + 3 Boss relic spire trophies, 4 district specialization landmarks, ~90 `MultiMeshInstance3D` town houses, 5 animated capture flags, ~280 pines & ~160 boulders), `SiegeUnitRenderer.cs` (MultiMesh class silhouettes for `Sapper`/`PowderRunner`/`ShieldBearer`/`Grappler`, articulated `WarShaman` & `SiegeTower` rigs, golden Boss stagger halo ring), `SiegeHud.cs` (Level/XP bar, dedicated Relic badge row, perk-labeled district strip, high-contrast flashing gold Boss bar, pulsing `[U]` draft button, 3-card **Rat der Zitadelle** modal, dynamic dam/counter-attack toolbar labels, Endless victory & Help buttons, color-coded **360° Tactical Minimap Radar**), `SiegeMeshBuilder.cs`, `SiegeRubble.cs` (rubble salvage hook), `SiegeAudio.cs`.

## Verification Summary
- **`SiegeSandboxTests`:** **19/19 passed** (`11 s`; adds tests for `PowderRunner` wall blast/chain FF/wet-fuse extinguish, `ShieldBearer` arrow block/launch resist/heavy drown, `Grappler` wall scaling over intact Wall Maria, and `SiegeTower` troop drop + `WarShaman` heal/cleanse).
- **Godot builds:** `Debug` and `ExportRelease` **0 errors** (0 warnings in `Siege/`).
- **Headless dispatch smoke** (`DuelRoom3D.tscn -- --siege --smoke`): `SMOKE_OK siege seed=7 size=512 basins=66 districts=5 lvl=4 xp=1357 hits=2 breachVol=1161.05 collapsed=0 moatWater=125.4 bossHp=0 bossKilled=1 keepHp=100 maxBoolMs=4203`, exit code `0`, zero shader/script/exception errors.
- **OpenGL3 action capture** (`--demo --seed=7 --at=40,120,210,300`): `0` errors; visually verified all 5 new silhouettes (`SiegeTower` drawbridge, `WarShaman` emerald aura, `PowderRunner` glowing barrels, `ShieldBearer` tower shields, `Grappler` cyan climb cables) and color-coded minimap icons alongside `lvl=1→2→4`, `breached=1119.3 m³`, `moat=79.9 m³`, `ffHits=59`, `ffKills=24`.
