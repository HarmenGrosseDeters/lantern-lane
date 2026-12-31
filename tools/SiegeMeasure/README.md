# SiegeMeasure

Plays the siege (PR 177) with computer players and measures it. It references `LanternLane.Vigil.Core` only and changes
no game code. Definitions and predictions below were committed before the first measuring run.

## What is simulated

The loop of `SiegeRoom.StepSim` at 30 steps per second: water, one queued wall cut per step, battle, shot flights,
impacts. Two differences from the game, both because Godot is not there:

- Rubble does not fly. Each piece settles 2 s after the cut, at its own centre (a toppled tower 9.5 m along its tipping
  direction), then raises the ground and can be salvaged, with the same formulas as `SiegeRubble`.
- A wall cut is committed one step after it is queued, not when a background task happens to finish.

## The players

All start the next wave at once when the field is clear. They act at most once per **1.0 s** and see enemies as they were
**0.7 s** ago. They pay the game's prices. The upgrade window pauses the game, as in the game; every player except `idle`
picks one of the offered cards at random.

| Player | What it does |
|---|---|
| `idle` | nothing but starting waves |
| `random` | a random action of all legal ones (shoot, dig, raise, block, guard, counter-attack, either dam), aimed at a random enemy or wall block |
| `patch` | puts a stone block into a wall gap, nearest to an enemy first; nothing else |
| `topple` | shoots the foot of one of its own towers when at least 3 enemies are near where it would fall; nothing else |
| `gunner` | shoots where the most enemies will be; nothing else |
| `mixed` | patches a gap with an enemy within 40 m, else topples a tower with enemies below, else shoots like `gunner` |

The first four were asked for. `gunner` and `mixed` were added because a weak good player would make the game look
unfair, and because "is there one best trick" needs the obvious candidate.

Added **after** the first runs, because `random` did better than expected with a slow trebuchet: `guard` (only calls guards
and counter-attacks, never shoots) and `full` (`mixed` that also calls guards).

## The four measures

A game ends with victory (5 waves), defeat, or after 20 minutes of game time.

**Skill gap.** *Wave reached* is 1 to 5, or 6 for a victory. Skill gap = median wave reached of the best player divided by
that of `random`. Also reported: win rate and median seconds alive.
Prediction: at least 2.

**Tension.** *Danger* at a moment = max(share of keep health lost, share of the way the citadel district is to falling);
1 is defeat. The game is *still open* at the last moment danger is below 0.25. Reported per player: that moment as a share
of the game length, and for defeats the seconds from it to the end (warning time). A player that wins almost all or almost
none of its games has no open end at all, so the win rate is part of this measure.
Predictions: open until at least the last third; warning time at least 15 s; win rate of the good player between 10 and
90 %.

**Variety.** The share of each action in the moves of `mixed`, and what is lost when one is taken away (`mixed` without
shooting, patching or toppling), and what each single trick reaches alone.
Prediction: no action is more than half of the moves.

**Dead time.** A move *matters* if it hurts an enemy or an enemy catapult, changes the wall, or places a block or guard.
Dead time = the longest stretch inside a wave without a move of `mixed` that matters, and the share of wave time in
stretches over 10 s.
Prediction: never more than 10 s.

## Checks of the tool

Same seed and player give the same game, step for step (hash of every step). A deliberately broken setting must show:
`--free-stone` (stone never runs out) and `--harmless` (keep and citadel district are restored every step).

## Running

```
git submodule update --init
dotnet run -c Release --project tools/SiegeMeasure -- --players idle,gunner --seeds 1-10 --out results.csv
```

## Results

`results/today-seeds1-30.csv` is the game as at f56a488. `results/check-seeds101-130.csv` compares it (`base`) with the
proposed values on other valleys:

```
--set '{"Name":"C","Reload":5,"GuardCost":50,"CounterCost":150,"Batter":3}'
```

`today-seeds1-30.csv` was made while the tool grew: the players up to commit 0c6d3ba, `guard` and `full` with the guard
player's commit. A later change (a tower is remembered by its place) can shift `topple`, `mixed` and `full` slightly.
The check file is reproduced by the code as it is.

The report with the reading of these numbers: https://claude.ai/artifact/M7GhoknVrvB9hLN4EadHWs
