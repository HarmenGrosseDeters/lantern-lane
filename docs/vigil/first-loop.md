# Vigil: briefs for the first loop

Five pieces of work that can run at the same time: four rooms and the Küster. The plan is agreed since 2026-12-23. The picture targets are in
`docs/vigil/concepts/`: rooms in `gothic/`, figures in `moonlight/` (PR 74; until it is merged, on the branch `docs/vigil-concept-art`).

**The story in short.** The Villa Venn has been empty for thirty years, yet its windows glow. A machine in the cellar burns the dead as light. The
Küster (sexton) puts out the lamps to free them; he is not the evil here. A hunter is hired by letter to remove him. Every boss is a dead person
who still does their duty, and hands over the tool of it.

**What the player does:** forecourt (a first ghost, the locked door), entrance hall, conservatory, up its terrace, onto the library's gallery, drop down, fight, unbolt
the library door, back in the hall. There the Küster stands. He flees up the stairs after part 1 and leaves his plate.

![The villa cut open](pictures/villa-house.png)

![The floors from above](pictures/villa-floors.png)

## Rules for all five

- **Coordinates** are metres inside each room: (0, 0) is the south-west corner, x goes east, y goes north. The camera looks from the south.
- **Read first:** `docs/vigil/rooms-for-the-flat-camera.md`, with "Raised floors and stairs" (branch `claude/vigil-stairs`, PR 73). Use `Eye.Low`.
- **Fights run through `DuelSimulation`.** Do not copy it. If a room needs something new from it, ask for a small general hook.
- **One room, one set of new files.** Shared files change only by adding a line for the room. Doors are separate pieces, so that they can move.
- **No exit in the south wall.** Doors are 2.2 m wide and 3 m high. The number after a door is its middle.
- **Doors by name.** Build and test the room alone: a door gives back its name, nothing else. Whoever joins the rooms uses the table below.
- **Light:** yellow-green fog against deep violet shadow. Fog mid tone `#A3B17E`, bright `#C6D092`, shadow `#211A25`. Amber only for the hunter's
  lantern and the night light. Library and conservatory lamps burn green.
- **The fog stays off the fighting floor.** Only the lantern decides what is dark there. Gold, cold blue, violet and red are signals of the fight.
- **Pictures are the target for look and mood, not a source.** No textures or models are taken from them. Shapes are built
  from code; surfaces come from the generated textures below.
- **Surfaces:** generated textures are allowed. Take every material from `Surfaces` and all fog and light from `Gloom` (both PR 78), so that the rooms
  belong together. `wall-stone`, `floor-slabs` and `wood-dark` have painted joints, which would give a cut or a crack away, so they go only on parts
  that never break. Floors, pillars and everything breakable use the versions ending in `-plain`. These are still being made, and `Surfaces` does not
  know their names until they are added there.
- **Budget for a finished room:** 250 draw calls, 500,000 triangles in the room, and 1.5 million triangles drawn per picture with all shadow passes.
  Provisional until measured on a real graphics card; for these five pieces it replaces the lower limit in `rooms-for-the-flat-camera.md`. For
  comparison, the forecourt has 194,000 in the room and about 1,027,000 per picture.
- **Shadows cost most of that.** Only the lantern and one main light cast shadows. Small parts (railings, cobbles, rubble) cast none.
- **Done means:** furnished, lit, with sound, no grey surface. One picture beside its target picture, the result of `--check-views` within the limits
  of the page above, and 60 practice fights per answer where a fight takes place (varied play 65 to 90 %, one repeated answer at most 40 %).

| Door | Side A | Side B | First version |
| --- | --- | --- | --- |
| `front` | forecourt, east wall, y 15 | hall, west wall, y 3 | open, both ways |
| `conservatory` | hall, east wall, y 2.5 | conservatory, west wall, y 19.5 | open, both ways |
| `terrace` | conservatory, east wall, y 19, on the terrace | library, east wall, y 3.5, on the gallery | one way, to the library |
| `library` (shortcut 1) | library, west wall, y 4 | hall, east wall, y 9.5 | bolted; opens for good from the library after its fight |
| `chapel` | hall, west wall, y 9 | later | barred, only looked through |
| `stairs` | hall, north-west corner, x 2, y 11.5 | later | grille; the Küster tears it open when he flees, the test ends there |
| `iron` | hall, north wall, x 8 | later | shut, green light in the gap |
| `lift` | hall, north-east corner, x 16.6, y 11.8 | later | dead |
| `kitchen` (shortcut 2) | library, west wall, y 14.5 | later | bolted from the other side |
| `bookcase` | library, north wall, x 13 | later | shut; the lantern's flame leans towards it |
| `well` | forecourt, x 9, y 8 | later | covered |

## 1 Forecourt

- **Target:** `00-street-approach.jpg` for ground, walls and depth, `00-villa-cutaway.jpg` for the house above.
- **Size:** 15.5 x 16 m. A night light at (12, 4).
- **Weather:** the storm over the villa (`Core/Villa/Storm.cs`): rain, water off the eaves, a bolt every 7.6 s of which every third is near. A flash
  lights only the sky, the fog and the light from all sides, and stays away while a blow is wound up. The menu has weaker flashes ("Blitze").
- **The first fight:** as the hunter passes the well, its boards rattle and burst, and whoever fetched the water here climbs out. It cannot hurt
  anyone while it climbs. A wide way round does not avoid it. It is the drowned one (`GhostKind.Drowned`): no plate, light and shadow mean nothing to
  it, and its two slow blows with the well bucket are answered by one step aside. It teaches only walking, dodging and striking; while a move is
  being learnt nobody dies, and a move that will not come is given up after 20 s. The rules are `Core/Duel/ForecourtYard.cs` and
  `DuelSimulation.Drowned.cs`.
- **How hard each room is** (Harmen 2026-12-24: the first enemy was too hard): one new thing for each enemy, and small steps. The measure is
  `DuelBots.Slow`, a slow, inexact player at the first try. It wins against the drowned one 100 %, the guard in the hall 100 % (new: plate and
  the light that opens it), the shades in the conservatory 80 % (new: they leap out of the shadow; one after the other), in the library about 65 %
  (both kinds together) and against the Küster 20 %. The early rooms hurt less (`DuelSimulation.Harm`).
- **The locked door:** the front door in the east wall is cut open with one drawn stroke across it; a tap only leaves a notch. It teaches the cut
  that the Küster's armour asks for. It stays open afterwards.
- **Exits:** `front` in the east wall, up two flat steps. An archway in the west wall is where the hunter comes from; it stays shut behind them.
- **Must be there:** the well with rope and bucket at (9, 8), radius 1.2 m, covered with boards until the ghost bursts them. The house wall rises along
  the east side. In the north a low wall with railings closes the yard; the chapel with the bell tower stands about 6 m behind it.
- **Works in the first version:** arriving, the night light, the fight, the front door.
- **Special:** the normal camera never shows the belfry. The level starts with one short look up the house to the bell and back, which moving ends.
- **Practice players:** over 24 fights a varied player wins at least 9 in 10; standing still, mashing and glaring at everything never win.

## 2 Entrance hall

- **Target:** `03-entrance-hall.jpg`.
- **Size:** 18 x 13 m, about the choir's. Clear floor in the middle at least 10 x 8 m.
- **Exits:** `front`, `conservatory`, `library`, and to look at: `chapel`, `stairs`, `iron`, `lift`.
- **Must be there:** two free pillars he can break, for example at (6, 5) and (12, 5); move them if the practice fights ask for it. Stair along the north
  wall with the iron door under it, clock, lift cage, portraits. The gallery above is scenery.
- **Fights:** first visit one guard, alone (the yard's ghost comes before him). When the hunter comes in through `library`: the Küster, part 1.
- **Works in the first version:** three doors, both fights, his flight up the stairs, the plate he leaves, a night light that starts to burn afterwards.

## 3 Conservatory

- **Target:** `05-conservatory.jpg`.
- **Size:** 12 x 21 m, long from south to north. Clear floor x 1 to 11, y 1 to 13.
- **Exits:** `conservatory` in the west wall, `terrace` on the raised part.
- **Must be there:** a terrace 1.5 m high in the north-east, x 8 to 12, y 16.5 to 21. Its stair climbs north, x 8.5 to 11.5, y 13.7 to 16.5. A solid
  wall at x 8 from y 13.7 to the north wall divides the two floors. Pipes in floor channels lie flat. Planters and broken panes along the walls, big
  window in the north. Two or three thin iron columns give cover.
- **Fight:** a lurker, and when it is gone two moths that fly into the lantern: close it in time and they fall. Lightning shows them for a moment.
- **Find:** the folding mirror, at the south end. As an object to pick up; its effect comes later.
- **Works in the first version:** both doors, the stair, the fight.
- **Watch out:** the camera at the stair is set by hand and measured. Only one stair in the room.

## 4 Library

- **Target:** `07-library.jpg`. Start from the furnished library (`VillaLibraryArt.cs`), do not begin anew.
- **Size:** 19.5 x 20 m, as built. Clear floor x 4.4 to 15.2, y 3 to 14.8, as built.
- **Exits:** `terrace` on the gallery, `library`, and to look at: `kitchen`, `bookcase`. The old doors to conservatory and chapel close.
- **Must be there:** a gallery 1.5 m high along the east wall, x 16 to 19.5, y 1 to 10. It takes the place of the shelf that stands there now. A solid
  wall at x 16 divides it from the room, with a gap where the railing is broken, y 6 to 8. No stair, so nobody gets back up. The upper gallery and
  the spiral stair of the picture are scenery. Bookcase and glowing wax trail as in the picture, but shut.
- **Fight:** a guard, then a lurker. It starts when the hunter lands.
- **Works in the first version:** arriving on the gallery, the drop, the fight, unbolting `library`.
- **As built:** rules in `Vigil.Core/Villa/Library.cs`, shapes in `ChoirPlace.Library.cs`, the room in `LibraryRoom.cs`, joined in `VillaWalk.cs`. By itself:
  `res://Room3D/DuelRoom3D.tscn -- --library`. The drop is a `Ledge` of the general rules; after a defeat the next try begins on the floor. A lurker gives up a
  shadow it cannot leap from after three seconds, because no stair brings it nearer. `VillaLibraryArt.cs` belongs to the older villa and is not used here.

## 5 The Küster in full armour

One pair of hands with the hall, because it touches the fight.

- **Target:** `moonlight/sheet-enemies.jpg` and `moonlight/sheet-cast-lineup.jpg` for the armour. He stays a ghost: pale blue light where the armour is open.
- **Stays as it is:** his moves, timing, body radius, the plate as the fight knows it, breaking and throwing stones, his cuts. Old fights must give
  the same results.
- **Weapon:** his long pole. Its head is a heavy smoking brass bell that puts out lamps, not a spiked ball.
- **New:** at the end of part 1 he flees up the stairs and cannot be hurt on the way. His wounds stay for part 2. The largest piece cut off him is
  what the hunter gets as armour; whoever cut nothing gets a rim piece.
- **Health of part 1:** 215. Measured in the hall over 200 fights each: varied play wins 79 %, "always dodge back" 31 %, any other single answer less.
  With 160 stepping back still won half of them.
- **The plate as a tool:** set down, it is a small wall with an exact shadow. It breaks after two blows until the next night light. A plate that
  swallows a blow while worn was tested and is too strong.
- **Before anything is shown:** the finished model. The hunter's hat, coat, cold rim of light and red scarf belong to the same picture.

## Who builds what

| Piece | Built by |
| --- | --- |
| Entrance hall, Küster, hook for dropping down, joining the rooms | one session, since all of it touches the fight |
| Forecourt | the session that builds the houses |
| Conservatory, library | one lane each |

Nobody waits for anybody. Joining the rooms comes last and is the only step that needs all of them: remembered doors, cleared rooms that stay
quiet, and the hall that knows whether the hunter comes from the library. It is done together with the hall and the Küster.
