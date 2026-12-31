# Trial: a fast duel with a sabre, parries and an enemy who watches

Written before any code of it. The mechanics of the last trials (throwing, luring, cutting the cape) did not hold. So this one goes back to the ground:
a traditional sword fight that feels good. One hunter, one enemy, one place, the painted look. Nothing new has to be proved about light or cutting.

Start: `Zweikampf.bat`, or `-- --clash`.

## What it is

- **Three strikes in a row**, a **heavy strike** when the button is held, **guard and parry** on the other button, a **dodge** with a short safe moment, and two gulps of light to heal.
- **Parry:** the guard goes up at once. If a blow lands in its first moment it is thrown back, costs nothing, and shakes the enemy's stance. Later it is only a guard, which holds, but shakes
  the hunter's own stance.
- **Stance:** both have one. When the enemy's breaks he is open for one great blow. It comes back when he is left in peace, so standing back is not free.
- **Blows are where the blade is.** Movements are part of the rules, in `Vigil.Core/Clash`, and the picture draws the same ones. A blow hits when the painted blade passes through the body.
- **Fast, but not hectic** (the staff fight was): one enemy, strings with an end, a breath after each, and no movement of the enemy that lands less than 0.4 seconds after it can be seen,
  except the later blows of a string he has already begun.

## An enemy who is not stupid and does not cheat

He never sees a key. His eyes get a picture of the fight that is **a quarter of a second old**: where the hunter is, and the posture the hunter is in. Everything he decides comes from that.

- He **guards by expectation**, not by reaction: the first strike is too fast to be seen, the second and third are not.
- He **remembers habits** and forgets them slowly: does the hunter parry, step back, go through him, guard for long, strike after every string? Each habit makes the answer to it more likely,
  never certain.
- He **varies his strings**: the same first blow can be followed by a quick one, a held one, or nothing.
- He **makes mistakes**, and gets tired of attacking.

A test proves it: two fights that are the same until some step, and different keys from there on. He must do exactly the same for the whole time that his eyes need.

## Movements

Every movement is a list of poses with its own timing: a wind-up against the direction, a blow that is much faster than the wind-up, a little too far, and a slow way back. The weight goes over the
feet, the shoulders turn with the blow, and the feet stand still on the ground while they carry. From one movement to the next the figure goes on with the speed it had, so nothing jumps.

## What must be true

1. A practice player who does everything with a normal reaction wins 65 to 90 % of 200 fights. The slow beginner wins 20 to 50 %.
2. One thing again and again wins at most 40 %: only strikes, only heavy strikes, only guard, only dodging back, only dodging through, dodging left and right in turn.
3. The enemy never answers sooner than his eyes allow (the test above).
4. In every picture both figures and both blades can be told from the background, and no foot slides while it carries.

## What stops it

- It is quick but not fun even after one round of work on feel (pause at a hit, sound, reach). Then a plain sword fight is not what carries Vigil.
- The movements still look like paper. Then the way of making them must change (recorded movements), not the numbers.

## What was built, and what was measured

All goals are met with practice players, 1000 fights for each habit:

| Practice player | wins |
| --- | --- |
| does everything, normal reaction | 84 % |
| slow beginner | 48 % |
| strikes and parries only | 64 % |
| strikes only | 4 % |
| heavy strikes only | 0 % |
| guards only | 0 % |
| dodges back and strikes | 13 % |
| dodges through and strikes | 36 % |
| dodges back and through in turn | 0 % |
| hammers the guard button | 0 % |
| waits for the third strike only | 1 % |

A won fight takes about half a minute. The third row has no limit: parrying well is what the fight is about.

Rules that came from measuring:

- The moment for a parry is 0.17 seconds. It shrinks when the button is hammered.
- A second dodge soon after the first is safe for a shorter time. Without that, dodging through him again and again won too often.
- The guard does not stand still for a third strike in the open, and strikes back out of his cover.

The tests in `ClashFightTests` hold the balance, the eyes that are a quarter of a second old, feet that do not slide, and joints that do not jump.

## After Harmen's first round

The movements, the difficulty and the feel of the fight were liked. The way the weapons were held and the transition to the background were not. Changed, without touching the rules:

- The fist turns with the grip as far as a wrist bends, and never jumps. The sabre and the lower arm lie in front of the cape.
- The long sword has a grip for two fists, and both close around it. The guessed parts at his belt and his far arm are painted anew.
- The mist ended in a straight edge at the feet. Now it thins out on both sides of them. Each foot has a shadow, and the rim of light around the figures is quiet.

## Not known yet

- How the parry feels with a real mouse and a real screen, which add some delay.
- Speed on a real graphics card.
