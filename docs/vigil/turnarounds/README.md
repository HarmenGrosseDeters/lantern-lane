# Vigil — Orthographic Hunter Turnaround Sheets (`hunter-v1` to `hunter-v4`)

Four unmodified `1344 × 756` (16:9) orthographic front / left-side / back A-pose turnaround sheets generated from [`sheet-hunter-gear.jpg`](../concepts/moonlight/sheet-hunter-gear.jpg) for 3-view silhouette fitting and projection painting.

- **First choice:** `hunter-v3.jpg` — tightest vertical registration (`1 px` top diff, `0 px` bottom diff, `1 px` height diff) and widest A-pose arm clearance.
- **Second choice:** `hunter-v4.jpg` — cleanest simplified silhouette (flat belt pouches all around instead of round hanging back salt bags, crisp single-boot side profile, `2 px` height diff).

## Silhouette Alignment Measurements

Bounding boxes extracted per third (`Front`, `Left Side`, `Back`) by thresholding foreground pixels against the top-left background sample (`|dR| + |dG| + |dB| > 45`):

| File | Choice | Resolution | Front `[top, bot, H]` | Side `[top, bot, H]` | Back `[top, bot, H]` | Top Diff | Bottom Diff | Height Diff | Notes |
| --- | --- | --- | --- | --- | --- | ---: | ---: | ---: | --- |
| [`hunter-v3.jpg`](hunter-v3.jpg) | **1st** | 1344 × 756 | `[72, 707, 636]` | `[71, 707, 637]` | `[72, 707, 636]` | **1 px** | **0 px** | **1 px** | Best vertical registration across all landmarks; widest A-pose arm clearance; symmetric hip pouches + 4 back salt pouches (far boot toe peeks slightly behind near boot in side view) |
| [`hunter-v4.jpg`](hunter-v4.jpg) | **2nd** | 1344 × 756 | `[57, 723, 667]` | `[55, 722, 668]` | `[57, 722, 666]` | 2 px | 1 px | 2 px | Simplest silhouette hull (flat square belt pouches all around, no protruding round back bags); crisp single-boot side profile |
| [`hunter-v2.jpg`](hunter-v2.jpg) | — | 1344 × 756 | `[55, 722, 668]` | `[54, 722, 669]` | `[56, 721, 666]` | 2 px | 1 px | 3 px | Sheet-faithful (4 back salt pouches + single right-hip holster pouch); crisp single-boot side profile |
| [`hunter-v1.jpg`](hunter-v1.jpg) | — | 1344 × 756 | `[56, 723, 668]` | `[54, 722, 669]` | `[57, 722, 666]` | 3 px | 1 px | 3 px | Sheet-faithful (4 back salt pouches + single right-hip holster pouch); crisp single-boot side profile |

## Exact Prompt

Saved in [`hunter.prompt.txt`](hunter.prompt.txt):

```text
Use the attached character sheet. Show this hunter three times side by side in one wide image: exactly from the front, exactly from the left side, exactly from the back. Identical figure, clothes, colours and proportions in all three. Same height, feet on one line, hat tops on one line. Neutral A-pose, arms slightly away from the body, legs slightly apart, hands empty. No lantern, no weapon. Orthographic view, no perspective. Plain light grey background, soft even light, no shadows, no fog, no glow. Nothing cut off, no text. Highest resolution.
```

## Sheets

### 1st Choice — `hunter-v3.jpg`

![hunter-v3](hunter-v3.jpg)

### 2nd Choice — `hunter-v4.jpg`

![hunter-v4](hunter-v4.jpg)

### `hunter-v2.jpg`

![hunter-v2](hunter-v2.jpg)

### `hunter-v1.jpg`

![hunter-v1](hunter-v1.jpg)
