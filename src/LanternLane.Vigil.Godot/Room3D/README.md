# Vigil in real 3D

The rules stay flat (`LanternLane.Vigil.Core`, x east, y north). This folder only shows them, with a camera tilted by 50 degrees.

| Start | What it does |
|---|---|
| `res://Room3D/Courtyard3D.tscn` | the courtyard, standing still |
| `-- --walk` | the hunter walks around the pillar (for films, `--from=N` skips N frames) |
| `-- --behind` | the hunter behind a wall |
| `-- --shadowcheck` (square window) | compares the drawn shadow with the visibility polygon of the rules |
| `-- --aimcheck` | aiming error with the mouse, floor plane against chest height |

## How it holds together

- **Shadows.** Each obstacle throws its shadow from an invisible prism with exactly the polygon of the rules, higher than the lantern.
  The lantern burns at the point the rules look from. All edges are vertical, so uneven paving does not move the shadow's edge.
- **Mouse.** Read it with `MouseAt` on a plane at chest height, not on the floor.
- **Walls** in front of a figure turn into a fine grid (`stone.gdshader`).
- **Cloth.** The hunter's cloak and the ghosts are flat patterns, filled by `QualityMesh2` and moved as cloth over a few spheres.

## Measured on 2026-12-22 (software rendering, no graphics card)

- Shadow: 24 lamp places, 1,066,344 pixels, 0.017 % differ, at most 1.4 cm from the edge in the rules (one pixel is 2.1 cm).
- Aim at a figure 3 m away: up to 12.9 degrees off with the floor plane, 0 with the chest plane.
- 105,000 triangles in 29 draw calls; two steps of both cloths and redrawing the figures take 3 ms per frame optimised, 26 ms in a
  Debug build. The time on a real graphics card has not been measured.

## Wishes for geometry3Sharp

- A bevel is made from a mitred inset and the ring between. There is no straight skeleton, so a bevel wider than the shape fails, and
  roofs cannot be made.
- A way to give a polygon thickness with bevelled edges, quality triangles on top and sides, and shared edge points. Here top, bevel
  and sides are meshed separately and only meet along straight lines.
- `QualityMesh2` reports which points are on the border only through the edges; a flag per vertex would save a pass.
