# Trial: the staff fight from the side, with painted layers

Written before any code of it. The staff arena (pull request 162) showed a fight that is fast and can become chaos in a good way. It needs 3D models and
animations that one person can hardly make. The question here: does the same fight work from the side, with painted, jointed figures in front of
layers that move at different speeds?

Start: `Stabkampf2D.bat`, or `-- --side`.

## What it is

- One place, a cloister at night, a little wider than the screen. Enemies come from both sides.
- Three buttons: strike, parry, vault with the staff. A parry lights the staff, up to three times. A lit blow sends an enemy flying where the mouse points.
- An enemy who flies hurts whoever he meets, and that one flies too. Blows and fire of the enemies hurt their friends as well.
- **Nobody waits in line.** Every enemy has one job:
  - the hound gets behind the hunter and leaps,
  - the guard walks up in front and sweeps low and wide,
  - the bearer keeps away, stays behind the guard and throws fire over him.
- **They see their friends fly.** Whoever is free and sees it coming in time ducks, leaps or steps aside. Whoever is busy or near does not. So the
  hunter learns to throw into a blow, not at somebody who stands and looks.
- **Fairness is in the rhythm, not in a queue.** All may prepare at the same time, but two blows never land closer together than a set time.
- No attack changes its length. No icon warns: the posture, the weapon that glows and the sound do.
- Blows count where the staff or the halberd really passes. The vault has no safe moment, it helps because the blade is below.

## What must be true

1. A practice player who does everything, with the reaction of a used player, wins 65 to 90 % of 200 fights. The slow beginner wins 25 to 60 %.
2. One thing again and again (only strike, only parry, only vault and strike, never launch) wins at most 40 %.
3. At least a third of all enemies fall because of other enemies when the good practice player plays. Otherwise the main idea is not worth its rules.
4. One can always tell the hunter, the enemies and their weapons from the background.

## What stops it

- It is less fun than the arena in 3D. Then the arena goes on and this ends.
- From two sides only, the fight becomes "left, right, left, right".
- The painted figures look like paper that is pushed around, even after one round of work on them.

## What was built, and what was measured

200 fights for each practice player, before anybody has played it:

| Player | Wins | Goal |
|---|---|---|
| does everything, used | 88 % | 65 to 90 % |
| does everything, slow, a quarter not noticed | 54 % | 25 to 60 % |
| only strikes | 1 % | at most 40 % |
| only parries | 0 % | at most 40 % |
| parries until the staff is lit, then strikes | 2 % | at most 40 % |
| vaults and strikes | 26 % | at most 40 % |
| runs to and fro and strikes | 1 % | at most 40 % |
| does everything, but throws without looking where | 86 % | none set |

- 59 % of the enemies fall because of other enemies when the good player plays (goal: a third).
- 3 % of the blows come less than a quarter second after another one.
- A won fight lasts about 25 seconds for the practice player. People will need longer.
- **Weak point:** aiming the throw hardly matters for winning (86 against 88 %). On one line, almost every throw meets somebody. If that also feels so to a
  person, the next step is a second height in the place, such as a gallery, and not more enemies.

Choices on the way: a common blow does not stop somebody who has begun his own, and the second blow in a row sends him back out of reach. Before that,
striking alone won every fight. The hound always needs the same time from the jump to the bite, from near and from far.

## Not known yet

- Whether it is fun, and whether it is more fun than the arena in 3D.
- How the mouse feels, and how fast it runs on a real graphics card.
- The figures are one painting each, seen from one side. They do not turn, they are mirrored.
- The check "Windows Vigil Build" does not start this scene, because changes to the workflow are decided elsewhere. `-- --side --smoke=<file>` is there for it.
