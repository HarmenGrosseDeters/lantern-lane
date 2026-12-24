# Vigil — Küster in Full Armour: Turnaround & Close-Up Sheets

Unmodified `1344 × 756` (16:9) orthographic character turnaround sheet (`kuester.jpg`) and matching 2 × 2 armour/weapon close-up sheet (`kuester-details.jpg`) for the **Küster** (Verger) in full tarnished-brass and dark-iron plate, matching the faceted low-poly hand-painted style of [`hunter-v3.jpg`](hunter-v3.jpg) and [`docs/vigil/concepts/gothic/`](../concepts/gothic/01-crypt.jpg) (conflict-free with `README.md` and other turnaround PRs).

## 1. Main Turnaround Sheet — [`kuester.jpg`](kuester.jpg)

Four full-body views (`Front`, `Left Side`, `Back`, `Three-Quarter`) in neutral A-pose with arms slightly away from the body and empty gauntleted hands, plus the separate full-length candle-snuffer pole on the right at the same scale.

- **Selected:** `v2` of 4 generated versions (tightest cross-view plate/seam agreement, cleanest vertical registration across all four views, and zero horizontal bounding-box overlap between all five items).
- **Discarded versions:**
  - `v1`: side and back views added a central brass vertical skirt strap absent from the front flank seams, and the three-quarter view was only lightly rotated (~15°).
  - `v3`: added bright glowing eyes inside the hood opening instead of a dark hollow face opening with pale blue glow, exposed bare spectral elbows, and crowded the front/side silhouettes.
  - `v4`: horizontal bounding-box overlap between front hand / side hem (`5 px`) and side hem / back hand (`11 px`), slightly looser bottom-line spread (`5 px` vs `4 px`).

### Silhouette Alignment & Cross-View Audit (`kuester.jpg` / `v2`)

Bounding boxes extracted per view by thresholding foreground pixels against the local top-edge background sample (`|dR| + |dG| + |dB| > 45`):

| View | `x` span (width) | Gap left | `y` `[top, bot]` | Height | Notes |
| --- | --- | ---: | --- | ---: | --- |
| Front | `[124, 416]` (`293 px`) | 124 px | `[73, 709]` | `637 px` | Hollow hood w/ pale blue glow, V-collar brass trim, central brass rib, 2 upper-arm lames, beveled waist fauld, 2 brass front-slit straps + riveted iron panel seams, 2 brass horizontal hoops, left-hip key ring |
| Left Side | `[445, 631]` (`187 px`) | 28 px | `[74, 709]` | `636 px` | Exact match on hood, pauldron, 2 upper-arm lames, vambrace brass cuff, waist fauld, riveted iron vertical panel seams, both horizontal brass hoops, and left-hip key ring |
| Back | `[639, 929]` (`291 px`) | 7 px | `[73, 707]` | `635 px` | Exact match on pointed hood, brass collar & spine rib, pauldrons, 2 upper-arm lames, vambrace cuffs, waist fauld, riveted iron vertical seams (no mismatched brass center seam), both horizontal brass hoops, left-hip key ring |
| Three-Quarter | `[948, 1203]` (`256 px`) | 18 px | `[74, 711]` | `638 px` | Distinct ~30° turn; all plates, seams, hoops, gauntlets, and left-hip key ring agree 1-to-1 |
| Snuffer Pole | `[1205, 1286]` (`82 px`) | 1 px | `[86, 700]` | `615 px` | Separate upright dark-wood shaft with iron rivet bands, brass ferrule, 3 upper brass rings, flared hollow tarnished-brass bell snuffer (no spikes) |

- **3 orthographic views (Front / Side / Back):** `1 px` top diff · `2 px` bottom diff · `2 px` height diff.
- **All 4 character views:** `1 px` top diff · `4 px` bottom diff · `3 px` height diff.
- **Plate & landmark agreement:** identical counts across all four views for hood, V-collar, pauldrons, upper-arm lames (2), vambrace brass cuffs (1), beveled waist fauld, horizontal skirt hoops (2), vertical front-slit brass trims (2) vs riveted iron side/back panel seams, and left-hip key-ring placement.

Prompt saved in [`kuester.prompt.txt`](kuester.prompt.txt).

![Küster turnaround](kuester.jpg)

---

## 2. Armour & Weapon Close-Ups — [`kuester-details.jpg`](kuester-details.jpg)

2 × 2 detail study anchored directly to `kuester.jpg`: **hooded helmet**, **chest cuirass**, **articulated gauntlet**, and **flared brass snuffer head**.

- **Selected:** `v2` of 3 generated versions — all four close-ups float cleanly without straight-edge frame cropping and match `kuester.jpg` plate-for-plate (riveted dark-iron gorget under pointed hood with pale blue inner glow, full beveled waist fauld silhouette on chest cuirass, 5-finger articulated riveted iron gauntlet with brass vambrace cuff, and flared soot-darkened tarnished brass bell snuffer on riveted wood shaft).
- **Discarded versions:** `v1` cropped all four close-ups flat along panel/canvas edges; `v3` clipped the chest study sharply across the forearms and belt.

Prompt saved in [`kuester-details.prompt.txt`](kuester-details.prompt.txt).

![Küster close-up details](kuester-details.jpg)
