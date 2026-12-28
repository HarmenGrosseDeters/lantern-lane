# Figures out of one painting

`cut_puppets.py` cuts a painted figure into the pieces of a jointed puppet for `Side2D` in the game. For a new figure:

1. One painting, the whole figure from the side, arms and weapon away from the body, transparent background.
2. Write a function like `guard`: for every piece a polygon, the point it turns around and the point where the next one hangs. Let neighbours overlap at the joint.
3. Run `python3 cut_puppets.py <paintings> ../../../src/LanternLane.Vigil.Godot/Side2D/Art` and write the movements in a class like `GuardPuppet`.

The easiest paintings to cut show nothing in front of the body. What a weapon covered has to be painted over by guessing.
The paintings that were used are on the branch `feat/vigil-25d-nextgen` in `src/LanternLane.Vigil.Godot/Vigil25D/Art`.

`cut_lure.py` makes the night watch and the Küster of `Side2D/Lure` in the same way, with new colours for the cloth. It also needs `prop_hanging_lantern.png` from `Vigil25D/Art`.

`bend_watch.py` makes the night watch of `Side2D/Bend` from the same paintings: whole limbs, their joints and their outlines. The game covers the outlines with
triangles (`FlatMesh`) and hangs them on a `Skeleton2D`. For a new figure one gives three or four joints for each limb; everything else is computed.

`clash_figures.py` makes the hunter and the guard of `Side2D/Clash` in the way of `bend_watch.py`. Their movements are not drawn there but in `Vigil.Core/Clash/Moves.cs`,
because the rules use the same blades.
