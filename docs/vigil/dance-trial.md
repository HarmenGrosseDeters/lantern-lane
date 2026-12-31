# Trial: 3D Geometric Sword Dance (`Schwerttanz.bat` / `--dance`)

Built on `feat/vigil-3d-dance` from `origin/feat/vigil-soulslite`.

## Goal

Test whether the exact 3D continuous swept-mesh collision from [`ExactHits`](../../src/LanternLane.Vigil.Core/Exact/ExactHits.cs) becomes a fast, readable **sword dance** when:

1. **No armour stripping / no disarming / no limping (Option B):** The Guard ("Der Wächter") keeps intact gothic iron & brass plate throughout the fight and escalates at 50% HP instead of breaking down.
2. **True 3D body-shape evasion (zero i-frames):** One evade button (`Space`) combined with orbit-relative `WASD`:
   - `Space` + `A`/`D` → **Curved Side-Slip** (shrinks shoulders edge-on and orbits around his flank; clears `Thrust` and `OverheadChop`).
   - `Space` + `S` or neutral → **Low Duck-Weave** (drops head below `1.09 m`; `HighSweep` and `HighBackhand` at `~1.37 m` pass overhead).
   - `Space` + `W` → **Vault-Hop** (lifts feet above `0.65 m`; `LowSweep` at `~0.36 m` sweeps underneath).
3. **Physical 3D blade guard & timed deflect (`RMB`):** Blocking physically checks blade intersection (`ExactHits.Clash`) and frontal guard arc. Raising the blade within `0.20 s` (with a `0.16 s` input buffer) deflects the blow, opens a Flow Counter, builds Guard posture, and increments Tempo. Holding guard takes minor chip damage (`3` normal / `6` heavy) and breaks posture into a `1.15 s` stagger.
4. **Blade-Kiss (`Graze`) & Tempo (`Takt`):** When `ExactHits.Clearance` drops below `0.28 m` passively (or `0.62 m` while actively evading), the fight triggers a crisp `Graze`, opens `0.70 s` of instant `FlowCounter` (`LMB`), and raises `Tempo` (`0 → 3`).
5. **Shove, Dodge-Kicks & Wall-Slam (`F`):**
   - Neutral `F` → **Palm/Boot Shove** (`1.05 s` cooldown): knocks Guard back (`~1.16 m`), deals `4` dmg / `14` posture, and interrupts `Ready`/`Recovery` (does NOT cancel `Windup` or committed swings).
   - `F` during or right out of `Space` evade → **Directional Dodge-Kick** (`0.45 s` cooldown; fires at `>= 58%` of the evade and keeps the evade's vertical/lateral clearance so you still dodge the blade first):
     - `SlipLeft`/`SlipRight` + `F` → **Spinning Side-Kick** (angled knockback for steering Guard into pillars, `12` dmg, `26` posture, `+8` with active `CounterWindow`).
     - `Duck` + `F` → **Rising Boot-Shove** (low-profile chest boot, `10` dmg, `24` posture, `+8` with `CounterWindow`, huge straight pushback).
     - `Hop` + `F` → **Flying Drop-Kick** (stays lifted over low sweeps, `14` dmg, `28` posture, `+8` with `CounterWindow`).
   - Landed dodge-kicks refresh `CounterWindow` (`0.50 s`) for a clean **`Space → F → LMB`** rhythm.
   - **Wall / Pillar Slam (`WallSlam`):** If a shove or kick drives Guard into an outer wall or stone pillar (`Room.Keep`), Guard takes `+12` dmg, `+36` posture, and reels for `0.65 s` (or breaks straight into `Staggered`), with a `2.6 s` poise cooldown to prevent pinball stunlocks.
6. **Multi-plane dance phrases & Phase 2 escalation:**
   - Phase 1 uses crisp 2-beat plane-changing phrases (`Thrust → HighBackhand`, `HighSweep → LowSweep`, `LowSweep → OverheadChop`, `HighSweep → OverheadChop`).
   - Phase 2 (`<= 50%` HP) speeds windups by `0.90x`, trims recovery rests, and adds 3-beat phrases.

## Controls (controller-friendly, orbit lock-on ON by default)

- `WASD` / Arrows: orbit around the Guard (`A`/`D` circle, `W`/`S` close/open distance)
- `Space` + direction: single-button 3D geometric evade (`A`/`D` slip, `S`/neutral duck, `W` hop)
- `F`: shove / boot kick; press during `Space` evade for a directional Dodge-Kick (`Space → F → LMB`)
- `LMB` tap: 3-hit combo (`QuickR → QuickL → QuickThrust`), instant `FlowCounter` after Graze/Deflect/Kick, or `Finisher` when Guard is `Staggered`
- `LMB` hold or `E`: Heavy Cleave
- `RMB`: physical 3D Blade Guard (timed raise deflects)
- `Tab` / `MMB`: toggle orbit lock-on
- `H`: toggle bars, `R`: restart, `Esc`: pause (includes Practice mode)

## Stop rules (verified by `DanceFightTests`)

- `Duck` physically clears `HighSweep` and triggers `Graze` (standing still gets hit).
- `Hop` physically clears `LowSweep` and triggers `Graze` (standing still and ducking both get hit).
- `SlipLeft`/`SlipRight` physically clear `Thrust` and `OverheadChop` and trigger `Graze` (standing still gets hit).
- Timed `Guard` deflects, adds Guard posture, and opens `FlowCounter`.
- Held `Guard` blocks until Hunter posture breaks.
- Neutral `Shove` pushes Guard back and triggers `WallSlam` when driving him into a wall or pillar.
- `Evade` + `F` chains into the matching Dodge-Kick after clearing the incoming plane.
- Same seed and inputs produce identical bit-for-bit results.
- Over 100 fights each: `Dancer` wins **60–95%**, `Slow` wins **25–65%**, and single-trick bots (`MashStrike`, `OnlyDuck`, `OnlyHop`, `OnlyGuard`, `OnlyShove`) win **0–35%**.
