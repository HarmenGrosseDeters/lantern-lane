# Vigil — Jointless Plain Material Textures (`*-plain`)

Continuous, joint-free versions of the core stone and oak surfaces for fighting floors, pillars, and geometry where the engine builds separate stone courses and boards in 3D. Existing jointed textures (`wall-stone`, `floor-slabs`, `wood-dark`) stay intact.

All candidates were verified on **3 × 3 tiling sheets** and **50%-offset seam close-ups**; `wall-stone-plain` and `wood-dark-plain` were re-rolled past the first 3 candidates to eliminate diagonal stone banding and repeating wood knots.

| Material | Coverage | Style Ref | Native Size | Luma Mean | 4×4 Luma Std / Range | H / V Seam MAE (Ratio) | Selection Notes |
| --- | --- | --- | --- | ---: | ---: | ---: | --- |
| `wall-stone-plain` | 2 × 2 m | [`03-entrance-hall.jpg`](../concepts/gothic/03-entrance-hall.jpg) | 1024 × 1024 | 83.5 | 1.30 / 4.96 | 2.55 (1.41) / 2.84 (1.60) | **Selected v5** (flat grey-violet hewn stone, invisible 50%-offset seam, zero diagonal striping). Discarded v1–v3 (45° diagonal hewn ridges) and v4 (slightly higher brightness spread). |
| `floor-slabs-plain` | 2 × 2 m | [`05-conservatory.jpg`](../concepts/gothic/05-conservatory.jpg) | 1024 × 1024 | 80.2 | 1.27 / 5.20 | 8.46 (1.50) / 8.07 (1.48) | **Selected v1** (flattest worn blue-grey stone, zero tiles/joints, invisible 50%-offset seam). Discarded v2 & v3 (faintly repeating bright/dark blotches). |
| `wood-dark-plain` | 1 × 1 m | [`07-library.jpg`](../concepts/gothic/07-library.jpg) | 1024 × 1024 | 44.1 | 0.95 / 2.81 | 5.03 (2.55*) / 5.35 (1.13) | **Selected v4** (flattest continuous straight vertical dark oak grain, zero knots, zero board gaps; *H ratio looks elevated only because vertical oak grain varies little vertically). Discarded v1–v3 (conspicuous repeating eye-knots) and v5 (subtle dark horizontal ovals). |

---

## `wall-stone-plain` (2 × 2 m)

Exact prompt: [`wall-stone-plain.prompt.txt`](wall-stone-plain.prompt.txt)

![wall-stone-plain single tile](wall-stone-plain.png)
![wall-stone-plain 3x3 check](wall-stone-plain-check-3x3.png)

---

## `floor-slabs-plain` (2 × 2 m)

Exact prompt: [`floor-slabs-plain.prompt.txt`](floor-slabs-plain.prompt.txt)

![floor-slabs-plain single tile](floor-slabs-plain.png)
![floor-slabs-plain 3x3 check](floor-slabs-plain-check-3x3.png)

---

## `wood-dark-plain` (1 × 1 m)

Exact prompt: [`wood-dark-plain.prompt.txt`](wood-dark-plain.prompt.txt)

![wood-dark-plain single tile](wood-dark-plain.png)
![wood-dark-plain 3x3 check](wood-dark-plain-check-3x3.png)
