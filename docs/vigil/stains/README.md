# Vigil — Surface Stain Overlays

Six isolated dark Gothic surface stain overlays centred on pure `#000000` black backgrounds, intended to break up tiling repetition across stone walls, plaster, ironwork, and damp flagstones without casting shadows or touching any border.

Multiple candidates were generated per stain and checked for pure-black margins (zero edge contact, outer 8 px frame verified `#000000` so `ClampToEdge` never streaks) and composited directly onto `wall-stone-plain.png` and `floor-slabs-plain.png` to verify natural blending.

| # | Stain | Subject | Native Size | Border Max / Mean | Clear Margin % (L / R / T / B) | Peak Luma | Selection Notes |
| ---: | --- | --- | --- | ---: | --- | ---: | --- |
| 1 | `moss-corner` | Moss growing in a corner | 1024 × 1024 | 0 / 0.00 | 17.8 / 16.8 / 17.8 / 18.7 | 167.0 | **Selected v3** (flat organic triangular corner moss & damp olive lichen with feathery edges; zero painted stone behind it). Discarded v1 (painted 3D stone blocks) & v2 (heavier L-bar). |
| 2 | `rust-bolt` | Rust running down from a bolt | 1024 × 1024 | 0 / 0.00 | 40.9 / 39.5 / 17.2 / 4.5 | 200.6 | **Selected v2** (corroded forged square Gothic iron washer & bolt head with streaked iron-oxide drips fading smoothly to black). Also clean: v1 (slimmer hex bolt). |
| 3 | `lime-streaks` | Pale lime streaks from dripping water | 1024 × 1024 | 0 / 0.00 | 32.3 / 33.4 / 7.7 / 8.2 | 244.6 | **Selected v1** (pure chalky off-white/grey calcified mineral efflorescence drip trails). Discarded v2 (slight lime-green tint at the seepage crown). |
| 4 | `soot-torch` | Soot above a torch | 1024 × 1024 | 0 / 0.00 | 24.8 / 25.6 / 12.3 / 9.0 | 85.3 | **Selected v3** (flat powdery charcoal & warm ash wall smudge fanning softly upward from a narrow base; zero flame or wall). Discarded v1 (harder diagonal dry-brush edges) & v2 (flame-shaped smoke wisp). |
| 5 | `cracks-stone` | A web of cracks in stone | 1024 × 1024 | 0 / 0.00 | 6.9 / 6.8 / 5.4 / 6.2 | 179.2 | **Selected v2** (bold angular cut-stone fracture network with chipped grey-violet dust edges tapering cleanly to hairline tips). Discarded v1 (finer spidery branching). |
| 6 | `puddle-edge` | A dirty puddle's edge | 1024 × 1024 | 0 / 0.00 | 8.5 / 8.6 / 9.8 / 8.7 | 172.7 | **Selected v2** (delicate irregular concentric water-tide silt rims & fine grit speckles fading softly both inward and outward). Discarded v1 (thick solid ring) & v3 (heavier crust edge). |

---

## Composite Preview on Vigil Surfaces

Each stain overlaid onto `wall-stone-plain.png` (top row & bottom-left) and `floor-slabs-plain.png` (bottom-middle & bottom-right):

![Stains composite preview](stains-composite-preview.png)

---

## Individual Stains & Exact Prompts

### 1. `moss-corner` — [`moss-corner.prompt.txt`](moss-corner.prompt.txt)
![moss-corner](moss-corner.png)

### 2. `rust-bolt` — [`rust-bolt.prompt.txt`](rust-bolt.prompt.txt)
![rust-bolt](rust-bolt.png)

### 3. `lime-streaks` — [`lime-streaks.prompt.txt`](lime-streaks.prompt.txt)
![lime-streaks](lime-streaks.png)

### 4. `soot-torch` — [`soot-torch.prompt.txt`](soot-torch.prompt.txt)
![soot-torch](soot-torch.png)

### 5. `cracks-stone` — [`cracks-stone.prompt.txt`](cracks-stone.prompt.txt)
![cracks-stone](cracks-stone.png)

### 6. `puddle-edge` — [`puddle-edge.prompt.txt`](puddle-edge.prompt.txt)
![puddle-edge](puddle-edge.png)
