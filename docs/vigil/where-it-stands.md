# Vigil: where it stands

Paused on 24 December 2026, because the library comes first. Everything is merged into `feat/vigil-soulslite`; nothing half done is left on other branches.

## What can be played

Eight small teaching rooms and the choir, then the villa: yard with the ghost from the well, hall with the armoured guard, conservatory with the shade and the moths, library
from its gallery, the Küster in the hall. After his flight up the stair the villa ends: the front door leads back to the yard. By themselves: the crypt with the bell-ringer, the cellar
with the cut-out wall, the duel with exact hits (`Duell.bat`), rolling and jumping (`Rolle.bat`), the light magic (`Lichtmagie.bat`)
and the faster fight with a camera behind the hunter and armour that breaks (`Ruestung.bat`, `docs/vigil/armour-trial.md`). From the side: the staff fight (`Stabkampf2D.bat`,
`docs/vigil/side-staff-trial.md`) and the dining room with the Küster who is lured with light (`Koeder.bat`, `docs/vigil/lure-trial.md`),
and a painted hunter who bends, with a cape that can be cut (`Biegen.bat`, `docs/vigil/bend-trial.md`),
and a fast duel with sabre, parry and stance (`Zweikampf.bat`, `docs/vigil/clash-trial.md`). `docs/vigil/zip/LIESMICH.txt` says how.

## What was liked, and what was not

- Liked: experiments with mechanics that come out of algorithms, as long as they are fun; cutting an enemy's weapon if he can answer it; taking the Küster's armour apart; using pillars and coffins
  against him; light and shadow as a kind of magic; stone that breaks with a rough face; a dodge or jump without invulnerable moments.
- Not convincing: the cut-out wall as something to play with; enemies that attack all the time; levels that feel empty; figures that look like toy bricks.
- Not wanted: chasing the look of big productions, simulation for its own sake, icons and arrows as warnings of attacks.
- No word yet: whether the moths and the stuck pole are fun, and the second version of the light magic.

## Open

- The Küster learns a repeated move but not a repeated pattern: left, glare, left, glare wins 96 to 99 of 100 fights (`stuck-pole-trial.md`).
- He cuts and pulls the shortened pole for the rest of the fight. A new pole from the wall was thought of, and a coffin as a second thing to get stuck in.
- The guard in the library may be too hard; nobody but practice players has judged it.
- With more than two enemies in a room they need turns to attack; there is no such room yet.
- An enemy who stands before the hunter hides them in about one look out of twenty-five.
- Never measured on a real graphics card: pictures per second in the yard. F3 shows them.
- The villa above the stair, the chapel and the lift do not exist yet. The plan of the rooms is in `first-loop.md`.

## Where to start again

1. Play the last build once from the gate, and say which of moths, pole and light magic was fun. The next work grows from that one, not from more rooms.
2. Before a new mechanic: goals and a rule for stopping in `docs/vigil` first, then 200 fights with practice players, also with one move or one pattern repeated.
3. Before a new room: `rooms-for-the-flat-camera.md`, and a line in `VillaWayTests`.
