# Vigil — Hunter Material Textures (12–15 + Face)

Seamless flat-lit material textures (`coat-leather`, `hat-felt`, `scarf-wool`, `trousers-cloth`) and a non-repeating front-facing portrait texture (`hunter-face`), all generated using [`sheet-hunter-gear.jpg`](../concepts/moonlight/sheet-hunter-gear.jpg) as the style reference.

Three candidates were generated per asset. The four tileable fabrics were evaluated on **3 × 3 tiling checks** and **50%-offset seam-centered 1:1 crops** for brightness flatness (4 × 4 luminance standard deviation and range, 0–255 scale) and edge continuity (`Seam MAE / Interior 1-px MAE`). The three face candidates were evaluated for front-facing symmetry (`Left vs. mirrored Right MAE`) and left-to-right lighting flatness.

> **Resolution note:** Although the prompts request 2048 × 2048, the image generator outputs 1024 × 1024 natively for 1:1 aspect ratio. All five winning PNGs are committed unmodified at 1024 × 1024 with no synthetic upscaling.

## Summary & Selection Metrics

| # | Asset | Coverage | Native Size | Luma Mean | 4×4 Luma Std / Range | H / V Seam Ratio | Selected & Discarded Notes |
| ---: | --- | --- | --- | ---: | ---: | ---: | --- |
| 12 | `coat-leather` | 0.5 × 0.5 m | 1024 × 1024 | 59.0 | 3.23 / 10.00 | 1.10 / 1.25 | **Selected v1** (clean fine creases, zero visible seams on 50%-offset check, no seams/buttons). Discarded v2 (conspicuous reddish patch & repeating diagonal crease) and v3 (cracked mud feel with repeating bright tan blotches). |
| 13 | `hat-felt` | 0.3 × 0.3 m | 1024 × 1024 | 49.9 | 0.96 / 3.28 | 1.34 / 1.35 | **Selected v1** (flattest dusty fuzzy felt, invisible seams, zero banding). Discarded v2 (diagonal cloudy bands) and v3 (repeating dark diagonal creases). |
| 14 | `scarf-wool` | 0.3 × 0.3 m | 1024 × 1024 | 54.9 | 0.52 / 1.83 | 1.43 / 1.66 | **Selected v2** (true 0.3 × 0.3 m coarse dark-red wool weave scale, completely flat & seamless). Discarded v1 (chunky basket-weave scale) and v3 (oversized yarn & slight grid seams). |
| 15 | `trousers-cloth` | 0.5 × 0.5 m | 1024 × 1024 | 89.6 | 1.95 / 6.15 | 1.01 / 1.19 | **Selected v3** (even coarse grey-brown linen weave, subtle mud stains, near-1.0 seam ratio). Discarded v1 (conspicuous triangular mud stains repeating 3×3) and v2 (too light with repeating vertical frayed rips). |
| — | `hunter-face` | non-repeating | 1024 × 1024 | 129.7 | L/R diff: 0.20 | Sym MAE: 6.01 | **Selected v2** (most symmetric, flattest L/R lighting, genuinely neutral expression matching the sheet). Discarded v1 (stronger brow frown, L/R diff 1.26) and v3 (heavier nose/brow shading, L/R diff 1.86). |

---

## 12. `coat-leather` (0.5 × 0.5 m — Coat, Belts, Boots)

Exact prompt: [`coat-leather.prompt.txt`](coat-leather.prompt.txt)

```text
Seamless tileable game texture, square, 2048 x 2048. A flat surface filling the whole image, seen exactly straight on, like a scan. No perspective, no objects, no border, no text.
One continuous worn dark brown leather surface, fine creases, rubbed lighter patches, scratches, damp stains. No seams, no buttons. The image covers 0.5 x 0.5 m in reality.
Style: hand-painted dark Gothic fantasy, visible broad brush strokes, slightly faceted edges, worn and centuries old. Use the attached picture only for style and colour mood, not for its content or light.
Evenly lit: no light direction, no cast shadows, no highlights, no glow, no fog. Only joints and cracks are darker. Medium brightness, muted colours.
Detail spread evenly, no eye-catching single spot. The left edge continues into the right edge, and the top edge into the bottom edge.
```

### Single Tile (`coat-leather.png`)

![coat-leather single tile](coat-leather.png)

### 3 × 3 Tiling Check (`coat-leather-check-3x3.png`)

![coat-leather 3x3 check](coat-leather-check-3x3.png)

---

## 13. `hat-felt` (0.3 × 0.3 m — Wide-Brimmed Hat)

Exact prompt: [`hat-felt.prompt.txt`](hat-felt.prompt.txt)

```text
Seamless tileable game texture, square, 2048 x 2048. A flat surface filling the whole image, seen exactly straight on, like a scan. No perspective, no objects, no border, no text.
One continuous old, nearly black-brown felt surface, slightly fuzzy, dusty, worn spots. The image covers 0.3 x 0.3 m in reality.
Style: hand-painted dark Gothic fantasy, visible broad brush strokes, slightly faceted edges, worn and centuries old. Use the attached picture only for style and colour mood, not for its content or light.
Evenly lit: no light direction, no cast shadows, no highlights, no glow, no fog. Only joints and cracks are darker. Medium brightness, muted colours.
Detail spread evenly, no eye-catching single spot. The left edge continues into the right edge, and the top edge into the bottom edge.
```

### Single Tile (`hat-felt.png`)

![hat-felt single tile](hat-felt.png)

### 3 × 3 Tiling Check (`hat-felt-check-3x3.png`)

![hat-felt 3x3 check](hat-felt-check-3x3.png)

---

## 14. `scarf-wool` (0.3 × 0.3 m — Scarf)

Exact prompt: [`scarf-wool.prompt.txt`](scarf-wool.prompt.txt)

```text
Seamless tileable game texture, square, 2048 x 2048. A flat surface filling the whole image, seen exactly straight on, like a scan. No perspective, no objects, no border, no text.
One continuous coarse dark red wool weave, slightly frayed, faded. The image covers 0.3 x 0.3 m in reality.
Style: hand-painted dark Gothic fantasy, visible broad brush strokes, slightly faceted edges, worn and centuries old. Use the attached picture only for style and colour mood, not for its content or light.
Evenly lit: no light direction, no cast shadows, no highlights, no glow, no fog. Only joints and cracks are darker. Medium brightness, muted colours.
Detail spread evenly, no eye-catching single spot. The left edge continues into the right edge, and the top edge into the bottom edge.
```

### Single Tile (`scarf-wool.png`)

![scarf-wool single tile](scarf-wool.png)

### 3 × 3 Tiling Check (`scarf-wool-check-3x3.png`)

![scarf-wool 3x3 check](scarf-wool-check-3x3.png)

---

## 15. `trousers-cloth` (0.5 × 0.5 m — Trousers)

Exact prompt: [`trousers-cloth.prompt.txt`](trousers-cloth.prompt.txt)

```text
Seamless tileable game texture, square, 2048 x 2048. A flat surface filling the whole image, seen exactly straight on, like a scan. No perspective, no objects, no border, no text.
One continuous coarse grey-brown linen weave, mud stains. The image covers 0.5 x 0.5 m in reality.
Style: hand-painted dark Gothic fantasy, visible broad brush strokes, slightly faceted edges, worn and centuries old. Use the attached picture only for style and colour mood, not for its content or light.
Evenly lit: no light direction, no cast shadows, no highlights, no glow, no fog. Only joints and cracks are darker. Medium brightness, muted colours.
Detail spread evenly, no eye-catching single spot. The left edge continues into the right edge, and the top edge into the bottom edge.
```

### Single Tile (`trousers-cloth.png`)

![trousers-cloth single tile](trousers-cloth.png)

### 3 × 3 Tiling Check (`trousers-cloth-check-3x3.png`)

![trousers-cloth 3x3 check](trousers-cloth-check-3x3.png)

---

## Hunter Face (`hunter-face.png` — Non-Repeating)

Exact prompt: [`hunter-face.prompt.txt`](hunter-face.prompt.txt)

```text
Use the attached character sheet. Only this hunter's face, exactly from the front, neutral expression, eyes open, mouth closed, no hat and no scarf. Fills the whole image from hairline to chin. Even, soft light, no shadows, no highlights, plain grey background. Same painted style as the sheet. Square, 2048 x 2048, no text.
```

![hunter-face](hunter-face.png)
