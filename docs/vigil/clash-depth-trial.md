# Trial A — Combat Juice, Diegetic Mind Tells & Pure-2D Craft

Built on `feat/vigil-soulslite` (`--clash` / `Zweikampf.bat`).

## Goal

Make every moment of the Armoured Guard duel feel sharper, more readable without HUD arrows or warning icons, and more physical in the vaulted cellar — while keeping the character art 100% pure painted 2D (`ClashFigure` + `figure.gdshader` + `ClothView` + `SideSparks`).

## What is tried

1. **Diegetic `Mind` tells (zero HUD icons):** `Mind` exposes `LearnedHabit` (`Custom?`) when it crosses the recognition threshold, triggering a habit-specific body, audio, and light tell:
   - `Parries` — metallic blade scrape + cool white hilt glint.
   - `GoesThrough` — boot-plant dust burst + heavy clank + quick blue-white visor flare.
   - `Guards` — intense cyan visor flare + heavy plate ring (feeding `BouncedLight`).
   - `GoesBack` — forward dust puff + low chain rattle.
   - `Greedy` — sharp double latch click + crisp guard sparks.
2. **Escalating chain parry & Parry-Riposte:** Consecutive parries within `2.8 s` pitch up the steel ring, widen sparks, and add stance shock (up to `+12`). Pressing `LMB` immediately after a parry fires `HunterMoves.Riposte`, a fast counter-cut.
3. **Forward-dash deflection on unblockable `Ram`:** A deliberate first forward dash directly into the Guard's unblockable shoulder ram triggers a `Deflected` sabre check (`22` stance shock, brief opening, dramatic spark arc) using the same `Space` key.
4. **Room as co-fighter:**
   - **Wall / boiler / furnace slam:** Heavy hits, breaks, deflections, and finishers driving the Guard into the left copper boiler (`x <= Left + 1.35`) or right furnace pillars (`x >= Right - 1.35`) trigger `Slammed` with distinct boiler-boom or stone-crunch sound, vault grit, and extra stance shock.
   - **Destructible cellar props:** Two wooden crates and two iron-hooped barrels along the cellar corridor shatter on heavy hits, slams, leaps, and heavy guard blows into persistent debris rubble with flying splinters and dust billowing into `BouncedLight`.
5. **Pure-2D visual polish:**
   - `figure.gdshader` directional metallic steel specular (`steel` uniform) so armour plates and blades glint sharply in lantern and furnace light while cloth stays matte.
   - `SideSparks` two-band painted crescent blade smears (soft inner wash + bright leading rim) whose newest edge feeds fleeting light into `BouncedLight`.
   - Snappier 2D turn-around (`dt * 28`, minimum width `0.62`) and stronger cloth wind kicks on turns, dashes, and parries.

## Stop rules (verified by `ClashFightTests`)

- `ClashHabit.Good` wins **65–90%**, `ClashHabit.Slow` wins **20–50%** (200 parallel fights).
- All 8 single-trick habits win **0–40%**.
- `Mind.Late = 15` (250 ms) vision delay preserved: `The_guard_never_answers_a_key` passes with `compared > 1000` and `later > 10`.
- Zero foot sliding when planted, `Hand` step `< 0.45 m`, `Hip` step `< 0.20 m`, blade `Tip.y > -0.12 m`.
- Strict determinism for the same seed and keys.
- No 3D puppet extrusion and no floating warning icons.
