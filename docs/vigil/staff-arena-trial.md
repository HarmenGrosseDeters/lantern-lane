# Trial: Quarterstaff, Speed & Parry-Charge Friendly Fire (`--staff` / `Kampfstab.bat`)

## Goal

Test a fast, kinetic, low-friction 3D action core built directly from playtest feedback on the scrapped light-billiards prototype:
- **Zero contrivance & minimal controls:** only `WASD` + **3 buttons** (`LMB`, `RMB`, `Space`).
- **Speed & momentum:** brisk movement (`6.4–7.75 m/s` scaling with Parry Charge) and a snappy Staff-Vault Dash (`Space`, `17.5 m/s`, refreshes instantly on every Parry).
- **Generous Parry → Charge → Massive Friendly-Fire Payoff:** parrying with the fighting staff (`RMB`, `0.36 s` window, zero recovery on hit) deflects fire-orbs and Aikido-deflects charging enemies directly toward the cursor, fills **Staff Charge (1–3)**, and fuels **Charged `LMB` Launches** that blast enemies at `18.5 m/s` into their own allies for multi-kill **Domino Chains** (`DOMINO x2! +CHARGE`) and **Wall Slams**.
- **Never wastes Charge, never blocks basic hits:** uncharged `LMB` always deals real damage + knockback shove; Charged `LMB` never spends Charge if it whiffs.
- **Zero mystery deaths:** every enemy attack paints a bold crimson-amber floor telegraph that flashes white-gold during the parry window, plays a distinct anticipation sound, and displays exact hit/death cause callouts on screen.

## Controls

- **`WASD` / Arrows:** Fast movement (gains speed per Staff Charge).
- **`Space`:** Staff-Vault Dash (`3.3 m` burst, i-frames, instantly refreshed by any Parry).
- **`RMB`:** Staff Parry (`0.36 s` active window; deflects orbs & Iron Chargers toward the mouse cursor, staggers Bell-Wardens, grants `+1 Staff Charge`).
- **`LMB`:** Fast staff strike & shove uncharged; **Charged Friendly-Fire Launch** when holding Charge (with subtle `19°` magnetic aim-assist toward allies along your cursor ray).
- **`0`–`3`:** Switch between Playground (`0`) and Waves `1`–`3` (`R` instant restart, `F2` high camera, `Esc` menu).

## Enemies (all attacks deal live friendly fire)

- **Iron Charger (3 HP):** Bull-horned rammer with a filling floor rush lane (`0.85 s` windup). Aikido-deflectable with `RMB`; plows through allies and crashes stunned into pillars.
- **Bell-Warden (6 HP):** Tall hooded heavy with removable steel plates and a wide `140°` `2.95 m` floor sweep (`0.95 s` windup) that bats his own allies flying for `3 HP`.
- **Censer-Slinger (2 HP):** Ranged lantern-bearer firing glowing fire-orbs (`0.90 s` sightline windup) that explode on any enemy they hit — or rocket back at `20.5 m/s` when parried.

## Verification

- **Core unit & invariant tests (`dotnet test tests/LanternLane.Vigil.Core.Tests/LanternLane.Vigil.Core.Tests.csproj -c Release --filter "FullyQualifiedName~StaffFightTests"`):** **11 / 11 passed** (0 failed, 0 warnings in `Staff*`).
- **Godot 4.8 C# build (`Debug` and `Release`):** 0 errors (0 warnings in `Staff*`).
- **Godot 4.8 Linux headless 3D smoke tests (`--staff --wave=1..3 --seed=5 --smoke=...`):**
  - Wave 1 → 3 gauntlet: `SMOKE_OK staff wave=3 won=True lost=False time=14.5 parries=3 launches=4 ff=13 ffKills=8 maxDomino=2`
  - Wave 2 → 3: `SMOKE_OK staff wave=3 won=True lost=False time=15.4 parries=5 launches=4 ff=11 ffKills=4 maxDomino=0`
  - Wave 3: `SMOKE_OK staff wave=3 won=True lost=False time=5.8 parries=3 launches=3 ff=10 ffKills=5 maxDomino=2`
  - Zero `ERROR` or `Exception` entries in any log.
- **Godot 4.8 Linux software OpenGL3 3D captures (Waves 1–3):** visually inspected with zero `SHADER ERROR` or `Exception` entries (verified bold red→white-gold floor telegraphs, golden Parry barrier, cyan Charged Launch shockwave, dark-bordered enemy HP diamonds, centered hurt/action callouts, and bottom controls strip).
