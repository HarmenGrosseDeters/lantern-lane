# Trial: a hunter who bends, and a cape that can be cut

Written before any code of it. Two questions, both small:

1. **Is a painted figure on bones worth the effort?** Today's figures are stiff pieces that turn at the joints, like paper puppets. Here the painting itself bends.
2. **Is it fun to cut moving cloth exactly?** The cape is a real shape. A line drawn with the mouse parts it exactly there, and what hangs on nothing falls.

It is no fight and has no goal. Start: `Biegen.bat`, or `-- --bend`.

## The idea

- geometry3Sharp covers every painted part with clean triangles (`QualityMesh2`), from its outline.
- Godot's `Skeleton2D` moves them. The joints are set by hand; how much each bone pulls a point follows from the distance to the bone.
- Lantern and staff stay stiff.
- The cape is not on bones. It is cloth: every corner of its triangles has weight and hangs on the others. So a slit opens by itself, and a piece that was cut off falls and lies in folds.
- The old and the new hunter stand side by side in the dining room, do the same at the same time, and are made from the same paintings.

## What must be true

1. No gap and no visible seam at elbow, knee, ankle and neck in any picture of walking, lifting the lantern and striking.
2. A foot on the ground does not slide while walking.
3. The cut lies on the drawn line: every new corner is less than a thousandth of a pixel away from it, and no area is lost.
4. Rules and cloth of the figure take less than 2 ms for a picture.

## What stops it

- Harmen sees no clear difference between the two while playing at normal speed. Then the stiff puppets are good enough.
- Cutting the cape is looked at once and then forgotten. Then it is an effect, not a mechanic.

## What was built, and what was measured

- **The figure:** 16 bones, six painted parts that bend (each leg and arm, torso, head) and about 1,800 corners. The weights come from the distance to the bone;
  nothing was painted by hand. The joints are 3 or 4 points for a limb, in `tools/vigil/puppets/bend_watch.py`.
- **The cape** is two cloths: a collar over the shoulders and a cloak down to the calves. It is longer than the short cape of the stiff figure, because on that one there was
  too little to cut. The front of the coat is cloth too, but cannot be cut.
- **The cut** (`Vigil.Core/Bend/Cloth.cs`) parts the triangles along the line. New corners lie on it (less than 0.001 pixels away in the tests) and no area is lost.
  A line that ends inside leaves a slit. The slit ends at the last edge of a triangle before the end of the line, so it can be a few pixels short.
- **The feet** (`Gait`) stand still on the ground while the body goes on: no movement of the flat sole in the tests.
- **Cost:** 2.0 ms for a picture on the computer that built it, for everything in the scene and without optimisation. Goal 4 is just missed there; the finished
  program is optimised and was not measured. The first cut took 32 ms once, while .NET compiled it.

Choices on the way: a short click strikes and a drawn line cuts, as in the main game. Time runs at a quarter while a line is drawn. The new hunter turns round in a sixth of
a second, by getting narrow. An elbow changes sides only while the arm is straight.

`ArapMeshDeformer` is not used. The bones and the cloth were enough, and it is made for surfaces in space.

## Not known yet

- Whether the difference is worth it at normal speed, and whether cutting is more than an effect.
- How it runs on a real graphics card.
- The two figures do not have the same movements: the new ones were also written anew (rolling feet, a wind-up before the blow, a swinging lantern). A part of the difference
  comes from that and not from the bending.
