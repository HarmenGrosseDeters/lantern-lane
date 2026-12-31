# Vigil — Tileable Material Textures (Batch 2: Textures 4–11)

Remaining Gothic material textures (`cobbles`, `slate-roof`, `plaster`, `iron`, `brass`, `parquet`, `books`, `soil-moss`), completing the full villa and forecourt material table (conflict-free with PR #77, PR #79, and PR #84).

At least three versions were generated per material and checked on **3 × 3 tiling sheets** (3 × 1 horizontal strip for `books`) and **50%-offset seam close-ups**. `iron` was re-rolled past v2/v3 to remove riveted plate joints so it wraps cleanly on conservatory framing and railings.

| # | Material | Coverage | Rooms | Style Ref | Native Size | Luma Mean | 4×4 Luma Std / Range | H / V Seam Ratio | Selection Notes |
| ---: | --- | --- | --- | --- | --- | ---: | ---: | ---: | --- |
| 4 | `cobbles` | 2 × 2 m | forecourt, lane | [`00-street-approach.jpg`](../concepts/gothic/00-street-approach.jpg) | 1024 × 1024 | 60.5 | 1.07 / 3.38 | 1.80 / 1.32 | **Selected v3** (rounded irregular cobbles with mud & moss, invisible 50%-offset seam, zero bands). Discarded v1 (rectangular coursed band) & v2 (less mossy). |
| 5 | `slate-roof` | 2 × 2 m | forecourt | [`00-street-approach.jpg`](../concepts/gothic/00-street-approach.jpg) | 1024 × 1024 | 53.2 | 0.58 / 2.16 | 1.91 / 1.37 | **Selected v2** (clipped overlapping blue-black slates, flattest tone, invisible 50%-offset seam). Discarded v1 (brick-wall read) & v3 (visible horizontal cut seam). |
| 6 | `plaster` | 2 × 2 m | forecourt, hall | [`03-entrance-hall.jpg`](../concepts/gothic/03-entrance-hall.jpg) | 1024 × 1024 | 89.2 | 3.99 / 14.51 | 1.40 / 1.22 | **Selected v1** (dispersed small brick peeks, cleanest seams). Discarded v2 (sparse 3-dot polka pattern) & v3 (higher brightness range). |
| 7 | `iron` | 0.5 × 0.5 m | conservatory, railings | [`05-conservatory.jpg`](../concepts/gothic/05-conservatory.jpg) | 1024 × 1024 | 59.9 | 1.04 / 3.64 | 1.37 / 1.34 | **Selected v4** (continuous flaking dark cast iron with sparse rust, zero seams). Discarded v2–v3 (riveted plates) & v1/v5 (slightly repeating rust spots). |
| 8 | `brass` | 0.5 × 0.5 m | pipes, Küster | [`02-boiler-cellar.jpg`](../concepts/gothic/02-boiler-cellar.jpg) | 1024 × 1024 | 89.2 | 4.46 / 15.56 | 1.69 / 1.41 | **Selected v1** (dull brown-gold, subtle green tarnish, small dents, no rivets/cracks). Discarded v2 (repeating horizontal cracks) & v3 (bright pale-gold diagonal blotches). |
| 9 | `parquet` | 2 × 2 m | library | [`07-library.jpg`](../concepts/gothic/07-library.jpg) | 1024 × 1024 | 61.5 | 0.65 / 2.76 | 1.47 / 1.67 | **Selected v2** (chevron planks align to the pixel on 50%-offset check, lowest seam MAE). Discarded v1 (faint horizontal shift) & v3 (minor vertical cuts). |
| 10 | `books` | 1 × 0.3 m | library | [`07-library.jpg`](../concepts/gothic/07-library.jpg) | **2048 × 614** | 59.9 | — | V: 1.38 (horiz. only) | **Selected v1** (exact native 2048 × 614 strip, ~26 upright spines, clean spine-gap wrap, zero lettering). Discarded v2–v3 (16:9 aspect). |
| 11 | `soil-moss` | 1 × 1 m | conservatory | [`05-conservatory.jpg`](../concepts/gothic/05-conservatory.jpg) | 1024 × 1024 | 44.3 | 1.12 / 3.69 | 1.42 / 1.60 | **Selected v2** (even dark damp soil, moss, roots, dead leaves, zero bands). Discarded v1 (diagonal bright stripe) & v3 (repeating pale blue-green lichen). |

---

## Previews & Tiling Checks

### 4. `cobbles` (2 × 2 m) — [`cobbles.prompt.txt`](cobbles.prompt.txt)
![cobbles single tile](cobbles.png)
![cobbles 3x3 check](cobbles-check-3x3.png)

### 5. `slate-roof` (2 × 2 m) — [`slate-roof.prompt.txt`](slate-roof.prompt.txt)
![slate-roof single tile](slate-roof.png)
![slate-roof 3x3 check](slate-roof-check-3x3.png)

### 6. `plaster` (2 × 2 m) — [`plaster.prompt.txt`](plaster.prompt.txt)
![plaster single tile](plaster.png)
![plaster 3x3 check](plaster-check-3x3.png)

### 7. `iron` (0.5 × 0.5 m) — [`iron.prompt.txt`](iron.prompt.txt)
![iron single tile](iron.png)
![iron 3x3 check](iron-check-3x3.png)

### 8. `brass` (0.5 × 0.5 m) — [`brass.prompt.txt`](brass.prompt.txt)
![brass single tile](brass.png)
![brass 3x3 check](brass-check-3x3.png)

### 9. `parquet` (2 × 2 m) — [`parquet.prompt.txt`](parquet.prompt.txt)
![parquet single tile](parquet.png)
![parquet 3x3 check](parquet-check-3x3.png)

### 10. `books` (1 × 0.3 m, Horizontal Repeat Only) — [`books.prompt.txt`](books.prompt.txt)
![books single strip](books.png)
![books 3x1 check](books-check-3x1.png)

### 11. `soil-moss` (1 × 1 m) — [`soil-moss.prompt.txt`](soil-moss.prompt.txt)
![soil-moss single tile](soil-moss.png)
![soil-moss 3x3 check](soil-moss-check-3x3.png)
