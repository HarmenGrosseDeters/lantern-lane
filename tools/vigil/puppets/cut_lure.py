#!/usr/bin/env python3
"""The figures of the trial with the light (docs/vigil/lure-trial.md): the night watch and the Küster.

usage: cut_lure.py <folder with the paintings> <folder for the result>

Both are put together from the paintings that cut_puppets.py uses. The night watch gets a hood, a short cape of green loden and a
large lantern, so that nothing is left of the hat, the scarf and the long coat. The Küster is iron in front and cloth behind.
"""
import json
import sys
from pathlib import Path

import cv2
import numpy as np

from cut_puppets import cut, fade_pink, guard, hunter, load, pack


def dye(p, hue, sat, light, where=None):
    """A new colour for cloth, with the painted folds kept. hue 0..179, sat and light are factors."""
    q = p.copy()
    hsv = cv2.cvtColor(q[..., :3], cv2.COLOR_BGR2HSV).astype(np.float32)
    m = np.ones(p.shape[:2], bool) if where is None else where(hsv)
    hsv[..., 0] = np.where(m, hue, hsv[..., 0])
    hsv[..., 1] = np.where(m, np.clip(hsv[..., 1] * sat, 0, 255), hsv[..., 1])
    hsv[..., 2] = np.where(m, np.clip(hsv[..., 2] * light, 0, 255), hsv[..., 2])
    q[..., :3] = cv2.cvtColor(hsv.astype(np.uint8), cv2.COLOR_HSV2BGR)
    return q


def red(hsv):
    return ((hsv[..., 0] > 160) | (hsv[..., 0] < 8)) & (hsv[..., 1] > 40)


def blue(hsv):
    return (hsv[..., 0] > 105) & (hsv[..., 0] < 172) & (hsv[..., 1] > 18)


def larger(p, k):
    pre = p.astype(np.float32)
    pre[..., :3] *= pre[..., 3:] / 255
    q = cv2.resize(pre, None, fx=k, fy=k, interpolation=cv2.INTER_CUBIC).clip(0, 255)
    q[..., :3] = np.where(q[..., 3:] > 1, q[..., :3] * 255 / np.maximum(q[..., 3:], 1), 0).clip(0, 255)
    return q.astype(np.uint8)


def over(base, top, at):
    """Lays one picture on another."""
    x, y = at
    h, w = top.shape[:2]
    part = base[y:y + h, x:x + w].astype(np.float32)
    t = top[: part.shape[0], : part.shape[1]].astype(np.float32)
    a, b = t[..., 3:] / 255, part[..., 3:] / 255
    out = a + b * (1 - a)
    part[..., :3] = (t[..., :3] * a + part[..., :3] * b * (1 - a)) / np.maximum(out, 1e-3)
    part[..., 3:] = out * 255
    base[y:y + h, x:x + w] = part.clip(0, 255).astype(np.uint8)


def paint(shape, poly, light, dark, ink, seams=(), width=2):
    """A flat piece in the manner of the paintings: two tones, folds and a line of ink around it. Four times finer inside."""
    h, w = shape
    big = np.zeros((h * 4, w * 4, 4), np.uint8)
    pts = np.int32(np.array(poly) * 4)
    mask = np.zeros((h * 4, w * 4), np.uint8)
    cv2.fillPoly(mask, [pts], 255)
    x0, x1 = pts[:, 0].min(), pts[:, 0].max()
    fade = np.clip((np.arange(w * 4) - x0) / max(1, x1 - x0), 0, 1)[None, :, None]
    tone = np.array(light, np.float32) * fade + np.array(dark, np.float32) * (1 - fade)
    grain = cv2.GaussianBlur(np.random.default_rng(5).normal(0, 1, (h, w)).astype(np.float32), (0, 0), 5) * 60
    tone = tone + cv2.resize(grain, (w * 4, h * 4))[..., None]
    big[..., :3] = tone.clip(0, 255)
    big[..., 3] = mask
    for a, b, wide in seams:
        cv2.line(big, tuple(int(v * 4) for v in a), tuple(int(v * 4) for v in b), (*ink, 255), int(wide * 4), cv2.LINE_AA)
    big[..., 3] = np.minimum(big[..., 3], mask)
    cv2.polylines(big, [pts], True, (*ink, 255), int(width * 4), cv2.LINE_AA)
    return cv2.resize(big, (w, h), interpolation=cv2.INTER_AREA)


def watch(folder):
    parts, _ = hunter(folder)
    monk = load(folder, "enemy_censerserver")[:, ::-1].copy()   # looks to the right now
    w = monk.shape[1]
    m = lambda pts: [(w - x, y) for x, y in pts]
    loden = lambda p: dye(p, 44, 0.62, 0.80, red)
    k = 1.62
    # the face of the hunter, small and deep in the hood
    hood = larger(loden(cut(monk, m([(120, 0), (188, 0), (190, 30), (194, 44), (182, 60), (170, 78), (156, 80), (134, 72), (118, 40)]))), k)
    face = cut(load(folder, "hunter_sabre"), [(212, 66), (232, 60), (258, 66), (262, 82), (258, 96), (238, 100), (222, 94)])
    face[..., :3] = (face[..., :3] * 0.72).astype(np.uint8)
    face = larger(face, 1.12)
    ys, xs = np.nonzero(face[..., 3] > 20)
    face = face[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    fx, fy = int((w - 158) * k), int(37 * k)
    over(hood, face, (fx, fy))
    rim = larger(loden(cut(monk, m([(120, 32), (140, 32), (156, 46), (166, 70), (160, 76), (148, 52), (138, 40), (122, 40)]))), k)
    over(hood, rim, (0, 0))
    cape = larger(loden(cut(monk, m([(126, 98), (133, 76), (150, 78), (166, 72), (184, 58), (198, 44), (220, 58), (240, 78), (226, 86), (214, 90), (206, 104), (190, 104), (178, 112), (164, 104), (150, 114), (138, 104)]))), 1.95)
    for name in ("arm_l", "fore_l", "arm_r", "fore_r", "torso"):
        p, a, b = parts[name]
        parts[name] = (dye(dye(p, 48, 1.1, 0.80, blue), 16, 0.6, 0.55, red), a, b)
    p, a, b = parts["torso"]
    for name in ("scarf", "coat", "coat2", "lantern"):
        del parts[name]
    for name in ("thigh", "shin"):
        p, a, b = parts[name]
        parts[name] = (dye(p, 18, 1.05, 0.88), a, b)
    parts["head"] = (hood, ((w - 170) * k, 74 * k), ((w - 160) * k, 5 * k))
    parts["cape"] = (cape, ((w - 184) * 1.95, 62 * 1.95), ((w - 184) * 1.95, 100 * 1.95))
    # a skirt of the same loden, no longer than to the knee
    skirt = loden(cut(monk, m([(132, 200), (168, 168), (196, 160), (236, 160), (252, 190), (258, 236), (240, 226), (224, 240), (206, 228), (186, 242), (168, 230), (150, 238), (128, 226)])))
    skirt = larger(skirt, 1.5)
    parts["skirt"] = (skirt, ((w - 200) * 1.5, 164 * 1.5), ((w - 200) * 1.5, 230 * 1.5))
    # the staff of a watchman: plain, without the glow
    p, a, b = parts["staff"]
    parts["staff"] = (dye(p, 14, 0.75, 0.72), a, b)
    # the large lantern: the hanging one, cut from its chain
    lamp = load(folder, "prop_hanging_lantern")
    lamp = cut(lamp, [(0, 104), (129, 104), (129, 375), (0, 375)])
    parts["lantern"] = (larger(lamp, 0.72), (64 * 0.72, 112 * 0.72), (64 * 0.72, 370 * 0.72))
    return parts, False


def keeper(folder):
    parts, _ = guard(folder)
    del parts["pole"], parts["cloth"], parts["thigh"], parts["shin"]
    for name, (p, a, b) in list(parts.items()):
        parts[name] = (dye(p, 14, 1.25, 0.80), a, b)      # old iron, brown and dark
    monk = load(folder, "enemy_censerserver")
    dark = lambda p: dye(p, 134, 0.55, 0.62, red)
    robe = dark(cut(monk, [(163, 140), (196, 130), (232, 136), (252, 165), (252, 186), (262, 208), (296, 228), (302, 295), (255, 306), (180, 306), (112, 300), (124, 250), (128, 212), (146, 180)]))
    parts["robe"] = (larger(robe, 1.12), (200 * 1.12, 150 * 1.12), (190 * 1.12, 300 * 1.12))
    # the cloak on his back: the only side without iron
    cloak = dark(cut(monk, [(196, 134), (226, 130), (246, 150), (250, 186), (262, 208), (296, 228), (302, 295), (268, 306), (246, 296), (226, 308), (208, 298), (196, 240)]))
    cloak = cv2.resize(larger(cloak, 1.1), None, fx=1, fy=1.42, interpolation=cv2.INTER_CUBIC)
    parts["cloak"] = (cloak, (222 * 1.1, 140 * 1.1 * 1.42), (250 * 1.1, 300 * 1.1 * 1.42))
    # the pole with the snuffer: a long shaft, a hook and a cone of brass
    pole = np.zeros((90, 420, 4), np.uint8)
    over(pole, paint((90, 420), [(8, 41), (352, 40), (352, 48), (8, 47)], (70, 104, 140), (40, 62, 88), (14, 18, 24), [((40, 44), (150, 44), 0.8), ((190, 43), (330, 43), 0.7)], 1.6), (0, 0))
    over(pole, paint((90, 420), [(330, 36), (352, 34), (352, 54), (330, 52)], (90, 160, 196), (60, 104, 130), (14, 18, 24), (), 1.6), (0, 0))
    over(pole, paint((90, 420), [(346, 37), (366, 34), (408, 16), (413, 20), (413, 68), (408, 72), (366, 54), (346, 51)], (110, 196, 232), (44, 84, 112), (14, 18, 24),
                     [((374, 32), (374, 56), 1.4), ((400, 22), (400, 66), 1.8)], 2.2), (0, 0))
    over(pole, paint((90, 420), [(338, 38), (344, 20), (360, 8), (376, 8), (372, 14), (360, 15), (350, 24), (346, 38)], (120, 130, 140), (60, 66, 72), (14, 16, 20), (), 1.6), (0, 0))
    pole = pole[:, ::-1].copy()     # everything here still looks to the left
    parts["pole"] = (pole, (420 - 150, 44), (420 - 410, 44))
    return parts, True


def main():
    folder, out = Path(sys.argv[1]), Path(sys.argv[2])
    for make in (watch, keeper):
        sheet, parts = pack(*make(folder))
        cv2.imwrite(str(out / f"{make.__name__}.png"), sheet)
        (out / f"{make.__name__}.json").write_text(json.dumps(parts, indent=1) + "\n")
        print(make.__name__, sheet.shape[1], "x", sheet.shape[0], len(parts), "parts")


if __name__ == "__main__":
    main()
