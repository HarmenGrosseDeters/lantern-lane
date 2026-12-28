#!/usr/bin/env python3
"""Makes the layers of the duel's cellar (docs/vigil/cellar-depth-trial.md) out of single paintings.

usage: cellar_layers.py <the whole painting> <folder with 1-back, 2-machines, 3-props, 4-arcade and, if there is one, 5-front> <folder for the result>
needs: pip install opencv-python-headless numpy

The first painting is taken as it is. The others show their things on plain green. Each one is laid on the whole painting, so it does not matter if it came out a little
larger or moved. For each layer this writes the colours, a relief (which way every spot faces, read from the brush strokes) and the outlines,
which the game rounds off. Places are pixels of the game: 104 for one metre.
"""
import json
import sys
from pathlib import Path

import cv2
import numpy as np

SCALE, LEFT, TOP = 1.32, -50.0, 596 - 636 * 1.32    # from the whole painting (1344 wide) to the game
# where the wall meets the floor in the first painting, from left to right, and the pillars that stand further in front
GROUND = [(0, 640), (74, 636), (84, 609), (245, 578), (545, 577), (612, 575), (660, 550), (692, 546), (736, 527), (819, 527), (827, 578), (889, 578), (897, 528),
          (1005, 528), (1030, 545), (1100, 551), (1142, 577), (1262, 604), (1272, 636), (1344, 640)]
WIDE = 2688                                         # no layer gets finer than this


def load(folder, name):
    for end in (".png", ".jpg", ".jpeg", ".webp"):
        if (folder / (name + end)).exists():
            return cv2.imread(str(folder / (name + end)))
    return None


def key(im):
    """How solid every spot is, and the colours without the green that shone onto the edges."""
    f = im.astype(np.float32)
    b, g, r = f[..., 0], f[..., 1], f[..., 2]
    more = g - np.maximum(b, r)
    a = np.clip(1 - (more - 24) / 90, 0, 1)
    f[..., 1] = np.minimum(g, np.maximum(b, r) + 6 * a)
    a[a < 0.06] = 0
    solid = (a > 0.5).astype(np.uint8)
    n, label, stats, _ = cv2.connectedComponentsWithStats(solid)
    for i in range(1, n):
        if stats[i, cv2.CC_STAT_AREA] < 400:
            a[cv2.dilate((label == i).astype(np.uint8), np.ones((5, 5))) > 0] = 0
    # the outermost line of a painting is mixed with green: there the green may not be more than what lies between red and blue,
    # and the colours come from a little further in, wherever there is something further in
    inner = cv2.erode((a > 0.97).astype(np.uint8), np.ones((3, 3)), iterations=2).astype(np.float32)
    f[..., 1] = np.where(inner > 0, f[..., 1], np.minimum(f[..., 1], (f[..., 0] + f[..., 2]) / 2))
    there = cv2.GaussianBlur(inner, (0, 0), 2)
    near = cv2.GaussianBlur(f * inner[..., None], (0, 0), 2) / np.maximum(there, 1e-3)[..., None]
    much = np.clip(there * 5, 0, 1) * (1 - inner) * np.clip((1 - a) * 4, 0.35, 1)
    # what is left of the ink line stays: the colour from further in is only used darkened
    f += (near * 0.6 - f) * much[..., None]
    return f, a


def lay(im, whole, solid):
    """The painting, moved and stretched until it lies on the whole one."""
    h, w = whole.shape[:2]
    small = cv2.resize(im, (w, h), interpolation=cv2.INTER_AREA)
    mask = (cv2.resize(solid, (w, h), interpolation=cv2.INTER_AREA) > 0.9).astype(np.uint8) * 255
    grey = lambda x: cv2.GaussianBlur(cv2.cvtColor(x, cv2.COLOR_BGR2GRAY).astype(np.float32) / 255, (0, 0), 1.5)
    try:
        # looks for the things of this layer in the whole painting
        sure, warp = cv2.findTransformECC(grey(whole), grey(small), np.eye(2, 3, dtype=np.float32), cv2.MOTION_AFFINE, (3, 120, 1e-5), mask, 5)
    except cv2.error:
        print("   could not be laid on the whole painting, stays as it is")
        return np.eye(2, 3, dtype=np.float32), 0
    return warp, sure


def even(f, a):
    """Takes out most of the light that was painted in, because the game brings its own."""
    grey = f.mean(axis=2)
    # the light changes slowly, so an eighth of the size is enough to find it
    h, w = a.shape
    little = lambda x: cv2.resize(x, (w // 8, h // 8), interpolation=cv2.INTER_AREA)
    wide = w / 8 / 15
    much = little(a) + 1e-3
    glow = cv2.GaussianBlur(little(f * a[..., None]), (0, 0), wide) / cv2.GaussianBlur(much, (0, 0), wide)[..., None]
    glow = np.maximum(cv2.resize(glow, (w, h), interpolation=cv2.INTER_LINEAR), 1)
    flat = glow.mean(axis=2, keepdims=True)
    # the hue of the glow comes nearer to that of the whole painting, and its brightness becomes more even
    whole = (f * a[..., None]).reshape(-1, 3).sum(0)
    f = np.maximum(f, 0) * (whole / whole.mean() * flat / glow) ** 0.6
    middle = float((grey * a).sum() / max(a.sum(), 1))
    return np.clip(f * (middle / np.maximum(flat, 6)) ** 0.33, 0, 255)


def relief(f, a):
    """Bright strokes stand out, dark lines are grooves. Fine, middle and coarse forms count together."""
    grey = cv2.cvtColor(np.clip(f, 0, 255).astype(np.uint8), cv2.COLOR_BGR2GRAY).astype(np.float32) / 255
    grey = np.sqrt(grey) * a + 0.4 * (1 - a)
    k = f.shape[1] / WIDE
    x = y = 0
    for size, much in ((1.6, 5.0), (4.0, 9.0), (11.0, 15.0)):
        soft = cv2.GaussianBlur(grey, (0, 0), size * k)
        x = x - cv2.Sobel(soft, cv2.CV_32F, 1, 0) / 8 * much * k
        y = y - cv2.Sobel(soft, cv2.CV_32F, 0, 1) / 8 * much * k
    long = np.sqrt(x * x + y * y + 1)
    # red: to the right, green: up, blue: to the viewer
    return np.dstack([1 / long, -y / long, x / long]) * 127.5 + 127.5


def outlines(a, k):
    """Around everything solid, in pixels of the game, with few corners."""
    m = cv2.dilate((a > 0.35).astype(np.uint8), np.ones((5, 5)))
    m = cv2.morphologyEx(m, cv2.MORPH_CLOSE, np.ones((9, 9)))
    found, tree = cv2.findContours(m, cv2.RETR_CCOMP, cv2.CHAIN_APPROX_NONE)
    out = []
    for i, c in enumerate(found):
        if tree[0][i][3] >= 0 or cv2.contourArea(c) < 900:
            continue
        holes, j = [], tree[0][i][2]
        while j >= 0:
            if cv2.contourArea(found[j]) > 900:
                holes.append(points(found[j], k))
            j = tree[0][j][0]
        out.append({"outer": points(c, k), "holes": holes})
    return out


def points(c, k):
    c = cv2.approxPolyDP(c, 2.2, True)[:, 0].astype(float)
    return [[round(x * k * SCALE + LEFT, 1), round(y * k * SCALE + TOP, 1)] for x, y in c]


def lengthen(f, a, x, to, k):
    """Pipes that end at a pillar in the painting go on straight behind it: from the column x to the column "to" of the whole painting."""
    x, to, way = round(x / k), round(to / k), 1 if to > x else -1
    colour, solid = f[:, x - 2:x + 3].mean(axis=1), a[:, x]
    for c in range(x, max(-1, min(to, f.shape[1] - 1)), way):
        f[:, c], a[:, c] = np.where(solid[:, None] > 0.02, colour, f[:, c]), np.maximum(solid, a[:, c] if c == x else 0)


def main():
    whole = cv2.imread(sys.argv[1])
    src, out = Path(sys.argv[2]), Path(sys.argv[3])
    out.mkdir(parents=True, exist_ok=True)
    about = {}
    for name in ("1-back", "2-machines", "3-props", "4-arcade", "5-front"):
        im = load(src, name)
        if im is None:
            print(name, "is not there")
            continue
        wide = min(WIDE, im.shape[1])
        tall = round(wide * whole.shape[0] / whole.shape[1])
        im = cv2.resize(im, (wide, tall), interpolation=cv2.INTER_AREA if wide < im.shape[1] else cv2.INTER_CUBIC)
        f, a = (im.astype(np.float32), np.ones(im.shape[:2], np.float32)) if name == "1-back" else key(im)
        k = whole.shape[1] / wide
        if name not in ("1-back", "5-front"):
            warp, sure = lay(im, whole, a)
            moved = np.abs(warp - np.eye(2, 3)).max()
            if sure > 0.6 and moved > 0.0005:
                big = warp.copy()
                big[:, 2] /= k
                f = cv2.warpAffine(f, big, (wide, tall), flags=cv2.INTER_CUBIC | cv2.WARP_INVERSE_MAP, borderMode=cv2.BORDER_REPLICATE)
                a = cv2.warpAffine(a, big, (wide, tall), flags=cv2.INTER_LINEAR | cv2.WARP_INVERSE_MAP)
            print(f"{name}: fits {sure:.3f}, moved {warp[0, 2]:.1f}, {warp[1, 2]:.1f}, stretched {warp[0, 0]:.4f}, {warp[1, 1]:.4f}")
        if name == "2-machines":
            lengthen(f, a, 411, 495, k)
            lengthen(f, a, 66, 0, k)
        f = even(f, a)
        r = relief(f, a)
        ys, xs = np.where(a > 0.02)
        x0, x1, y0, y1 = max(0, xs.min() - 4), min(wide, xs.max() + 5), max(0, ys.min() - 4), min(tall, ys.max() + 5)
        # the game never looks higher than this
        y0 = max(y0, int((-150 - TOP) / SCALE / k))
        short = name.split("-")[1]
        colour = np.dstack([f, a * 255])[y0:y1, x0:x1].round().clip(0, 255).astype(np.uint8)
        if short == "back":
            colour = colour[..., :3]
        cv2.imwrite(str(out / f"{short}.png"), colour, [cv2.IMWRITE_PNG_COMPRESSION, 9])
        cv2.imwrite(str(out / f"{short}_relief.png"), r[y0:y1, x0:x1].round().clip(0, 255).astype(np.uint8), [cv2.IMWRITE_PNG_COMPRESSION, 9])
        about[short] = {
            "rect": [round(float(v), 2) for v in (x0 * k * SCALE + LEFT, y0 * k * SCALE + TOP, (x1 - x0) * k * SCALE, (y1 - y0) * k * SCALE)],
            "outlines": [] if short == "back" else outlines(a, k)
        }
    about["back"]["ground"] = [[round(x * SCALE + LEFT, 1), round(y * SCALE + TOP, 1)] for x, y in GROUND]
    (out / "layers.json").write_text(json.dumps(about, separators=(",", ":")))
    print({n: (len(l["outlines"]), sum(len(o["outer"]) for o in l["outlines"])) for n, l in about.items()})


if __name__ == "__main__":
    main()
