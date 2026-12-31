# Trial B — The 3-Room Soulslite Loop (`--loop` / `Rundgang.bat`)

Built on `feat/vigil-clash-abc` after Trial A.

## Goal

Turn the standalone boiler-cellar duel into a tight, interconnected **3-room Soulslite vertical slice** with checkpoint pacing, fast regular enemies, a real elevation change, the full Armoured Guard boss duel, and a classic shortcut gate looping straight back to the starting lantern brazier.

## Rooms

1. **Porch (Room 0, `1.4..13.8 m`):** Rainy gothic exterior using layered painted silhouettes (`belfry_storm_skyline`, `ori_viaduct_far`, `ori_cloister_mid`, `ribbon_cobble_moss`, `prop_streetlamp`).
   - **Checkpoint Lantern Brazier (`x = 5.6 m`):** Auto-lights on first approach; pressing `E` near it refills HP and lantern gulps and respawns regular Dining Hall foes.
   - **Locked Iron Shortcut Gate (`x = 2.4 m`):** Locked from the Porch side until the Boiler Cellar boss falls; afterwards opens straight between Porch and Cellar.
2. **Dining Hall (Room 1, `1.2..16.8 m`):** Tall Gothic interior (`dining_wall.png`) with 3 slanted moonlight shafts through the windows, chandelier, table, and a raised right gallery landing (`+0.22 m` above `x = 11.2 m`, smooth ramp `10.2..11.2 m`).
   - **Censer-Bearer (`x = 7.4 m`, `Hp = 38`):** Slow swinging censer fed into `BouncedLight`; dies in 3–4 sabre hits, 2 heavy hits, or 1 parry → riposte (`42` dmg).
   - **Cellar Hound (`x = 13.0 m`, `Hp = 28`):** Fast low-crouch leaping lunge; dies in 2–3 sabre hits or 1 parry-riposte / heavy hit.
3. **Boiler Cellar (Room 2, `1.6..14.6 m`):** Reuses the full Trial A `DeepCellar` + `ClashFight` (`guardHp = 420`). Defeating the Guard unlocks the far-right iron shortcut gate (`x >= 13.6 m`) back to Room 0's brazier.

## Stop rules (verified by `LoopWorldTests`)

- `LoopBot` clears Porch → Dining Hall (both regular foes killed) → Boiler Cellar (boss defeated) → unlocked shortcut gate back to Porch.
- Regular enemies die quickly (2–4 sabre hits or 1 parry-riposte), never feeling like 30 s mini-bosses.
- Dying in Dining Hall or Cellar respawns cleanly at Room 0's brazier with full HP and gulps, preserving `ShortcutUnlocked`.
- Identical seed produces identical loop outcome and clock.
