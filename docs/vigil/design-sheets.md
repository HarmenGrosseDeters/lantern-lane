# Vigil: design sheets for ghosts and rooms

For everybody who builds a ghost or a room for the new fight (`LanternLane.Vigil.Core/Duel`). The verger, the lurker and the choir are
built; their numbers are the ones in the code. The other ghosts and four rooms are **designs**: their numbers are starting
values, and the practice players below decide whether they stay.

Pictures and [`rooms.json`](rooms.json) come from `tools/vigil/design_sheets.py`. All lengths in metres, times in seconds, x to the
east, y to the north. Angles are counted from where the ghost looks, positive to its left.

## What every fight is made of

| Tool of the hunter | Numbers | What it does |
|---|---|---|
| Strike | reach 1.80, arc 120°, wind-up 0.10, active 0.10, recovery 0.17, 7 damage | bounces off plate |
| Drawn cut | up to 2.5 from the hunter, wind-up 0.14, active 0.07, recovery 0.42, up to 17 damage | parts plate, stone, glass and cords exactly along the stroke; without a drawn stroke it has 60 % force. A stroke that passes within 1.35 of a ghost is drawn across it (`Pulled`). When more than 0.15 m² of plate falls, the ghost reels for 1.5, at most every 10 |
| Dodge | 0.24, safe for the first 0.20, rest 0.30 | |
| Glare | bright for 0.14 of 0.62, then dark; cone of 64°, reach 5 from the lantern | blinds whoever strikes within 0.10 or is striking, if the cone reaches it and no stone is between (`GlareCone`, the drawn cone is the one that counts). The blow breaks off, the ghost covers its eyes for 0.20 and then stands open for 1.15. If it expected the glare, it shields its eyes and nothing opens. A glare for nothing leaves the hunter in the dark until 0.62 |
| Lantern | stands 0.45 in front of the hunter at height 0.95; stone throws exact shadows | a ghost in the dark cannot be touched; the edge of a shadow is a wall for armoured ghosts; the shutter makes everything dark |
| Flash | three good glares charge the lantern (it begins with one); closing it for less than 0.25 lets the flash out; reach 7, dazzles for 1.8; then the lantern burns low for 5 | breaks off any blow of whoever stands in the light, plate or not; blows do not count double; a lurker leaps from anywhere while the lantern is low |
| Sneaking | with the lantern closed 2.4 per second, unheard | opened after at least 0.8 and within 3.4 of a ghost that is searching, it opens like after a glare, once in 10; with a full charge it is dazzled for 3.1 instead. Only if two of the last three answers to its blows differed: whoever always does the same frightens nobody, and what happens in the dark does not count as an answer |
| Salt | 17 of line, comes back with 2 per second, lies 12; whoever lets go within 1.6 of its end goes on with it | a closed ring (0.8 to 24 m²) holds ghosts; below 3.5 m² it has full force; walls and pillars count as part of the ring |

A ghost that is held or stunned takes double damage. The hunter has 100 health, radius 0.34, and walks 4.3 per second.

### Rules for every ghost

1. **One idea.** It asks a question that none of the others asks, and the answer uses cutting, light or salt.
2. **The outline tells the attack** before any mark on the floor does. Two attacks never start from the same pose.
3. **Every attack has two answers**, and one of them is not the dodge.
4. The direction is fixed 0.18 before the blow. Only one ghost attacks at a time, and 0.42 pass between two attacks.
5. It learns: two equal answers (walking out of the way counts as dodging to that side) out of the last three, and it uses the attack named under "against" and shows it with amber eyes.
6. **What is marked is what is hit**: the blow covers the marked ground, seen from where the ghost stands, and does not reach through stone
   (`DuelSimulation.Swing`). Only the blow down does, because it breaks the stone.
7. Nobody stands inside a ghost: closer than 0.34 plus 0.7 of its radius the hunter is pushed out. Only a dodge goes through.
8. The player always gets a sign of what it can do *before* it does it for the first time.

### When is it done?

Run with `DuelBots`, 60 fights each. The new ghost fights alone in its own room:

```csharp
var room = DuelRoom.FromJson(File.ReadAllText("docs/vigil/rooms.json"), "crypt");
DuelBots.Play(bot, seed, fight: s => new DuelSimulation(room, s, new[] { DuelGhost.Warden(room.Warden, room.Hunter) })); // your ghost here
```

First steps for a new ghost: a value in `GhostKind`, a `Step...` method beside `StepWarden`, and, where the table under "against" names something
that is not a dodge or a glare (keeping your distance, standing behind a pillar), a new value in `Habit` that is noted in `NoteAnswer` or
`EndAttack`.


| Player | May win |
|---|---|
| standing still, only striking, only chopping | 0 of 60 |
| clinging to the ghost and cutting (`Cling(false)`) | at most 10 % |
| clinging and walking aside, no dodge, no glare (`Cling(true)`) | at most 50 % |
| the same answer every time | at most 40 % |
| adapting | 65 to 90 % |
| the one tactic the sheet names as the answer | at least 70 % |

Also needed: a test for each attack with two answers that work and standing still that fails, the same fight for the same input,
under 0.5 ms per step, a picture of every pose, and one fight played by hand with real keys.

---

## 1 The verger (built)

![The attacks of the verger and the lurker](pictures/attacks-built.png)

He puts out the lights. A sheet, a bell-shaped iron plate, and a long pole with a brass snuffer.

- **Question:** how do you get through the plate?
- **Body:** radius 0.60, health 230, 2.7 to 3.3 per second. The plate is a polygon of radius 0.76 to 0.82, open at the back over 80°. He
  turns whole plate towards you (2.3 rad per second), so walking round him alone is slow.
- **Light:** he cannot cross the edge of a shadow. A slow edge pushes him (up to 6.5 per second), a fast one swallows him. Between an edge
  and a wall he is crushed: 10 damage and 1.9 stunned, at most every 6.
- **Way out:** shut in for 1.6, he breaks the pillar that throws the shadow (wind-up 1.15). If he cannot reach it, he
  forces his way through the edge after 6. A salt line that closes to less than 135°
  of open side for longer than 0.35 makes him run for the gap.

| Attack | Pose of the wind-up | Wind-up / active / recovery | Area | Damage | Against |
|---|---|---|---|---|---|
| Sweep | pole back, level | 0.62 / 0.14 / 0.60 | 140°, reach 2.35 | 22 | |
| Late sweep | pole held high first, then back | 1.02 / 0.14 / 0.60 | 140°, reach 2.35 | 28 | glare |
| Hook left | leans left, pole across the front | 0.66 / 0.14 / 0.60 | 120° around +62°, reach 2.65 | 22 | dodging to his left |
| Hook right | leans right, pole trails behind | 0.66 / 0.14 / 0.60 | 120° around -62°, reach 2.65 | 22 | dodging to his right |
| Blow down | stretches up, pole behind the head | 0.78 / 0.12 / 0.85 | 0.9 wide, 3.4 long, breaks pillars | 30 | stepping back |

### Stones he throws (built)

A broken pillar is no longer only lost cover: the verger throws what lies about. Rules: `Duel/DuelSimulation.Stones.cs`, display: `Room3D/ThrownStones.cs`.

- **Question:** what do you do when standing far away is no longer safe?
- **Blocks:** radius 0.34. A bite leaves one, the fall two more. They stop nobody and throw no shadow. Each can be
  thrown once, and he only goes for blocks that lie in the light.
- **When:** the hunter has been more than 3.4 away for 0.8 and a block lies within 4.5 of him. If none does, he breaks one out of the nearest pillar
  himself. Also without that, at most every 5, once he has lost a quarter of his health and fights alone. Never while another ghost attacks or during lessons.
- **On the way he fades** and the blade goes through him; with the block over his head he is solid again. Without that every fetch was a free hit, and players
  with a single answer won 50 to 87 % of their fights. He gives up after 3.5 seconds, or when the hunter comes within 2.2 (not when he is angry).

| Attack | Pose of the wind-up | Wind-up / flight / recovery | Area | Damage | Against |
|---|---|---|---|---|---|
| Throw | bends down, heaves the block over his head, leans back | 1.10 / 0.45 / 0.50 | circle of 0.90 where it lands, 1.2 to 11 away | 26 | keeping away; lands 0.9 to the side you usually dodge to |

- **Sign:** from 0.45 of the wind-up the block hangs over his head with a rim of cold light, and its shadow lies on the floor where it will land. The shadow follows
  the hunter and what they are walking towards (at most 1.2 ahead). It stands still 0.18 before the block leaves his hands.
- **Answers:**
  1. Dodge or change direction once the shadow stands still. Walking straight on does not help: he aims ahead.
  2. Stand behind a pillar. The block hits it like a heavy blow: the first one bites, the second fells it, and that leaves new blocks.
     The last two pillars of a room never fall (`PillarsThatHold`): they crack and lose a block with every blow, his or the hunter's. In a room that
     begins with one or two, they do fall.
  3. Glare while the block hangs over his head, from at most 5 away. He drops it on himself: 12 damage, 1.6 open.
  4. Come close before he has it. He lets it lie, unless he is angry.
- **If the hunter does what he expected** and gets away with it, he recovers in half the time. That holds for all his blows.

Measured, 100 fights each (the late player `Newcomer` as well):

| Player | Wins | Bar |
|---|---|---|
| one answer to everything (left, right, back, glare) | 29, 31, 36, 3 % | at most 40 % |
| keeps away and has one answer (two minutes) | up to 25 % | at most 40 % |
| adapting, with and without hiding | 78, 81 % | 65 to 90 % |
| `Newcomer` | 69 % | at least 62 % |
| adapting, but always keeps away | 6 %, and seldom loses | none was set |

The last line is on purpose: whoever only runs is seldom hit but never gets an opening, because the openings are near him. Most fights see no throw at all
(0.2 to 0.5 for each fight of the players who stay close).

**Why two pillars hold.** The players who stay close never felled more than one (400 fights each), but those who keep away had all four down in 98 % of
fights and spent half of the time without any. A fight in a room without shadow is won in 41 % by the adapting player, throws or not, against 74 % with
all four standing; with two it is 77 %. Whoever always dodges back wins 40 % when two are down from the start (34 % otherwise).

## 2 The lurker (built)

A hunched thing on long limbs. In the dark only its eyes show.

- **Question:** where is your shadow?
- **Body:** radius 0.42, health 46, 4.4 per second in the dark, 3.3 in the light. Comes after 9 s, or when the verger has lost a fifth.
- **Behaviour:** waits in the dark behind your back, on the other side from the verger. Leans 0.45 out of the shadow before it leaps, so it can
  be hit then. Pull the shadow away from it and it hides its face for 0.75.
- **Leap:** wind-up 0.72 (0.95 when there is no shadow left), 0.42 in the air at 13 per second falling to 8.5, touches within 0.80,
  20 damage. Lies open for 1.35 in the light, 0.7 in the dark. It jumps 11° to the side you usually dodge to.
- **Answers:** a step aside, a glare, light, or a pillar cut down.

---

## 3 The bell-ringer (design)

![The ring of sound stops at pillars](pictures/enemy-bell-ringer.png)

Blind. A heavy woman of wax-coloured cloth with a hand bell as large as her head, held in both hands.

- **Question:** what can you do when dodging does not help, because the attack goes everywhere?
- **Body:** radius 0.55, health 150, 2.2 per second. No plate. Ignores light and shadow, so she can be hit in the dark too.
- **Senses:** hears steps faster than 2.6 per second within 5.5, strikes within 7, cuts within 8. She walks to the last sound. Walking slowly
  (the hunter needs a slow walk: half speed while the shutter is closed) makes no sound.
- **Sound has shadows.** The ring reaches only what she could see: use `Visibility2d` from her position, as for the lantern.

| Attack | Pose of the wind-up | Wind-up / active / recovery | Area | Damage | Against |
|---|---|---|---|---|---|
| Toll | lifts the bell over her head, cloth hangs still | 0.90 / 0.80 / 0.70 | a ring that runs from 0.6 to 5.5; hits once where it passes, 0.35 wide | 18, pushes 1.5 away | keeping your distance |
| Swing | bell far to one side, body turned | 0.55 / 0.14 / 0.60 | 150°, reach 1.7 | 20 | standing behind a pillar |
| Double toll | bell over the head, one knee down | 0.90 and again after 0.45 / 0.80 / 1.10 | two rings | 18 each | dodging through the ring |

- **Answers:** stand in the sound shadow of a pillar; dodge through the ring (safe for 0.20). She is blind: neither the flash nor a glare from
  the lantern does anything to her. A salt ring around **you** stops the sound once and breaks.
- **Trick for the player:** a falling piece of pillar makes noise within 9. Cut one down and she goes there.
- **Named tactic:** walk quietly, make a noise elsewhere, cut from behind.
- **The wave goes through the floor.** The slabs under the ring rise as it passes, tip and settle. Where it meets a pillar, a slab stays up in
  front of it (up to three for each ring, six in the room, 0.75 wide; `DuelSimulation.Floor.cs`). On such a slab the hunter walks at 60 % and is
  heard even with the lantern closed. She cannot see them either: walking over one towards a noise she trips, lies open for 1.1 and loses 6. The slab
  falls back, and for 9 she feels her way. Measured with 60 fights for each practice player: usual play wins as often as before, tripping her alone
  wins none.
- **Look:** the ring lifts dust from the slabs. Her cloth trembles in step with the bell. Warm brass, no blue.

## 4 The glazier (design)

![Only coloured light makes him solid](pictures/enemy-glazier.png)

Thin and tall, a frame with panes on his back. Almost invisible in plain light: only a bent outline.

- **Question:** which light do you need, and where do you have to stand for it?
- **Body:** radius 0.50, health 120, 3.6 per second. Solid only in light that has gone through a pane, or in a salt ring.
- **Panes:** he sets up to three upright panes of 1.8 by 0.12, each with a colour. Light passes and is coloured. For the rules a pane is a
  polygon, and its coloured area is the shadow it would throw. A pane stops the hunter and ghosts, not the lantern.
- **A stroke cuts a pane** at that place; the smaller part falls and lies as shards for 6 (walking over them: half speed, noise within 5).
  What stays goes on colouring.

| Attack | Pose of the wind-up | Wind-up / active / recovery | Area | Damage | Against |
|---|---|---|---|---|---|
| Set a pane | draws a pane over his shoulder with both hands | 0.80 / - / 0.50 | 2.0 in front of him, across the line to you | - | |
| Thrown splinter | one arm back, a glint in the hand | 0.60 / flies 9 per second / 0.50 | 0.16 wide, stops at panes and stone | 14 | glare (he throws two, 0.25 apart) |
| Shoulder charge | frame turned to you, body low | 0.75 / 0.45 / 0.90 | 1.2 wide, 4 long; breaks his own panes | 26 | stepping back |

- **Answers:** go round so that a pane stands between you and him, then strike; lure his charge through his own panes (stunned for 1.4);
  a glare through one of his own panes: the cone takes its colour and he is solid in it.
- **Named tactic:** keep one pane whole and fight in its light.
- **Look:** this is the place for stained glass: every pane throws its colour on the floor, as the choir's windows do.

## 5 The servers (design)

![Two servers and the cord between them](pictures/enemy-servers.png)

Always two, small, in white. A glowing cord joins them. Alone they are harmless.

- **Question:** what do you do about something between two enemies?
- **Bodies:** radius 0.34, health 40 each, 4.0 per second. The cord is 2.5 to 5 long, straight, and wraps around pillars
  (shortest way, `NavMeshPath2d` or the taut line around the polygons).
- **The cord** hurts whoever it passes over (12 damage, at most once per run). A stroke of at least 0.4 across it cuts it: both fall
  over for 1.6. They knot it again when they stand together for 1.2.

| Attack | Pose of the wind-up | Wind-up / active / recovery | Area | Damage | Against |
|---|---|---|---|---|---|
| Run | both crouch, cord goes tight and bright | 0.70 / until 2 past you / 0.80 | the cord between them, 0.2 wide | 12 | standing still behind a pillar: they go round it |
| Snare | run in opposite circles around you | 0.60 / 1.6 / 0.90 | the loop closes from 2.4 to 0.6 | 18, holds 0.8 | dodging back |
| Skip | cord hangs low, then swings up | 0.85 / 0.20 / 0.60 | the whole cord, 0.8 wide | 14 | glare |

- **Answers:** cut the cord; dodge through it; make them wrap it around a pillar, where it is caught for 2.0 and they with it.
- **Both in one salt ring:** full force whatever its size up to 8 m². That is worth a big ring.
- **Named tactic:** cut, then ring both while they lie down.

## 6 The chandler (design)

![Wax slows the hunter, the lantern melts it](pictures/enemy-chandler.png)

A shapeless mountain of dripping candles, some of them burning. Slow, and the floor behind it is no longer yours.

- **Question:** how much of the room will you give away?
- **Body:** radius 0.70, health 200, 1.8 per second. Leaves wax 1.1 wide, at most 40 m² of it. Its candles are light of their own: within
  2.0 of it there are no shadows.
- **Wax:** half speed for the hunter, no dodging out of it. The lantern melts what is within 1.6 and in sight after 1.2; the shutter must be
  open. Union and difference of polygons (`Clipper2Polygons`), so holes melt exactly where the light fell. A stroke through wax cuts a
  gap of 0.3.
- **Wax hardens as armour:** each 5 m² it walks over again gives it a plate segment of 40° for you to cut off.

| Attack | Pose of the wind-up | Wind-up / active / recovery | Area | Damage | Against |
|---|---|---|---|---|---|
| Pour | leans back, a bulge rises | 0.90 / 0.30 / 0.80 | 70°, 1 to 4 away; leaves wax | 10 | keeping your distance |
| Press | widens and sinks | 0.70 / 0.16 / 0.90 | circle of 1.7 | 28 | glare |
| Blow out | draws all flames in, gets dark | 1.10 / 0.20 / 0.70 | cone 60°, 5 long: your lantern goes out for 2.0 | 0 | a shutter kept open |

- **Answers:** close the shutter before "blow out"; melt a way before you need it; cut off the hardened segments.
- **Named tactic:** fight along the edge and keep half of the floor clean.

---

## 7 The veiled one (design)

A tall figure behind a wide fan of black cloth that it holds up against the light.

- **Question:** from where does your light have to come?
- **Body:** radius 0.48, health 90, 3.0 per second. Turns its fan towards the lantern (1.6 rad per second); the fan covers 130° in front.
- **Light:** a glare counts only when the lantern stands outside the fan. From the front the fan flares up and nothing happens: the player
  sees why. Blinded from the side it drops the fan for 1.6 and is open all round.
- **Answers:** walk round it faster than it turns; let the lantern shine past a pillar at the last moment, so that it turns too late; cut the
  fan (it is cloth: a stroke of 0.5 across it takes 60° off for good).

| Attack | Pose of the wind-up | Wind-up / active / recovery | Area | Damage | Against |
|---|---|---|---|---|---|
| Fan blow | the fan closes and goes back | 0.65 / 0.14 / 0.70 | 100°, reach 2.1 | 18 | walking round the same side |
| Swallow | the fan opens wide, everything behind it goes dark | 0.95 / 0.60 / 0.80 | cone 50°, 4 long: throws a shadow in which lurkers can stand | 0 | keeping your distance |

- **Named tactic:** round it, glare from the side, cut.

## 8 The stone saint (design)

A figure from a niche. In plain light it walks. Caught in a glare it turns to stone where it stands.

- **Question:** where do you want a pillar?
- **Body:** radius 0.50, health 110, 2.4 per second. No plate.
- **Light:** a glare turns it to stone for 5. As stone it cannot be hurt and is an obstacle like any pillar: it throws an exact shadow, holds the
  others at its edge, and closes a salt ring. A drawn cut parts it like stone; what falls is taken from its health (60 per m²).
- **Answers:** glare it between you and the verger, then use its shadow; or leave it unglared and strike it like any ghost.

| Attack | Pose of the wind-up | Wind-up / active / recovery | Area | Damage | Against |
|---|---|---|---|---|---|
| Hammer of both fists | arms up, joined | 0.85 / 0.12 / 0.90 | circle of 0.9, 1.6 away | 26 | stepping back |
| Shove | leans forward, palms out | 0.55 / 0.30 / 0.70 | 1.0 wide, 2.4 long, pushes 2.5 away | 8 | standing still behind a pillar |

- **Named tactic:** turn it to stone where its shadow helps. It comes only together with others; alone it asks nothing.

Both wait until the glare itself has been played and liked.

---

## Bosses and ordinary ghosts

- **A boss is unique:** its own body, attacks and one idea, and nobody else in the game has them. Every boss passes the table above.
- **Ordinary ghosts are a few returning kinds** (lurker, servers, veiled one, stone saint). The player should recognise them at once and enjoy
  knowing them; what changes is the room and the company they come in.
- **A boss's phases lie in different rooms.** At the end of a phase it flees and is met again later in the level.

### How a boss flees

1. **The end of a phase is a victory, not a rescue.** The health bar shows the phases as separate pieces. When a piece is empty the phase is won,
   and one blow never takes from the next piece. So nobody is robbed of a kill that was already certain.
2. **One movement and one sound that belong only to fleeing**, about 2 s, during which nobody can be hurt. It follows the rules for light and
   takes a way that exists in the room: a door, a stair, a window.
3. **It leaves something behind:** the way on, a full pouch and full health, and a new starting point. Whoever loses later starts at this point,
   with the boss as it was then.
4. **Wounds stay.** Plate that was cut off stays off, exactly as it was cut. Its figure shows it.
5. **It can be delayed, never stopped.** In a closed salt ring or with its way blocked by a shadow it needs up to 3 s to break free, and the hunter
   gets one more cut at its plate (not at the next piece of health). That is the reward for planning ahead.
6. **It does not remember habits** from the last room, or the start of a phase would be unreadable.

### The verger in three rooms (first case)

| Phase | Room | State | New | Ends |
|---|---|---|---|---|
| 1 | entrance hall | full plate, 90 health | everything he does today, without the late sweep | up the stairs, dragging the pole |
| 2 | gallery, long and narrow, windows on one side | what is left of the plate, 80 health, 15 % faster | the late sweep; puts out a lamp to let a lurker in | through a window, the lamp light goes out |
| 3 | chapel | no plate: the rest falls at the door | attacks in pairs; stands between the hunter and the light | no way out: here he can be beaten |

Weak point of this plan: a careful player who cuts the whole plate off in phase 1 makes phase 2 easier. That is wanted, but phase 2 must stay
at most 90 % for the adapting player with no plate at all. Check it with that state too.

### What the simulation lacks for this

- **A state of a ghost that outlives a fight:** health per phase, plate polygon, which phase, which habits it has shown its counter to.
  Today a `DuelSimulation` creates its ghosts and forgets them. Smallest step: a record `GhostState` that `DuelGhost` can be made from and
  written to, saved in the profile as well (the plate as its vertices with full precision, so that the fight stays the same for the same input).
- **An end of a fight without death:** a mood `Flees` with a goal and a way through the room, an event for it, and `Won` split into "phase won"
  and "beaten". Practice players and tests ask for `Won` in many places.
- **More than one room:** where the way leads and what was already done there. `DuelRooms` is a fixed list in one order.
- **Health bar in pieces**, and damage that stops at the end of a piece.

---

## Rooms

Common to all: paving of Voronoi slabs, walls to the north 3.7 high, side walls 3.1, towards the camera only a kerb of 0.36. Pillars are
2.24 high and can be cut unless the sheet says otherwise. Walls inside a room (dark grey) cannot be cut. The dark areas in the plans are
the shadows from the starting point. The script checks that a ghost of radius 0.6 gets everywhere and that all start on free floor.

| Room | Size | Floor | Dark from the start | Fight | Special place |
|---|---|---|---|---|---|
| 1 Choir (built) | 18 x 13 | 222 m² | 23 % | verger, then lurker | three windows to the north, rosette of 5.2 in the middle |
| 2 Low crypt | 22 x 14 | 306 m² | 35 % | bell-ringer, then lurker | the tomb in the middle: glass lid with light from below |
| 3 Glazier's workshop | 16 x 13 | 192 m² | 23 % | glazier | everything he sets up; one large window behind him |
| 4 Bell loft | 14.5 across | 169 m² | 32 % | servers, then bell-ringer | the opening with the bell in the middle |
| 5 Wax chamber | 19 x 14 | 216 m² | 26 % | chandler, then servers | no glass; hundreds of candles along the walls |

### 1 The choir (built)

![Plan of the choir](pictures/room-choir.png)

Teaches cutting and shadows. The four pillars stand far enough apart for a salt ring in the middle and near enough that there is always
one within three steps.

**With the organ loft** (built, not yet in the game's menu, start with `-- --loft`): in the east a stair of 1.5 m leads to a small loft with the
organ. The verger follows up and down. How stairs work: [Rooms for the flat camera](rooms-for-the-flat-camera.md), "Raised floors and stairs".

### 2 The low crypt

![Plan of the crypt](pictures/room-crypt.png)

Eight thin pillars (radius 0.55) in two rows: many narrow sound shadows. The tomb is a wall and the only wide one. If all pillars are cut
down, only the tomb is left, so the player uses up their own cover. The ceiling is low: pillars 1.7 high, camera 10 % nearer.
The second ghost comes when the bell-ringer has lost 40 %.

### 3 The glazier's workshop

![Plan of the workshop](pictures/room-glass.png)

One thick pillar and two walls that stand free. The walls make corners where a pane closes the way completely. At the start he stands in the
dark behind the pillar and sets his first pane at once, so the player sees the coloured light before the first attack.

### 4 The bell loft

![Plan of the bell loft](pictures/room-tower.png)

A ring around an opening: everybody runs in circles, and the cord of the servers wraps around the middle. The opening is a wall for walking
but **not for light and sound**; this is new in the rules: a flag "low" on an obstacle, left out when visibility is computed.
In the plan its shadow is still drawn as for a wall. The bell in it rings once a minute: for 1.5 nobody hears anything.

### 5 The wax chamber

![Plan of the wax chamber](pictures/room-wax.png)

Two halls that overlap. The way through is about 5 wide, and the chandler starts on the far side. Whoever lets it cover the way with wax
has to melt themselves through.

---

## What the data files need for this

Beyond the table in the review of pull request 48 (`behaviour`, `shadow`, `memory`, `plate`, `against` and so on):
`senses.stepRange`, `strikeRange`, `cutRange`; `solidIn`: `"light"`, `"always"`, `"colour"`; attacks of the shapes `"ring"` (from, to,
seconds), `"cone"`, `"projectile"` (speed, width), `"between"` (the partner's id); obstacles with `low: true`; `cuttable` apart from `brittle`.

## Order

1. Bell-ringer in the crypt. She needs only one new thing (sound with shadows) and turns pillars into cover.
2. Servers in the bell loft. They give the drawn stroke its best target.
3. Glazier in the workshop. The most new code: coloured light.
4. Chandler in the wax chamber. Polygons that change all the time; measure the time per step first.

Build one, play it, and only then the next. If one is not fun with grey shapes, its look will not save it.
