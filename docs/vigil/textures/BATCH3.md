# Vigil — Villa Furnishing & Interior Textures (Batch 3: 8 Textures)

Eight Gothic interior, prop, and surface textures (`carpet`, `chair-leather`, `curtain-velvet`, `papers`, `portraits`, `stained-glass`, `bricks-sooty`, `kitchen-tiles`) generated from the common structure, style line, and even-light rules of [`parquet.prompt.txt`](parquet.prompt.txt) (conflict-free with `README.md`, `HUNTER.md`, and `BATCH2.md`).

> **Resolution note:** Every asset is saved unmodified as a lossless RGB PNG at the generator's native resolution without synthetic upscaling (`1024 × 1024` for 1:1 square, `1152 × 864` for exact 4:3 `carpet`, and `756 × 1344` for 9:16 `stained-glass`, the closest supported aspect ratio to 1:2).

## Summary & Checks

All four tiling textures (`chair-leather`, `curtain-velvet`, `bricks-sooty`, `kitchen-tiles`) were checked visually on **2 × 2 repeat sheets** (`*-check-2x2.png`) and **50%-offset seam-centered crops**, plus luminance flatness (`4 × 4` block std / range) and wrap-around seam ratios (`Seam MAE / Interior 1-px MAE`):

| # | Texture | Mode | Requested / Native Size | Style Ref | Luma Mean | 4×4 Luma Std / Range | H / V Seam Ratio | Verification Notes |
| ---: | --- | --- | --- | --- | ---: | ---: | ---: | --- |
| 1 | `carpet.png` | Non-tiling | 2048×1536 / **1152×864** (4:3) | [`07-library.jpg`](../concepts/gothic/07-library.jpg) | — | — | — | Complete worn oriental rug from directly above, dark oxblood field, faded ochre & grey-violet medallion, full 4-side border, threadbare patches |
| 2 | `chair-leather.png` | Tiling | 1024 / **1024×1024** | [`07-library.jpg`](../concepts/gothic/07-library.jpg) | 55.7 | 2.07 / 7.40 | 1.31 / 1.32 | Cracked oxblood leather, fine creases, rubbed lighter patches, no buttons/seams; invisible wrap seams on 2×2 & 50%-offset check |
| 3 | `curtain-velvet.png` | Tiling | 1024 / **1024×1024** | [`07-library.jpg`](../concepts/gothic/07-library.jpg) | 49.8 | 0.82 / 3.11 | 1.41 / 1.31 | **Selected v2** (organic non-grid moth wear, dusty heavy dark plum velvet, no folds/hem, invisible seams). Discarded v1 (internal 2×2 quadrant repetition) |
| 4 | `papers.png` | Sheet (4×4) | 2048 / **1024×1024** | [`07-library.jpg`](../concepts/gothic/07-library.jpg) | — | — | — | **Selected v2**: 16 single unfolded yellowed pages on pure black (`max RGB sum <= 12` along `0/256/512/768/1023`), sketches of ghosts, plans, anatomy, no readable words. Discarded v1 (double-page book spreads) |
| 5 | `portraits.png` | Sheet (2×2) | 2048 / **1024×1024** | [`09-portrait-gallery.jpg`](../concepts/gothic/09-portrait-gallery.jpg) | — | — | — | 4 distinct frameless dark Victorian oil portraits of invented gaunt figures with cracked varnish, splitting cleanly along `x=512` and `y=512` |
| 6 | `stained-glass.png` | Non-tiling | 1024×2048 / **756×1344** (9:16) | [`06-house-chapel.jpg`](../concepts/gothic/06-house-chapel.jpg) | — | — | — | One pointed Gothic lancet window with lead lines, violet & sickly yellow-green glass, two pure-black missing panes (`RGB ≈ (0,0,0)`), pure-black outer arch corners |
| 7 | `bricks-sooty.png` | Tiling | 1024 / **1024×1024** | [`02-boiler-cellar.jpg`](../concepts/gothic/02-boiler-cellar.jpg) | 67.1 | 0.74 / 2.47 | 1.89 / 1.95 | **Selected v2**: irregular old dark bricks, crumbling mortar, soot & damp, clean continuous mortar wrap on 2×2 & 50%-offset check. Discarded v1 (vertical half-tile repeat + horizontal seam cut) |
| 8 | `kitchen-tiles.png` | Tiling | 1024 / **1024×1024** | [`07-library.jpg`](../concepts/gothic/07-library.jpg) | 105.5 | 5.13 / 16.37 | 2.86* / 2.21* | Even 6×6 checkerboard of cracked cream & black-green tiles, greasy joints, broken corners; wrap aligns to the pixel on 2×2 & 50%-offset check (*ratio reflects crisp dark grout line along tile boundary vs smooth tile interiors) |

---

## Previews & 2 × 2 Tiling Checks

### 1. `carpet` — [`carpet.prompt.txt`](carpet.prompt.txt)
![carpet](carpet.png)

### 2. `chair-leather` — [`chair-leather.prompt.txt`](chair-leather.prompt.txt)
![chair-leather](chair-leather.png)
![chair-leather 2x2 check](chair-leather-check-2x2.png)

### 3. `curtain-velvet` — [`curtain-velvet.prompt.txt`](curtain-velvet.prompt.txt)
![curtain-velvet](curtain-velvet.png)
![curtain-velvet 2x2 check](curtain-velvet-check-2x2.png)

### 4. `papers` (4 × 4 Sheet) — [`papers.prompt.txt`](papers.prompt.txt)
![papers](papers.png)

### 5. `portraits` (2 × 2 Sheet) — [`portraits.prompt.txt`](portraits.prompt.txt)
![portraits](portraits.png)

### 6. `stained-glass` — [`stained-glass.prompt.txt`](stained-glass.prompt.txt)
![stained-glass](stained-glass.png)

### 7. `bricks-sooty` — [`bricks-sooty.prompt.txt`](bricks-sooty.prompt.txt)
![bricks-sooty](bricks-sooty.png)
![bricks-sooty 2x2 check](bricks-sooty-check-2x2.png)

### 8. `kitchen-tiles` — [`kitchen-tiles.prompt.txt`](kitchen-tiles.prompt.txt)
![kitchen-tiles](kitchen-tiles.png)
![kitchen-tiles 2x2 check](kitchen-tiles-check-2x2.png)
