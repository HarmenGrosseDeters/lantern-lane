# Grand Citadel Commander Mode (`Belagerung Auto.bat` / `--siege --auto`)

## 1. Goal and Scope

A dedicated **Between-Wave Commander** mode (`SiegeMode.Commander`, launched via `Belagerung Auto.bat` or `--siege --auto` / `--commander`) set in an expanded **960×960 m** alpine valley (`192×192` cells at `5.0 m` cell size, surrounded by outer countryside and mountains to `±1,280 m`).

- **Zero real-time combat micromanagement:** Once a wave starts (`SiegePhase.WaveActive`), all combat, artillery lead-aiming, tower-trap detonation, sluice flood cycles, masonry breach patching, rubble clearing, garrison fallback, and counter-sorties execute **100% autonomously** through a deterministic `SiegeCommander` ruleset.
- **Calm between-wave strategy (`SiegePhase.Build`):** Before each wave (informed by a deterministic **Next-Wave Recon Report** showing incoming flanks, archetypes, and Bosses), the player chooses:
  1. **3-Card Citadel Council Upgrade** (`Rat der Zitadelle`, on wave clear and level-up);
  2. **Citadel Doctrine** (`Ausgewogen`, `Bollwerk & Fallen`, `Flut & Zermürbung`, `Ausfall & Sturm`);
  3. **Sector Focus** (`Rundum 360°`, `Nord`, `Ost`, `Süd`, `West`);
  4. **Optional 1-Click Preparation Decrees** (*Strebepfeiler & Tore*, *Wächter-Aufgebot*, *Turmfallen vorspannen*) before starting the wave, plus live watch controls (`1× / 2× / 4×` speed, Pause, and toggleable Auto-Director Camera).
- **Non-goals:** Existing interactive `Belagerung.bat` (`SiegeMode.Citadel`, `512×512 m`) and `Belagerung Klein.bat` (`SiegeMode.Toybox`) keep their exact geometry, controls, and test contracts unchanged.

## 2. Expanded World Geometry (`960×960 m`, `3.5×` Playable Area)

| Zone | `Citadel` (`512 m`) | `Commander` (`960 m`) | Role in Ruleset |
|---|---|---|---|
| **Grid & Extent** | `128×128` @ `4.0 m` (`±256 m`) | `192×192` @ `5.0 m` (`±480 m`) | Exact Z-up heightfield, shallow-water pipes, 2-pass Dijkstra flow field |
| **Inner Ring (`Wall Sina`, Tier 3)** | `R = 32 m`, `z = 21 m` (8 sides, 4 towers) | `R = 46 m`, `z = 23 m` (12 sides, 4 towers) | Spacious High Keep bailey, inner ballistas, last-stand garrison ring |
| **Middle Ring (`Wall Rose`, Tier 2)** | `R = 66 m`, `z = 11 m` (12 sides, 4 towers) | `R = 98 m`, `z = 12.5 m` (16 sides, 8 towers) | Terraced stone upper town, secondary fallback choke line |
| **Outer Ring (`Wall Maria`, Tier 1)** | `R = 112 m`, `z = 3 m` (16 sides, 8 towers) | `R = 156 m`, `z = 3.5 m` (24 sides, 12 towers) | 4 specialized Castle Wards (`R = 126 m`), ~150 town houses, 12 trap-capable watchtowers |
| **Great Circular Moat** | `R = 121..141 m` (`20 m` wide) | `R = 168..196 m` (`28 m` wide) | Fed by dual resealable NW/SE Highland Reservoirs; 4 cardinal causeways |
| **Foreland Countryside** | `R = 141..202 m` (`61 m` strip) | `R = 196..440 m` (`244 m` deep countryside) | Winding foreland river & fords, farmland fields, country hamlets, pine woods, **4 Foreland Outposts (`R = 268 m`)**, distant siege camps (`R = 392 m`) |
| **Vista Ring** | `±640 m` | `±1,280 m` | Foothills and snow-capped alpine peaks |

### Foreland Outposts (`Districts` 6–9, `R = 268 m`)
Four capturable countryside fiefs stand along the N/E/S/W approaches outside the moat, creating an early-wave foreland battle before armies reach `Wall Maria`:
- **`VI Nord-Sägewerk` (Timber & Mason Supply):** `+6 m³` stone every `15 s` during waves and `-18%` Mason repair cooldown while held.
- **`VII Ost-Wehrbrücke` (River Weir & Sluice Watch):** `+35%` highland spring refill rate while held.
- **`VIII Süd-Wachturm` (Foreland Watch-Beacon):** `+15%` archer range, `520 m` trebuchet engagement reach, and `+0.10` additive artillery damage (`+1.5 m` splash) while held.
- **`IX West-Vorwerk` (Forward Redoubt):** Posts forward skirmisher archers and keeps enemy siege catapults deployed further out (`342 m` vs `288 m`); if captured by the enemy, forward raiders reinforce closer to the moat until retaken.

## 3. Mature Ruleset & Balancing Contracts

1. **Closed Stone Economy (No Rubble-Inflation Exploit):**
   - Starting budget: `95 m³` stone.
   - Rubble salvage is capped at **`35 m³` per wave** (`55 m³` with `MasterMasons`), closing the uncapped per-chunk feedback loop where enemy wall-breakers funded thousands of `m³` of free stone.
   - Territory income (`I Nord` Quarry `+10 m³ / 15 s`, `VI Nord-Sägewerk` `+6 m³ / 15 s`), wave clear (`+36 m³` base, `+52 m³` with `MasterMasons`), ward/outpost recapture (`+26 m³` ward / `+16 m³` outpost), and physics combos (`Flood`, `Tower Trap`, `Collapse`, `Domino`) drive meaningful resource trade-offs between **Masonry Buttresses (`20 / 14 m³`)**, **Garrison Squads (`34 m³`, cap `20`)**, **Pre-Wave Decrees (`20–58 m³`)**, and **Counter-Sorties (`72 m³`, down to `35 m³` with `VanguardBanner`)**.
2. **Rock-Paper-Scissors Counter Matrix:**
   - **Archers & Outpost Skirmishers (`28` slots, `10` base dmg / `14` Armory, `3.15 s` avg reload, `×1.35` breach sightline bonus):** Reliably thin `PowderRunner`s, `Grappler`s, and unshielded `Raider`s, but deal `25%` damage to `ShieldBearer`s (`55%` to phalanx-covered allies) and `42%` damage to armoured `SiegeTower`s / `BatteringRam`s / `Breaker`s.
   - **`WarShaman` Aura:** Non-stacking **`8.5 HP/s`** heal (`22 m` radius) + boss stagger recovery — sustains heavy pushes unless sniped by Artillery/Ballistas, without out-healing an entire ring of archers.
   - **Hydraulic Sluice Cycles:** Dual NW/SE Highland Reservoirs start fully charged above the dry `28 m` moat ditch and 4 raised cardinal stone causeways (`z = 4.55 m`); opening a sluice overtops the causeways during active surges — drowning `ShieldBearer`s `1.8×` faster and extinguishing `PowderRunner` fuses — while lowland culverts drain floodwater above `z = 3.65 m` after resealing so causeways dry off and reservoir headwater recharges between cycles.
   - **Artillery & Watchtower Traps:** 4-corner Trebuchets (`6.3 s` base reload, `4.9 s` on focused sector) counter `EnemyCatapult`s, `SiegeTower`s, `WarShaman`s, and dense clusters while avoiding friendly intact masonry; stressed outer watchtowers (`StressFraction ≥ 0.32`) act as deliberate `600 / 380`-damage crush traps when heavy units enter their `LandingPoint`.
3. **Bounded Additive Progression & Multi-Ring Pacing:**
   - Additive trebuchet damage scaling (capped at `1.85×`) and bounded splash radius (`14.5 m` base → `24.0 m` max) prevent late-wave 1-shot screen wipes.
   - Contested inner Citadel (`V Zitadelle`, `CaptureRadius = 30 m`) requires sustained enemy presence (`~20 s` uncontested) so breaches produce multi-ring fallback drama and clear warning time (`≥ 20 s`).

## 4. `SiegeCommander` Doctrines & Quantitative Verification

| Doctrine | Stone Reserve | Artillery Priority | Hydraulic Sluices | Masons & Traps | Garrison & Sorties |
|---|---|---|---|---|---|
| **`Ausgewogen`** | `34 m³` | Engines > Shamans > Clusters | Trigger at moat threat `≥ 9.0` | Repair inner-first (`6.8 s` cd, up to `5`/wave); opportunistic tower traps | Balanced flank posts + ring fallback + safe sorties |
| **`Bollwerk & Fallen`** | `18 m³` (masonry first) | Stressed Tower Traps > Breakers/Rams > Catapults | Defensive moat surge (`≥ 12.0`) | Fast repairs (`4.6 s` cd, up to `8`/wave), pre-notches outer watchtowers | Tight gate defense on rings `Maria → Rose → Sina` |
| **`Flut & Zermürbung`** | `42 m³` | `WarShaman` > Moat clusters > `EnemyCatapult` | Aggressive cycle (`≥ 5.5`, `26 s` reseal cd) & pioneer ramp clearing | Repairs inner breaches (`9.4 s` cd) while preserving dam headwalls | Holds dry inner rims while floods sweep the moat |
| **`Ausfall & Sturm`** | `64 m³` (garrison/sortie) | Bosses > `WarShaman` > `Grappler` | Conservative surges (`≥ 13.0`) to keep sortie approaches passable | Repairs critical inner breaches (`10.4 s` cd) | Large garrison (`13` target) + rapid Counter-Sorties (`9.5 s` cd) |

### Measured 30-Seed Verification (`seeds 101–130`, `120` Games)

Command:
```bash
dotnet run -c Release --project tools/SiegeMeasure/SiegeMeasure.csproj -- \
  --mode commander --players cmd-idle,cmd-random,cmd-balanced,cmd-adaptive --seeds 101-130
```

```text
set=commander mode=Commander
player          games  wave med [q1..q3]  wins  seconds  stalled  open-until  warn-s  lowest  topples/hit  drown  blocks  stoneEnd/Max  moves
cmd-idle           30   1.0 [1.0..1.0]     0       90        0        0.74      23       0    104/2          0       0     329/329
cmd-random         30   5.5 [4.0..6.0]    15      427        0        0.80      55       4    250/20        30      29     581/665    Shoot 62% Patch 18% Counter 14% Dam 5% Topple 1%
cmd-balanced       30   6.0 [6.0..6.0]    28      454        0        0.95     111      47    258/9         44      36     467/525    Shoot 65% Patch 19% Counter 11% Dam 5% Topple 0%
cmd-adaptive       30   6.0 [6.0..6.0]    24      450        0        1.00      91      56    290/30        58      47     355/368    Shoot 61% Patch 23% Counter 10% Dam 5% Topple 1%

commander attribution (median kills per game: treb / archer / melee / drown / crush | sluices | outposts held at end):
  cmd-idle        treb=   0  archer=   9  melee=   0  drown=   0  crush=  8  | sluices=  0  outposts=2.0/4
  cmd-random      treb= 195  archer=  53  melee=  15  drown=  30  crush= 43  | sluices= 16  outposts=0.0/4
  cmd-balanced    treb= 286  archer=  60  melee=  16  drown=  44  crush= 45  | sluices= 18  outposts=0.0/4
  cmd-adaptive    treb= 265  archer=  57  melee=  14  drown=  58  crush= 47  | sluices= 19  outposts=0.0/4
```

### Specialized Doctrine Signatures (`seeds 101–110`, `30` Games)

Command:
```bash
dotnet run -c Release --project tools/SiegeMeasure/SiegeMeasure.csproj -- \
  --mode commander --players cmd-bastion,cmd-flood,cmd-sortie --seeds 101-110
```

```text
set=commander mode=Commander
player          games  wave med [q1..q3]  wins  seconds  stalled  open-until  warn-s  lowest  topples/hit  drown  blocks  stoneEnd/Max  moves
cmd-bastion        10   6.0 [6.0..6.0]    10      532        0        1.00       -      63    116/27        36      53     361/477    Shoot 56% Patch 26% Counter 12% Dam 4% Topple 3%
cmd-flood          10   6.0 [6.0..6.0]     8      426        0        0.97      79      54     96/1         72      26     421/494    Shoot 70% Patch 14% Counter 11% Dam 6% Topple 0%
cmd-sortie         10   6.0 [6.0..6.0]    10      465        0        1.00       -      66     89/5         43      26     759/789    Shoot 63% Counter 18% Patch 14% Dam 4% Topple 0%

commander attribution (median kills per game: treb / archer / melee / drown / crush | sluices | outposts held at end):
  cmd-bastion     treb= 310  archer=  63  melee=  11  drown=  36  crush= 66  | sluices= 16  outposts=0.0/4
  cmd-flood       treb= 243  archer=  52  melee=  19  drown=  72  crush= 36  | sluices= 20  outposts=0.0/4
  cmd-sortie      treb= 276  archer=  59  melee=  23  drown=  43  crush= 38  | sluices= 16  outposts=0.0/4
```

### Verified Outcomes
1. **Clear Between-Wave Strategic Gap:** `cmd-idle` (Commander disabled, no upgrades) loses `100%` (`0/30`, Wave `1.0`); casual random between-wave picks (`cmd-random`) win `50.0%` (`15/30`, razor-thin `lowest = 4` Keep HP and `581 m³` unspent/misallocated stone); recon-matched multi-doctrine play (`cmd-adaptive` `80.0%`, `cmd-balanced` `93.3%`, `cmd-flood` `80.0%`, `cmd-bastion` / `cmd-sortie` `100%` on 10 seeds) raises survival and Keep HP (`lowest = 47–66`) while spending stone efficiently (`stoneEnd = 355–467 m³` for `cmd-adaptive` / `cmd-bastion` / `cmd-flood` / `cmd-balanced`).
2. **Zero Stalls & Determinism:** `0` stalled games across all `150` measured Commander games (`StallAfter = 180 s`), bit-identical seeded runs, and background navigation/visibility equivalence verified in `SiegeSandboxTests`.
3. **Distinct Multi-System Contributions:** Every subsystem contributes measurably in every active profile (`243–310` trebuchet kills, `52–63` archer kills, `11–23` melee garrison kills, `36–72` flood drowns, `36–66` masonry/tower crush kills, `26–53` placed buttresses, and `16–20` sluice cycles per match), with each Doctrine shifting the dominant kill and action signature (`cmd-bastion`: `27` tower-trap hits & `53` blocks; `cmd-flood`: `72` drowns & `20` sluice cycles; `cmd-sortie`: `23` melee kills & `18%` counter/garrison orders).

