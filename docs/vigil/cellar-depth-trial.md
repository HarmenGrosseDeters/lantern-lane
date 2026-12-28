# Trial: a painted cellar with depth and real light

The fight of `clash-trial.md` stays exactly as it is. Only the room behind it changes. Today it is one flat painting. The question: does a room in layers,
lit by the hunter's own lantern, look so much better that every Vigil room should be made this way?

Start: `Zweikampf.bat`, or `-- --clash`. **T** changes between the new and the old cellar at any moment, `--flat` starts with the old one.

## What it is

- **Layers.** Wall and floor, boiler and furnace, barrels and crates, the front arcade: each is a painting of its own and moves with the camera by its own
  share. The floor is not a flat layer: every row of its stones moves as far as its depth says, so it leans like a real floor when one walks.
- **Light with relief.** For every spot of a painting, a relief says which way it faces. The lantern, the furnace, the night behind the gates and a weak lamp at
  the boiler have places in the room, and light only what faces them. The figures get the same, read from the finished picture, so it fits every pose.
- **Rounded edges.** Pillars and barrels are cut-outs. Their edges are bent away from the viewer, so they catch light from the side.
- **Soft shadows.** Seen from above, pillars, boiler, furnace, barrels and crates stand in the lantern's light. Their shadows lie on the floor and climb the
  wall, move when the hunter walks, and get softer with the distance.

## What must be true

1. The fight is the same step for step, with both rooms.
2. Hunter, guard and both blades can be told from the room in every picture, at least as well as before.
3. No seam, no hole and no green edge shows from any place the camera can reach.
4. The shadows for one picture take less than 1 ms.

## What stops it

- At normal speed nobody notices the difference. Then one good flat painting is enough, and much less work.
- The moving light or the leaning floor draws the eye away from the guard. Then it gets weaker or goes.
- A new room costs more than about five paintings and an evening.

## How a room is made

1. Paint the whole room once. Then ask the picture model for the same room with things taken away (the empty room), and for groups of things alone on plain
   green, at the same place.
2. `python tools/vigil/side-rooms/cellar_layers.py <whole painting> <folder with the single ones> src/LanternLane.Vigil.Godot/Side2D/Clash/Cellar` lays them on
   each other, cuts out the green, takes out most of the painted light, and makes relief and outlines.
3. The line where wall and floor meet is set by hand in that program (`GROUND`), and what throws shadows in `DeepCellar.Things`.

## Where the geometry comes from

Two classes of geometry3Sharp do the work: `SoftVisibility2d` (shadows) and `PolygonGradient2d` (rounded edges), from its branch
`feat/2d-gradients-soft-lighting`. The fixed copy in `external/geometry3Sharp` is older, so both files are borrowed in `Vigil.Core/SoftLight/FromGeometry3Sharp`.
`PolygonReliefGenerator` of the same branch was not needed: it makes solid meshes, and here the light only needs directions.

## What was built and measured

- Four paintings: wall with floor, machines, props, arcade. A fifth one, something dark near the eye, can be added as `5-front` and needs no code.
- **1** holds: nothing in `Vigil.Core/Clash` was touched, and the same practice fight stands at the same bars in both rooms at each of four moments. 24 tests of the
  fight and the light pass, and the windowless run of three fights ends as before.
- **2** and **3** were looked at in single pictures, from the far left to the far right. Two mistakes turned up and were mended: a green line around things cut out of
  their painting (the outermost line now takes its colour from further in), and a torn edge at the pillar on the back wall (what is further away is now
  drawn first). Whether it holds in motion is for the player to say.
- **4** holds: 0.14 ms for all shadows of one picture, on one core of a cloud machine. How fast the pictures come on a real graphics card is not measured.
- **For geometry3Sharp:** `SoftVisibility2d` gives the tip of a half shadow the light 0.5, where fully lit and fully dark meet. Painted with colours that change
  evenly over one triangle, that leaves a visible step along the bright edge. `PlanShadows` therefore cuts each half shadow into eight slices.
