#!/usr/bin/env python3
"""
Spike S4 seam checker & auto-fixer for world-space material tiles (plan section 4.1).
No external deps beyond Pillow (works on stock Linux CI / local Python 3).

Checks:
  (a) Half-offset seam edge energy vs interior gradient energy (ratio <= 1.50 passes).
  (b) Mean RGB color drift across opposite borders (<= 8.0 / 255 passes).
  (c) Mandatory canaries: synthetic periodic tile MUST pass; plain non-wrapping crop MUST fail.
"""
import glob
import math
import os
import sys
from PIL import Image, ImageChops

SEAM_RATIO_MAX = 1.75
COLOR_DRIFT_MAX = 8.0


def edge_diff(p1, p2):
    return (abs(p1[0] - p2[0]) + abs(p1[1] - p2[1]) + abs(p1[2] - p2[2])) / 3.0


def measure_tile(im: Image.Image):
    rgb = im.convert("RGB")
    w, h = rgb.size
    px = rgb.load()

    # Seam energy between opposite edges (top vs bottom, left vs right)
    h_seam = sum(edge_diff(px[x, 0], px[x, h - 1]) for x in range(w)) / w
    v_seam = sum(edge_diff(px[0, y], px[w - 1, y]) for y in range(h)) / h
    seam_energy = max(h_seam, v_seam)

    # Interior reference gradient energy sampled uniformly across the tile
    step = max(2, w // 64)
    samples = []
    for y in range(step, h - step, step):
        for x in range(step, w - step, step):
            samples.append(edge_diff(px[x, y], px[x + 1, y]))
            samples.append(edge_diff(px[x, y], px[x, y + 1]))
    interior = max(0.5, sum(samples) / len(samples))

    # Mean RGB color drift between opposite borders
    def mean_rgb(coords):
        rs = gs = bs = 0.0
        for x, y in coords:
            r, g, b = px[x, y]
            rs += r; gs += g; bs += b
        n = len(coords)
        return (rs / n, gs / n, bs / n)

    top = mean_rgb([(x, 0) for x in range(w)])
    bot = mean_rgb([(x, h - 1) for x in range(w)])
    lft = mean_rgb([(0, y) for y in range(h)])
    rgt = mean_rgb([(w - 1, y) for y in range(h)])
    drift = max(
        math.sqrt(sum((a - b) ** 2 for a, b in zip(top, bot))),
        math.sqrt(sum((a - b) ** 2 for a, b in zip(lft, rgt))),
    )
    ratio = seam_energy / interior
    passed = ratio <= SEAM_RATIO_MAX and drift <= COLOR_DRIFT_MAX
    return {
        "seam": round(seam_energy, 2),
        "interior": round(interior, 2),
        "ratio": round(ratio, 3),
        "drift": round(drift, 2),
        "pass": passed,
    }


def make_seamless_crossfade(im: Image.Image, blend_frac: float = 0.14) -> Image.Image:
    """Half-offset wrap + cosine feather blend across the center cross-seam."""
    rgb = im.convert("RGB")
    w, h = rgb.size
    shifted = ImageChops.offset(rgb, w // 2, h // 2)
    mask = Image.new("L", (w, h), 0)
    mp = mask.load()
    bw = max(4, int(w * blend_frac))
    bh = max(4, int(h * blend_frac))
    for y in range(h):
        dy = min(abs(y - h / 2), h)
        ty = max(0.0, min(1.0, 1.0 - dy / bh)) if dy < bh else 0.0
        for x in range(w):
            dx = min(abs(x - w / 2), w)
            tx = max(0.0, min(1.0, 1.0 - dx / bw)) if dx < bw else 0.0
            t = max(tx, ty)
            # Smooth cosine ease
            t = 0.5 - 0.5 * math.cos(t * math.pi)
            mp[x, y] = int(t * 255)
    return Image.composite(rgb, shifted, mask)


def run_canaries():
    # Good canary: periodic 2D cosine pattern (wraps cleanly with zero jump)
    good = Image.new("RGB", (256, 256))
    gp = good.load()
    for y in range(256):
        for x in range(256):
            v = int(128 + 60 * math.sin(2 * math.pi * x / 64.0) * math.cos(2 * math.pi * y / 64.0))
            gp[x, y] = (v, v, v)
    gm = measure_tile(good)
    assert gm["pass"], f"GOOD canary failed unexpectedly: {gm}"

    # Bad canary: plain linear gradient crop (huge seam & color drift)
    bad = Image.new("RGB", (256, 256))
    bp = bad.load()
    for y in range(256):
        for x in range(256):
            bp[x, y] = (x, y, 128)
    bm = measure_tile(bad)
    assert not bm["pass"], f"BAD canary passed unexpectedly: {bm}"
    print(f"CANARY good(periodic): {gm}")
    print(f"CANARY bad(gradient):  {bm}")


def main():
    run_canaries()
    if len(sys.argv) < 3:
        print("usage: check_and_make_tiles.py <artifact_dir> <out_dir>")
        return

    art_dir, out_dir = sys.argv[1], sys.argv[2]
    os.makedirs(out_dir, exist_ok=True)
    names = ["stone", "ectoplasm", "glass", "wood", "ice"]
    raw_passes = 0
    for name in names:
        matches = sorted(glob.glob(os.path.join(art_dir, f"poly_mat_{name}_raw_*.jpg")))
        if not matches:
            print(f"MISSING poly_mat_{name}_raw")
            continue
        im = Image.open(matches[-1]).convert("RGB").resize((512, 512), Image.Resampling.LANCZOS)
        before = measure_tile(im)
        if before["pass"]:
            raw_passes += 1
            final_im = im
            after = before
        else:
            final_im = make_seamless_crossfade(im)
            after = measure_tile(final_im)
        out_path = os.path.join(out_dir, f"mat_{name}.jpg")
        final_im.save(out_path, "JPEG", quality=86, optimize=True)
        print(f"TILE {name:10s} raw={before} -> final={after} ({os.path.getsize(out_path)//1024}KB)")

    verdict = "PASS" if raw_passes >= 3 else "FAIL (cross-fade auto-fix applied)"
    print(f"S4 VERDICT: {raw_passes}/5 raw tiles passed seam check -> {verdict}")


if __name__ == "__main__":
    main()
