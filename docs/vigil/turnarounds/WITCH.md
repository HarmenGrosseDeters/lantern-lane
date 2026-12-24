# Vigil — Small Witch: Turnaround Sheet

Unmodified `1344 × 756` (16:9) orthographic character turnaround sheet (`witch.jpg`) for the **Small Witch**, generated strictly from repository concept art ([`hunter-v3.jpg`](hunter-v3.jpg), [`docs/vigil/concepts/gothic/14-rooftop-witch.jpg`](../concepts/gothic/14-rooftop-witch.jpg), and [`docs/vigil/concepts/moonlight/sheet-enemies.jpg`](../concepts/moonlight/sheet-enemies.jpg) — no private photos used) and conflict-free with `README.md` and other turnaround PRs.

## Turnaround Sheet — [`witch.jpg`](witch.jpg)

Four full-body standing views (`Front`, `Left Side`, `Back`, `Three-Quarter`) in neutral A-pose with arms slightly away from the body, empty hands, and feet flat on one baseline, plus her gnarled broom and hanging yellow-green spirit charm bottle standing vertically on the right at 1:1 scale.

- **Selected:** `v1` of 3 generated versions — complete cross-view agreement across every garment and accessory (correct 3D crooked hat-tip chirality across all four views, matching shoulder-length ragged cape & folded hood, laced tunic neckline, horizontal belt + brass-tipped hanging strap + diagonal pouch strap + left-hip leather pouch visible consistently in front/side/back/three-quarter, dark tattered outer skirt over center linen apron, full-scale broom resting on exact feet baseline, and generous `14–50 px` inter-view spacing).
- **Discarded versions:**
  - `v2`: shorter broom (`558 px` vs `600 px`), tighter horizontal gaps (`10 px` next to side view and broom), and wider pale overskirt tails deviating slightly from the darker Gothic silhouette in `14-rooftop-witch.jpg`.
  - `v3`: cross-view cape disagreement — the side-view cape tail hung far longer (to the hip) than the back/front cape length, and the three-quarter cape flared outward unevenly.

### Silhouette Alignment & Cross-View Audit (`witch.jpg` / `v1`)

Bounding boxes extracted per view by thresholding foreground pixels against the local top-edge background sample (`|dR| + |dG| + |dB| > 45`):

| View | `x` span (width) | Gap left | `y` `[top, bot]` | Height | Notes |
| --- | --- | ---: | --- | ---: | --- |
| Front | `[86, 325]` (`240 px`) | 86 px | `[68, 709]` | `642 px` | Crooked dark-violet hat (tip bends to wearer's left / viewer's right) w/ brass buckle, round cape clasp, laced tunic, waist belt + brass-tipped end + diagonal strap to left-hip pouch, leather wrist cuffs, tattered dark skirt w/ center linen panel, olive stockings, cuffed ankle boots |
| Left Side | `[340, 554]` (`215 px`) | 14 px | `[71, 708]` | `638 px` | Hat tip bends backward/left consistently, matching cape hem length & back hood fold, belt + brass-tipped end + left-hip pouch facing viewer, linen front edge & dark layered skirt, cuffed boots |
| Back | `[581, 820]` (`240 px`) | 26 px | `[67, 707]` | `641 px` | Correct mirrored 3D hat chirality (tip bends to viewer's left), matching folded hood & ragged cape hem, single diagonal belt strap to left-hip pouch (viewer's left), 2-tier tattered dark skirt & boots |
| Three-Quarter | `[871, 1097]` (`227 px`) | 50 px | `[69, 711]` | `643 px` | Distinct ~30° turn; exact match on hat buckle/tip, calm neutral face, clasp, laced neckline, belt + brass-tipped end + left-hip pouch, wrist cuffs, skirt layers, and boots |
| Broom & Bottle | `[1139, 1253]` (`115 px`) | 41 px | `[110, 709]` | `600 px` | Gnarled dark-wood broom resting cleanly on feet baseline (`y = 709`) with hanging glass bottle containing pale yellow-green glowing liquid |

- **3 orthographic views (Front / Side / Back):** `4 px` top diff · `2 px` bottom diff · `4 px` height diff.
- **All 4 character views:** `4 px` top diff · `4 px` bottom diff · `5 px` height diff.
- **Zero bounding-box overlap** between any adjacent views (`14–50 px` vertical corridors throughout).

Prompt saved in [`witch.prompt.txt`](witch.prompt.txt).

![Small Witch turnaround](witch.jpg)
