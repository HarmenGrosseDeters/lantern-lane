# Trial C — "Stolen Flame" Lantern Rally & Clockwork Halberd Stance

Built on `feat/vigil-clash-abc` after Trials A and B.

## Goal

Add two high-leverage Soulslite mechanics that use **zero extra HUD bars** and keep the core 4-button rhythm intact:

1. **Stolen Flame (Bloodborne-style Lantern Rally):**
   - Taking a direct hit (`Hurt` / `Rammed`) hits `1.22x` harder upfront (flame-rip bite) and, if the lantern was lit, scatters glowing amber flame motes onto the enemy (`RallyPool = min(dmg * 0.32, missingHp)`, `RallyTimer = 2.5 s`) while visibly dimming the Hunter's lantern in the room (`LanternGlow = 0.45`). Taking another hit before reclaiming snuffs the loose ember (`RallyPool = 0`, `LanternGlow = 0.40`).
   - Landing a clean counter before the ember fades pulls the stolen flame back into the lantern, restoring HP (Sabre / Halberd: `Hit +4/+7`, `Riposte +8/+10`, `HeavyHit +10/+13`, `Finished +16`, `Parried +4/+6` and `+0.6 s`, `Deflected +7/+9`) and flaring the lantern bright (`LanternGlow = 1.55`).
   - Passive gulp healing shifts from `45` → `38` so aggressive rally play replaces a slice of passive healing without breaking duel balance bands.
2. **Clockwork Halberd Stance (`Q` / `Tab` toggle):**
   - Shares the exact same `LMB` / hold-`LMB` / `RMB` / `Space` layout alongside the Sabre.
   - `1.45 m` reach (`bladeScale = 1.45`), heavier polearm swings (`Sweep1 13/8, Free 0.37`, `Sweep2 15/10, Free 0.39`, `Lunge 20/13, Free 0.43`, `Crush 42/34, Free 0.46`, `Riposte 20/12, Free 0.32`, `Finish 72/0`), tighter parry window (`0.14 s` vs Sabre `0.17 s`), dedicated `HalberdMoves.Heal` clip for ground clearance, `0.12 s` charge apex, `0.10 s` opening feint cancel, and copper-gold blade smears.
   - Works in both `--clash` (`Zweikampf.bat`) and `--loop` (`Rundgang.bat`).

## Stop rules (verified by `ClashFightTests` & `LoopWorldTests`)

- Sabre `Good` wins **65–90%**, `Slow` wins **20–50%**, all 8 single-trick habits win **0–40%**.
- Halberd `Good` wins **65–90%**, `OnlyStrike` & `OnlyHeavy` win **0–40%**.
- All Halberd clips obey `Hand < 0.45 m`, `Hip < 0.20 m`, blade `Tip.y > -0.12 m` at `1.45 m` length, and zero foot sliding.
- Stolen Flame recovers HP on counter and expires cleanly if ignored.
- Weapon toggle is deterministic and never leaks to the Guard's `Mind` before `Mind.Late`.
