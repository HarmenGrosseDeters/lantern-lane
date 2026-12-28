#!/usr/bin/env python3
"""The night watch as parts that bend (docs/vigil/bend-trial.md): whole limbs instead of pieces, and a list of outlines and joints.

usage: bend_watch.py <folder with the paintings> <folder for the result>

It uses the same paintings and colours as cut_lure.py. An arm is one part from shoulder to hand here, exactly as it was painted, so there
is no seam at the elbow. The game covers each outline with triangles and hangs them on bones.
"""
import json
import sys
from pathlib import Path

import cv2
import numpy as np

from cut_lure import dye, larger, over, red, watch
from cut_puppets import cut, load, pack


def whole(*parts):
    """Pieces of one painting, back in one part."""
    q = parts[0].copy()
    for p in parts[1:]:
        over(q, p, (0, 0))
    return q


def smooth(p):
    """The paintings were cut out with steps along the edge. Rounds them off."""
    q = p.copy()
    a = cv2.GaussianBlur(p[..., 3], (0, 0), 1.6).astype(np.float32)
    q[..., 3] = np.clip((a - 88) * 2.6, 0, 255)
    known = (p[..., 3] < 200).astype(np.uint8)
    # what becomes visible beside the old edge needs a colour
    near = cv2.inpaint(p[..., :3], known & (cv2.dilate(p[..., 3], np.ones((9, 9))) > 0).astype(np.uint8), 3, cv2.INPAINT_TELEA)
    q[..., :3] = np.where(known[..., None] > 0, near, p[..., :3])
    return q


def largest(p):
    """Only the largest piece of a part; crumbs from the cutting are left out."""
    n, label, stats, _ = cv2.connectedComponentsWithStats((p[..., 3] > 6).astype(np.uint8), connectivity=8)
    q = p.copy()
    if n > 2:
        q[label != 1 + np.argmax(stats[1:, cv2.CC_STAT_AREA])] = 0
    return q


def without(p, corners, polygons):
    """Paints a thing on a cloth over. The polygons count from the corner of what is painted."""
    m = np.zeros(p.shape[:2], np.uint8)
    for poly in polygons:
        cv2.fillPoly(m, [np.int32(np.array(poly) + corners)], 255)
    m[p[..., 3] < 200] = 0
    q = p.copy()
    q[..., :3] = cv2.inpaint(p[..., :3], m, 7, cv2.INPAINT_TELEA)
    # the painted grain comes from the cloth lower down, or the place would look polished
    low = np.roll(p[..., :3].astype(np.float32), -110, axis=0)
    grain = low - cv2.GaussianBlur(low, (0, 0), 7)
    q[..., :3] = np.where(m[..., None] > 0, np.clip(q[..., :3] + 0.8 * grain, 0, 255), q[..., :3]).astype(np.uint8)
    return q


def outline(p):
    """The border of a part, a little outside of everything that is painted."""
    m = (cv2.copyMakeBorder(p[..., 3], 8, 8, 8, 8, cv2.BORDER_CONSTANT) > 6).astype(np.uint8)
    m = cv2.dilate(m, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (5, 5)))
    m = cv2.morphologyEx(m, cv2.MORPH_CLOSE, cv2.getStructuringElement(cv2.MORPH_ELLIPSE, (9, 9)))
    rings, _ = cv2.findContours(m, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_NONE)
    ring = max(rings, key=cv2.contourArea)
    return (cv2.approxPolyDP(ring, 1.6, True)[:, 0] - 8).tolist()


def bend(folder):
    old, _ = watch(folder)
    img = lambda name: old[name][0]
    monk = load(folder, "enemy_censerserver")[:, ::-1].copy()
    w = monk.shape[1]
    loden = lambda p: dye(p, 44, 0.62, 0.72, red)
    parts, joints = {}, {}

    def part(name, p, *at):
        parts[name] = (largest(smooth(p)), at[0], at[-1])
        joints[name] = [[a[0] - at[0][0], a[1] - at[0][1]] for a in at]

    part("arm_near", whole(img("arm_l"), img("fore_l")), (176, 112), (132, 164), (157, 200), (168, 222))
    part("arm_far", whole(img("arm_r"), img("fore_r")), (308, 124), (326, 202), (368, 168), (383, 148))
    part("leg", whole(img("thigh"), img("shin")), (256, 288), (338, 368), (345, 482), (408, 508))
    part("torso", img("torso"), (212, 280), (212, 206), (212, 110))
    hood, a, b = old["head"]
    part("head", hood, a, (a[0] + 4, a[1] - 34), b)
    # the cloak: the back of the robe, down to the calves, a little lighter than the coat so that it stands out. The satchel on it is painted over.
    back = [(196, 134), (226, 130), (246, 150), (250, 186), (262, 208), (296, 228), (302, 295), (268, 306), (246, 296), (226, 308), (208, 298), (196, 240)]
    cloak = larger(dye(cut(monk, [(w - x, y) for x, y in back]), 40, 0.66, 0.98, red), 1.62)
    ys, xs = np.nonzero(cloak[..., 3] > 8)
    cloak = without(cloak, (xs.min(), ys.min()), [
        [(78, 28), (112, 20), (124, 36), (122, 74), (82, 78)], [(112, 50), (142, 58), (138, 78), (104, 116), (84, 130), (48, 134), (48, 124), (78, 116), (104, 92), (116, 70)], [(126, 60), (138, 80), (134, 130), (124, 128)]])
    k = 1.2
    part("cloak", larger(cloak, k), ((w - 222) * 1.62 * k, 140 * 1.62 * k), ((w - 250) * 1.62 * k, 300 * 1.62 * k))
    for name in ("cape", "skirt"):
        p, a, b = old[name]
        part(name, p, a, b)
    # hard things stay as they are
    for name in ("staff", "lantern"):
        parts[name] = old[name]
        joints[name] = [[0, 0], [old[name][2][0] - old[name][1][0], old[name][2][1] - old[name][1][1]]]
    return parts, joints


def main():
    folder, out = Path(sys.argv[1]), Path(sys.argv[2])
    parts, joints = bend(folder)
    sheet, places = pack(parts, False)
    table = {}
    for name, d in places.items():
        x, y, w, h = d["rect"]
        px, py = d["pivot"]
        ring = [[round(a - px, 1), round(b - py, 1)] for a, b in outline(sheet[y:y + h, x:x + w])]
        table[name] = {"rect": d["rect"], "pivot": d["pivot"], "joints": [[round(a, 1), round(b, 1)] for a, b in joints[name]], "outline": ring}
    cv2.imwrite(str(out / "watch_bend.png"), sheet)
    (out / "watch_bend.json").write_text("{\n" + ",\n".join(f' "{k}": {json.dumps(v)}' for k, v in table.items()) + "\n}\n")
    print(sheet.shape[1], "x", sheet.shape[0], {k: len(v["outline"]) for k, v in table.items()})


if __name__ == "__main__":
    main()
