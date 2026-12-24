# Vigil — Blind Bell-Ringer: Turnaround Sheet

Unmodified `1344 × 756` (16:9) orthographic character turnaround sheet (`bell-ringer.jpg`) for the **blind Bell-Ringer**, matching the faceted low-poly hand-painted style of [`hunter-v3.jpg`](hunter-v3.jpg) and [`docs/vigil/concepts/gothic/13-belfry-bellringer.jpg`](../concepts/gothic/13-belfry-bellringer.jpg) (conflict-free with `README.md` and other turnaround PRs).

## Turnaround Sheet — [`bell-ringer.jpg`](bell-ringer.jpg)

Four full-body views (`Front`, `Left Side`, `Back`, `Three-Quarter`) in neutral A-pose with arms slightly away from the body and empty hands, plus her separate upright tarnished-bronze bell-hammer on the far right at 1:1 scale.

- **Selected:** `v3` of 3 generated versions — the only version with exact cross-view agreement on every chest bell, waist bell, shoulder X-rope harness (both front and back), tattered mantle/robe tiers, forearm wraps, and realistic bell-hammer scale, with generous clear gaps (`17–32 px`) between all five items.
- **Discarded versions:**
  - `v1`: asymmetric chest bell count (1 + 1 + 2 = 4) and waist-bell disagreement between front (4 bells) and three-quarter (3 bells); back shoulder rope lacked the X-cross.
  - `v2`: asymmetric chest bell cluster (1 + 2), waist-bell disagreement between front (4 bells) and three-quarter (3 bells), missing back shoulder ropes, and oversized bell-hammer head.

### Silhouette Alignment & Cross-View Audit (`bell-ringer.jpg` / `v3`)

Bounding boxes extracted per view by thresholding foreground pixels against the local top-edge background sample (`|dR| + |dG| + |dB| > 45`):

| View | `x` span (width) | Gap left | `y` `[top, bot]` | Height | Notes |
| --- | --- | ---: | --- | ---: | --- |
| Front | `[83, 353]` (`271 px`) | 83 px | `[71, 708]` | `638 px` | Solid eyeless bronze blind bell-mask, U-chest rope + X-harness, 3 symmetric chest bells, waist knot & tassel, 2 + 2 symmetric hip bells, wrapped forearms, 2-tier tattered violet-charcoal robes, wrapped shins & leather boots |
| Left Side | `[385, 537]` (`153 px`) | 31 px | `[74, 707]` | `634 px` | Matching mask profile, shoulder rope, 2 visible chest bells (center + left, right occluded), front waist tassel, left-hip bell, wrapped forearm & shin |
| Back | `[563, 831]` (`269 px`) | 25 px | `[71, 707]` | `637 px` | Matching pointed hood, tattered mantle, full X-crossed shoulder ropes continuing to the waist rope, outer left/right hip bells peeking symmetrically, matching 2-tier tattered skirt & boots |
| Three-Quarter | `[864, 1108]` (`245 px`) | 32 px | `[72, 710]` | `639 px` | Distinct ~30° turn; exact match on eyeless bronze mask, 3 symmetric chest bells, X-harness, waist knot/tassel, 2 + 2 hip bells, wraps, and tattered robes |
| Bell-Hammer | `[1126, 1290]` (`165 px`) | 17 px | `[295, 705]` | `411 px` | Separate upright oak shaft resting on feet baseline with embossed tarnished-bronze bell-hammer head & clapper |

- **3 orthographic views (Front / Side / Back):** `3 px` top diff · `1 px` bottom diff · `4 px` height diff.
- **All 4 character views:** `3 px` top diff · `3 px` bottom diff · `5 px` height diff.
- **Zero bounding-box overlap** between any adjacent views (`17–32 px` vertical corridors throughout).

Prompt saved in [`bell-ringer.prompt.txt`](bell-ringer.prompt.txt).

![Blind Bell-Ringer turnaround](bell-ringer.jpg)
