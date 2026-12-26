# Trial: light magic in the 3D boiler cellar

Written before any code of it. The question is whether the light, shape and shadow magic of `ShutterFight` works inside the 3D game (`Room3D`, `Eye.Low`) as a fresh action loop — without a dodge roll, endurance, health bars or a Souls-style reaction duel — and whether a placed lantern, multi-bounce splitting, shadow pinning and enemy friendly fire make it genuinely fun.

Start: `Kessel3D.bat`, or `-- --boiler3d` (`--stage=0..3` or `--sandbox`; `0`..`3` or `Esc` also switch stages inside the room). The 2D experiment (`Lichtmagie.bat`) stays as it is, to compare.

## The room

A tight vaulted boiler cellar of **14 by 9 m** (`x` from 0 to 14, `y` from 0 to 9, matching `ShutterFight`'s footprint and `docs/vigil/concepts/gothic/02-boiler-cellar.jpg`):

- **Stone pillars:** four octagonal stone pillars that cast shadows at every lantern height.
- **Low obstacles:** two low pipe trenches / stone rubble curbs (0.46 m high). They block walking, let light from a carried lantern (1.15 m) pass over them, and cast full floor shadows as soon as the lantern sits on the floor (0.22 m).
- **Reflective surfaces:** a riveted copper boiler (r = 0.75 m), two round copper pipes (r = 0.35 m) that fan reflected light, and two flat angled brass plates mounted against the south-east and north-west walls that keep a slit tight.
- **Water:** a shallow puddle near the centre that flashes upward when a slit crosses it, burning whatever floats over it.

## Controls (four actions, one key per object)

Movement with `WASD` (or arrows), aiming with the mouse (`Eye.Mouse` / chest height). No dodge roll, no i-frames, no stamina.

- **Left mouse — Slit (or sabre cut):** fires a narrow slit of light from the lantern (up to two reflections off blade, brass plate, copper, or polished armour). When the lantern is placed on the floor or extinguished and the hunter still holds the blade, left mouse swings the sabre physically (cuts a stuck pole, strips torn armour, finishes a downed moth, or slices a ghost's shadow tether).
- **Right mouse — Light ring:** casts a vertical ring of light around the aim point (radius 1.55 m, lasts 3.0 s). Pillars, walls and stone obstacles cut gaps into it; it cages an enemy only when light and stone close a loop (`CageOf`).
- **Space (hold) — Shutter shield & pressure:** swings the shutter over the lantern, projecting a solid dark wedge toward the aim. It stops lunges, swallows wails, **freezes enemy projectiles in place** until released, hides the hunter from moths, and builds lantern pressure while held (up to 2.0 s for a hotter, longer next slit; holding past 2.8 s vents an uncontrolled burst that reveals the hunter).
- **E — Plant / pull blade:** drives the hunting sabre upright into the floor a step ahead (flat side facing the mouse). In open floor it is a **flat mirror**; inside an enemy's floor shadow it **pins that enemy's shadow**. Press `E` again near the blade to pull it out.
- **Q — Set down / throw / pick up lantern:** tap to set the lantern at your feet; hold and release to toss it up to 4.4 m (the metallic clink draws attention). To get it back you must **walk to it** and press `Q`. If an enemy snuffs the placed lantern, the room goes dark until you pick it up and strike sparks for **1.0 s** (during which no slit or ring can be fired).

## The four tool states

1. **Both in hand:** fast 3D light magic (slit, ring, shadow wedge).
2. **Blade planted (`E`), lantern in hand:** mirror for bank shots, or a pivot pin inside an enemy's shadow.
3. **Lantern placed (`Q`), blade in hand:** the hunter casts a **moving body shadow** around the floor lantern, low curbs cast long shadows, the lantern baits enemies (moths and the Küster), and the hunter's blade is free for direct cuts.
4. **Both placed (`E` + `Q`):** fixed optical trap / pinned shadow while the hunter moves unseen in the dark.

## Three stages (plus Stage 0 Sandbox)

### Stage 0 — Sandbox (`--sandbox` / `--stage=0`)
Empty boiler cellar with no enemies: test reflections, 2-bounce beams, shadow wedge, two-height shadows, placing the lantern, and planting the blade as a toy.

### Stage 1 — Light billiards 2.0 & placed lantern (`--stage=1`)
One Boiler Ghost (`Polygon2d` body cut by `Clipper2Polygons`):
- **Multi-bounce escalation:** a direct (0-bounce) slit is dodged (`Slip`) by a free ghost; 1 bounce hits normally; **2 bounces** turn the slit white-hot (1.5x width, stronger cut, short hitstop, staggers a drifting ghost).
- **Magnetic splitting:** a clean cut through the ghost's middle (leaving two halves each >= 22 % of its pre-cut area) splits it into **two halves** for 3.2 s that pull back toward each other. If a pillar, ring or blade lies between them, they snag against stone or collide stunned on reunion.
- **Placed lantern (`Q`):** `Light.Eye` moves to the floor lantern (0.22 m). Low curbs and the hunter's own body cast real shadows; an unattended lantern attracts the ghost after a brief 1.15 s window to dive in and snuff it (walk back + 1.0 s striking sparks to relight).
- **Frozen projectiles:** enemy light balls caught inside the shutter wedge (`Space`) freeze in mid-air and fly onward together when the shutter opens (or can be batted back with a slit).

### Stage 2 — Shadow pinning (`--stage=2`)
Adds physical shadow geometry and pinning to the Boiler Ghost:
- **Wall-reaching shadow:** because the lantern (1.15 m carried, 0.22 m placed) sits lower than the ghost's head (~1.65 m), a lit ghost's floor shadow stretches **all the way to the wall** (clipped by stone pillars and walls).
- **Simple geometric pin rule:** planting the blade (`E`) inside the ghost's floor shadow pins it. While pinned, **the ghost must stay on the segment between the lantern `L` and the blade `B`** (keeping clearance from both). Walking around the blade with the lantern rotates the ray `B -> L` and **swings the ghost around the blade** like a tether (into puddles, copper reflections, or against stone).
- **Fair break-free rules:** because a wall-reaching shadow is easy to reach, a pin is never an infinite stunlock:
  1. Breaking sight between lantern and ghost (stone pillar, closing the shutter `Space`, or losing the lantern flame) immediately frees the ghost.
  2. While pinned, the ghost actively **strains** toward the nearest stone shadow or pulls along the tether, building visible tension on the shadow sinew. After **3.2 s** of strain (faster when dragged hard against stone), it **snaps free** and knocks the blade loose — and it also counter-attacks (hurls a ball, then wails if held near max strain) after 1.9 s, so the hunter cannot stall safely for free.
  3. Taking a clean slit cut while pinned carves a wider taut scar (1.85x width, 1.45x cut) and lets the ghost wrench free on impact with a brief stagger (one planned combo per pin).

### Stage 3 — Chaos probe: one moth and the Küster (`--stage=3`)
Same 14 by 9 m cellar, no turn-taking queue, full friendly fire between rules:
- **One Moth (laser-pointer rule):** chases the **brightest visible light spot** — a fresh reflected slit hotspot on copper, brass or armour beats a placed lantern, which beats a carried lantern.
  - Airborne moths evade plain direct 0-bounce slits; closing the shutter (`Space`), slamming into a pillar, or crashing into the Küster drops the moth to the floor (`Stunned`), where any slit or sabre cut finishes it (banked/hot slits also damage it in flight).
  - If the moth dives into the **Küster** (drawn by a reflected beam hotspot off his chest plate or steered across him), it **drains his hood light, cancels his blow, and staggers him**.
- **Armoured Küster (health = plates + inner light, no bar):**
  - **Duty:** if the lantern is placed on the floor (`Q`), he actively marches to snuff it with his smoking bell — dangerous and baitable.
  - **Polished armour as a live mirror:** a direct (0-bounce) front slit **always reflects off his chest plate** instead of hurting him — you can bounce light off *him* to laser-point the moth into his face.
  - **Stripping plates (3 plates total):** a **2-bounce white-hot slit**, a **1-bounce flat-mirror bank shot** (brass plate, planted blade, or a previously dropped plate), a **copper/flank slit while staggered/stuck/pinned**, or a **sabre cut while exposed** rips off a plate. Each stripped plate drops onto the floor as a **new flat mirror segment** (`DroppedPlate`) that future slits can bounce off.
  - **Bell-charge & stuck pole:** he charges into sweeping blows at mid-range; his side swings stop against pillars and copper boilers and stick for 1.85 s; cutting across the shaft severs his pole, permanently shortening his reach from 2.55 m to 1.45 m.
  - **Shadow pinning:** works on him too — swinging him around the blade pulls his back open or slams him into stone.
  - Once all three plates are gone and his exposed inner blue glow is cut/extinguished, he collapses peacefully.

## What must be true

### Simulation & bot bars (200 fights per practice player)
1. **No one-button victory:** `OnlyCuts` and `NoShadow` win **at most 35 %** in Stage 1 (and `OnlyCuts` **at most 35 %** in Stage 3).
2. **Varied play wins cleanly:** `Varied` wins **65 to 90 %** in Stages 1, 2 and 3; a slower player with mistakes (`Slow`) wins **40 to 75 %**.
3. **New mechanics matter:**
   - Stage 1: using reflections improves win rate by at least **15 points** over `NoMirror`.
   - Stage 2: a player that plays for shadow pins (`PinFocus`) lands a pin in at least **50 %** of fights; `OnlyPin` (pinning without follow-up) wins **at most 35 %**.
   - Stage 3: in at least **50 %** of varied chaos fights, a real **friendly-fire or armour-mirror event** occurs (moth disrupts Küster, slit bounces off Küster or a dropped plate, or Küster snuffs/chases placed lantern).
4. **Determinism & invariants:** identical seed + inputs reproduce bit-for-bit; pinned ghosts always stay between lantern and blade; lantern relight always takes 1.0 s of sparking after walking back.

### Human feel bars (judged by Harmen in Windows build)
1. **Toy test (`--sandbox`):** playing with placed lantern shadows, two-height curbs, and 2-bounce reflections is fun before any enemy appears.
2. **Grin test:** at least two unscripted physical surprises in the first 5 minutes (splitting around a pillar, swinging a pinned ghost, laser-pointing the moth into the Küster, bouncing a slit off the Küster's own dropped plate).
3. **Readability in `Eye.Low`:** dust preview lines, gentle camera lift on ring/placed lantern, floor shadows and shadow sinew read clearly without HUD arrows.

## What stops it

- Bank-shot aiming in `Eye.Low` feels clumsy even with the dust preview and camera lift.
- Placing the lantern (`Q`) or pinning shadows (`E`) feels like busywork rather than something you reach for eagerly.
- Stage 3 feels unfair or unreadable rather than mischievous.

## What was built, and what was measured

### Code & scene layout
- **Deterministic 60 Hz core (`src/LanternLane.Vigil.Core/Boiler/`):** `BoilerTypes.cs`, `BoilerFight.cs`, `BoilerFight.Ghost.cs`, `BoilerFight.Chaos.cs`, `BoilerBots.cs`.
- **3D Godot scene (`src/LanternLane.Vigil.Godot/Room3D/Boiler/`):** `BoilerRoom.tscn`, `BoilerRoom.cs`, `BoilerPlace.cs`, `BoilerActors3D.cs`, `BoilerEffects.cs`, `BoilerMenu.cs` (routed from `DuelRoom3D.cs` via `--boiler3d`, plus `Kessel3D.bat` in Windows export).
- **Unit, invariant, determinism & trial suite (`tests/LanternLane.Vigil.Core.Tests/BoilerFightTests.cs`):** 11 invariant/rule tests + 3 statistical 200-fight trials.

### Measured 200-fight trial results

Command:
```bash
dotnet test tests/LanternLane.Vigil.Core.Tests/LanternLane.Vigil.Core.Tests.csproj -c Release \
  --filter "FullyQualifiedName~BoilerFightTests|FullyQualifiedName~ShutterTests" \
  --logger "console;verbosity=detailed"
```

Result: **32 / 32 passed** (14 `BoilerFightTests` + 18 existing `ShutterTests`, zero regressions).

| Stage | Practice player | Win rate (200 fights) | Key mechanic telemetry | Target bar |
|---|---|---:|---|---|
| **Stage 1** (Light Billiards 2.0) | `Varied` | **72.5 %** | Bank hits 100.0 %, magnetic splits 65.5 % | 65–90 % (pass) |
| Stage 1 | `Slow` | **51.0 %** | Reaction 0.50 s, scatter 0.36 m | 40–75 % (pass) |
| Stage 1 | `OnlyCuts` | **6.5 %** | Direct slits only | <= 35 % (pass) |
| Stage 1 | `NoMirror` | **39.5 %** | `Varied` leads by **+33.0 pts** | >= +15 pts (pass) |
| Stage 1 | `NoShadow` | **30.5 %** | Never uses shutter shield | <= 35 % (pass) |
| **Stage 2** (Shadow Pinning) | `Varied` | **72.0 %** | Pins landed 9.5 % (Reel punish + billiards) | 65–90 % (pass) |
| Stage 2 | `Slow` | **56.0 %** | Reaction 0.50 s, scatter 0.36 m | 40–75 % (pass) |
| Stage 2 | `PinFocus` | **40.0 %** | Pins landed **77.5 %** | >= 50 % pins (pass) |
| Stage 2 | `OnlyPin` | **0.0 %** | Pins landed **93.0 %** (no follow-up cuts) | <= 35 % wins (pass) |
| **Stage 3** (1 Moth + Küster) | `Varied` | **89.5 %** | Friendly/armour-mirror **100.0 %**, banks 99.5 % | 65–90 %, >= 50 % friendly (pass) |
| Stage 3 | `Slow` | **46.5 %** | Reaction 0.50 s, scatter 0.36 m | 40–75 % (pass) |
| Stage 3 | `OnlyCuts` | **3.5 %** | Direct slits bounce off breastplate / miss moth | <= 35 % (pass) |

### Invariants verified by unit tests
- Carried lantern (1.15 m) shines over 0.46 m low curbs; placed floor lantern (0.22 m) is blocked by them.
- Placed lantern makes the hunter cast a live moving body shadow (`HunterBodyShadow`).
- Placed lantern cannot be summoned remotely; picking it up requires walking into range (`Q`), and an extinguished lantern requires **1.0 s** of striking sparks before casting light again.
- `E` (blade) and `Q` (lantern) operate completely independently.
- Shutter wedge (`Space`) freezes ghost projectiles in place and releases them when opened.
- Clean center cut splits the Boiler Ghost into two magnetic halves that reunite after 3.2 s.
- 2-bounce slits escalate to `Hot` (white-hot).
- Wall-reaching ghost shadow extends to the cellar wall; pinning keeps the ghost strictly on the segment between lantern `L` and blade `B` while orbiting `B` swings it around `B`, and un-cut pins break free cleanly at max strain.
- Stage 3 direct 0-bounce front shots reflect off the Küster's breastplate (without stripping it) and spawn a laser-pointer hotspot that draws the moth into staggering him; stripped plates drop onto the floor as live flat mirrors (`DroppedPlate`); identical seeds reproduce Stage 3 bit-for-bit.

### Godot 4.8 runtime verification (Linux standalone binary)
- **Headless 3D smoke tests** (`--headless --audio-driver Dummy --path src/LanternLane.Vigil.Godot res://Room3D/DuelRoom3D.tscn -- --boiler3d --stage=1..3 --seed=5 --smoke=...`):
  - Stage 1 (`LightBilliard`): `SMOKE_OK boiler3d stage=LightBilliard won=True lost=False time=3.9 banks=2 pins=0 friendly=0`
  - Stage 2 (`ShadowPin`): `SMOKE_OK boiler3d stage=ShadowPin won=True lost=False time=3.9 banks=2 pins=0 friendly=0`
  - Stage 3 (`Chaos`): `SMOKE_OK boiler3d stage=Chaos won=False lost=True time=11.3 banks=2 pins=0 friendly=2`
  - Zero `ERROR` or `Exception` lines in any smoke log.
- **3D OpenGL3 software screenshots** (`LIBGL_ALWAYS_SOFTWARE=1 xvfb-run ... --rendering-driver opengl3 --audio-driver Dummy ... --boiler3d ... --shot=...`) rendered and visually inspected across Stages 0–3 with zero `SHADER ERROR` or `Exception` entries. Visual inspection caught and resolved foreground obstacle occlusion (wired `Surfaces.Everywhere("figures", ...)` cutaway on copper/brass/stone and trimmed foreground heights), floor decal z-clipping over Voronoi slabs, SE brass plate backface readability, north buttress/furnace grate layering, and wall-reaching shadow violet rim contrast.
- **Remaining human feel verification (Windows build, `Kessel3D.bat`):** interactive controls, aiming feel, sandbox toy test, and grin test remain to be judged live by Harmen.
