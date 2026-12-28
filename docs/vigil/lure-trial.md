# Trial: luring the Küster with light

Written before any code of it. The idea "one house, one ghost, one evening" says: every puzzle teaches something about one ghost, and the last fight uses it.
This is the smallest piece of it that can be played: the dining room, and the first step of the fight in the cellar. The question: **is it fun to lure him with light?**

Start: `Koeder.bat`, or `-- --lure`.

## The rules

One rule for the ghost: **he goes to the nearest light that falls on his face, and puts it out.** Nothing else interests him, not even the hunter.

- The lantern is carried or stands on the floor, and its shutter is open or closed. Closed it gives no light, and he walks past.
- Light is exact. A screen throws a real shadow, and whoever stands in it does not see the lamp. The picture and the rule use the same lines, so the shadow on the
  wall shows what he can see.
- He is slow. Every blow of his has a long preparation, and it never changes.
- **Dining room:** the door stays open only as long as its lamp has burned for nine seconds without a break. He puts that lamp out. In the corner one lamp still
  burns, because a screen stands before it. A second screen has wheels. Nobody can lose here: whoever has lost the flame fetches it from the hidden lamp.
- A short cut like in a comic leads to the cellar.
- **Cellar:** a bell in the middle, its rope four steps beside it. If it rings above him, he kneels, and the hunter can strike his back; the iron is in front.
  In the dark a ghost cannot be hit, so the lantern has to be still burning. Three times three blows and the first step is won. If he puts out the lantern three times,
  it is lost. In the second and third round a lamp in the cellar lights itself and draws him too.
- Without the bell it also works, only slower: step through his blow, strike his back once, get out of the way when he whirls round.

The hunter gets a look of their own: a night watch with a hood, a short cape and a large lantern.

## What must be true

200 games for each practice player.

1. Whoever lures with a used player's reaction wins the cellar in 80 to 97 % of the games, a slow beginner in 45 to 80 %. This is a calm fight, so it may be easier than others.
2. Only striking, only ringing without a light, or only waiting in the dark wins at most 10 %. The way without the bell wins, but takes at least one and a half times as long.
3. The dining room cannot be solved by lighting the lamp and waiting. The screen solves it, and so does luring him away.
4. In every picture one can tell the hunter, him, the bell, the rope and what E will do.

## What stops it

- Harmen says that waiting for him to come is boring, or that every round feels the same.
- The screen in the dining room is not found without being told.
- Then the idea page needs another main rule, not more rooms.

## What was built, and what was measured

200 games for each practice player, before anybody has played it:

| Player | Wins | Time | Goal |
|---|---|---|---|
| lures and rings, used | 97 % | 37 s | 80 to 97 % |
| lures and rings, slow, a fifth not noticed | 72 % | 44 s | 45 to 80 % |
| without the bell: steps through his blow and strikes once | 24 % | 53 s | wins, but 1.5 times as long |
| puts the lantern down anywhere and strikes while he puts it out | 0 % | | none set |
| only strikes, only rings, or strikes in the dark | 0 % | | at most 10 % |
| dining room: hides the lamp behind the screen | 100 % | 15 s | solves it |
| dining room: lures him away and runs back | 73 % | 61 s | solves it |
| dining room: lights the lamp and waits | 0 % | | does not solve it |

- **Goal 2 is only nearly met:** the way without the bell takes 1.4 times as long, not 1.5. It is also hard for a practice player, which strikes twelve times in a row.
- The first plan had 18 blows without the bell; nobody won that way, so it is twelve now.
- The door first needed twelve seconds. Luring him away then never worked, so it needs nine.
- A lamp that has just been put out smokes for three seconds. Before that, whoever kept lighting it stood beside him and won.
- The used player is at the upper edge of the goal. If the fight is too easy, the first thing to change is how long he takes to put out a light (1.7 s).

Choices on the way: the step helps past his pole, unlike the vault in the staff fight, because on one line there is no other way round him. In the cellar the Küster keeps away
from the bell by himself; only a light brings him there. The page of a comic takes 1.75 seconds, and any key shortens it.

## Not known yet

- Whether it is fun, and whether the screen is found without a hint.
- How it runs on a real graphics card.
- The Küster does not learn yet. That is the second step of the fight and not part of this trial.
- The check "Windows Vigil Build" does not start this scene, because changes to the workflow are decided elsewhere. `-- --lure --smoke=<file>` is there for it.
