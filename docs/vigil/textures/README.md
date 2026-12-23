# Vigil — Tileable Material Textures (Batch 1: Textures 1–3)

Seamless, flat-lit albedo textures generated directly from the Gothic Victorian horror concept art direction (`../concepts/gothic/`). Lighting comes strictly from the engine; textures carry only muted colour, hand-painted brush texture, and dark joints/cracks.

Three versions were generated per material and evaluated both visually on 3 × 3 tiling sheets (plus 50%-offset seam-centered 1:1 crops) and quantitatively for brightness flatness (4 × 4 sub-block luminance standard deviation and range, 0–255 scale) and wrap-around seam continuity (`Seam MAE / Interior 1-px MAE`).

> **Resolution note:** Although the prompt requests 2048 × 2048, the image generator outputs 1024 × 1024 natively for 1:1 aspect ratio. Winning tiles are saved unmodified as lossless 1024 × 1024 PNGs (512 px/m on 2 × 2 m tiles; 1024 px/m on 1 × 1 m `wood-dark`) with no synthetic upscaling.

## Summary & Selection Metrics

| # | Material | Coverage | Rooms | Style Reference | Native Size | Luma Mean | 4×4 Luma Std / Range | H / V Seam Ratio | Selected & Discarded Notes |
| ---: | --- | --- | --- | --- | --- | ---: | ---: | ---: | --- |
| 1 | `wall-stone` | 2 × 2 m | all | [`03-entrance-hall.jpg`](../concepts/gothic/03-entrance-hall.jpg) | 1024 × 1024 | 86.5 | 1.43 / 4.76 | 1.24 / 1.24 | **Selected v1** (most even large-block tone and lowest combined seam ratio). Discarded v2 (half-height horizontal brick banding) and v3 (alternating bright-boulder / dark-rubble bands). |
| 2 | `floor-slabs` | 2 × 2 m | hall, conservatory | [`05-conservatory.jpg`](../concepts/gothic/05-conservatory.jpg) | 1024 × 1024 | 80.3 | 1.95 / 7.79 | 1.22 / 1.20 | **Selected v3** (even blue-grey 5×5 ashlar mix, zero horizontal bands, virtually invisible seams). Discarded v1 (repeating diagonal crack and darker slab) and v2 (narrow horizontal band row). |
| 3 | `wood-dark` | 1 × 1 m | hall, library | [`07-library.jpg`](../concepts/gothic/07-library.jpg) | 1024 × 1024 | 44.8 | 0.63 / 2.37 | 2.13* / 1.44 | **Selected v1** (flattest brightness, continuous planks with zero repeating butt joints or stripes; H Seam MAE is only 3.95/255, ratio looks higher because vertical wood grain varies little vertically). Discarded v2 (bright vertical plank stripes and repeating dark knots) and v3 (conspicuous stair-stepping butt joints). |

---

## 1. `wall-stone` (2 × 2 m — All Rooms)

Exact prompt: [`wall-stone.prompt.txt`](wall-stone.prompt.txt)

```text
Seamless tileable game texture, square, 2048 x 2048. A flat surface filling the whole image, seen exactly straight on, like a scan. No perspective, no objects, no border, no text.
Wall of large, uneven grey-violet stone blocks, crumbling joints, fine cracks. The image covers 2 x 2 m in reality.
Style: hand-painted dark Gothic fantasy, visible broad brush strokes, slightly faceted edges, worn and centuries old. Use the attached picture only for style and colour mood, not for its content or light.
Evenly lit: no light direction, no cast shadows, no highlights, no glow, no fog. Only joints and cracks are darker. Medium brightness, muted colours.
Detail spread evenly, no eye-catching single spot. The left edge continues into the right edge, and the top edge into the bottom edge.
```

### Single Tile (`wall-stone.png`)

![wall-stone single tile](wall-stone.png)

### 3 × 3 Tiling Check (`wall-stone-check-3x3.png`)

![wall-stone 3x3 check](wall-stone-check-3x3.png)

---

## 2. `floor-slabs` (2 × 2 m — Hall, Conservatory)

Exact prompt: [`floor-slabs.prompt.txt`](floor-slabs.prompt.txt)

```text
Seamless tileable game texture, square, 2048 x 2048. A flat surface filling the whole image, seen exactly straight on, like a scan. No perspective, no objects, no border, no text.
Large worn blue-grey floor slabs, chipped corners, dirt in the joints. The image covers 2 x 2 m in reality.
Style: hand-painted dark Gothic fantasy, visible broad brush strokes, slightly faceted edges, worn and centuries old. Use the attached picture only for style and colour mood, not for its content or light.
Evenly lit: no light direction, no cast shadows, no highlights, no glow, no fog. Only joints and cracks are darker. Medium brightness, muted colours.
Detail spread evenly, no eye-catching single spot. The left edge continues into the right edge, and the top edge into the bottom edge.
```

### Single Tile (`floor-slabs.png`)

![floor-slabs single tile](floor-slabs.png)

### 3 × 3 Tiling Check (`floor-slabs-check-3x3.png`)

![floor-slabs 3x3 check](floor-slabs-check-3x3.png)

---

## 3. `wood-dark` (1 × 1 m — Hall, Library)

Exact prompt: [`wood-dark.prompt.txt`](wood-dark.prompt.txt)

```text
Seamless tileable game texture, square, 2048 x 2048. A flat surface filling the whole image, seen exactly straight on, like a scan. No perspective, no objects, no border, no text.
Nearly black-brown oak boards, vertical, deep grain, scratches. The image covers 1 x 1 m in reality.
Style: hand-painted dark Gothic fantasy, visible broad brush strokes, slightly faceted edges, worn and centuries old. Use the attached picture only for style and colour mood, not for its content or light.
Evenly lit: no light direction, no cast shadows, no highlights, no glow, no fog. Only joints and cracks are darker. Medium brightness, muted colours.
Detail spread evenly, no eye-catching single spot. The left edge continues into the right edge, and the top edge into the bottom edge.
```

### Single Tile (`wood-dark.png`)

![wood-dark single tile](wood-dark.png)

### 3 × 3 Tiling Check (`wood-dark-check-3x3.png`)

![wood-dark 3x3 check](wood-dark-check-3x3.png)
