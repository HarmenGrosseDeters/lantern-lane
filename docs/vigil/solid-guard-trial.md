# Trial: the guard with depth

Written for the trial "a 3D figure turned into 2D pictures". Start: `Zweikampf.bat`. **K** changes between the guard with depth and the painting on bones.

## The idea

A figure with depth can turn its body, and light can fall on it as on something round. No new painting may be needed, and the painted look has to stay.

## What was built

- Every part of the guard's painting is filled out into a round body with the painting on both sides (`GuardSolid.cs`). Arms and legs are cut at their
  joints into pieces that stay as painted, as plates of armour do.
- The bones are those of the flat figure, so every movement is there and the hand and blade are where the rules have them. In depth the legs stand
  behind each other, the elbows go out, both fists meet at the grip, the shoulders turn with the blow and the sword comes towards the viewer when it looks short.
- A camera from the side draws him anew in every picture, once in colour and once with the way each spot faces. The figure's shader lights him with
  that, and gives the steel bright spots.

It is not a modelled 3D figure. There is no model with a free licence in the repository that fits, and the sites with such models are closed to the cloud.

## What would stop it

- He loses the painted look.
- Nobody sees a difference while fighting. Then the next step would be a real model, not stronger light.

## Not known yet

- How it looks in motion to a person, and what it costs on a real graphics card (F3, with K on and off).
- The hunter is still flat.
