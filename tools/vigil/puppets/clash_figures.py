#!/usr/bin/env python3
"""The two figures of the duel (docs/vigil/clash-trial.md): the night watch with a sabre, and the guard with a long sword. Both bend.

usage: clash_figures.py <folder with the paintings> <folder for the result>

It uses the same paintings as cut_puppets.py, and whole limbs as bend_watch.py does. The sabre is the painted one; the long sword is computed.
"""
import json
import sys
from pathlib import Path

import cv2
import numpy as np

from bend_watch import bend, largest, outline, smooth, whole
from cut_lure import larger, over, paint
from cut_puppets import cut, guard, load, pack

INK = (14, 18, 24)


def sabre(folder):
    """The painted sabre, laid flat. The fist on it is left out, and the grip below it is painted anew."""
    p = load(folder, "hunter_sabre")
    pommel = [(88, 290), (93, 286), (101, 284), (106, 288), (104, 300), (98, 300), (92, 296)]
    bow = [(101, 296), (104, 296), (102, 308), (106, 319), (114, 328), (126, 334), (139, 335), (146, 326), (149, 314), (158, 300), (167, 294), (173, 295), (174, 300), (170, 302), (165, 302),
           (163, 314), (168, 328), (155, 330), (146, 338), (144, 345), (137, 344), (136, 339.5), (124, 339), (112, 333), (103, 323), (99, 308)]
    blade = [(163, 314), (200, 334), (230, 351), (270, 371), (290, 381), (310, 390), (330, 399), (350, 406), (370, 412), (390, 417), (398, 419),
             (390, 422), (370, 423), (350, 421), (330, 415), (310, 408), (290, 400), (270, 391), (250, 381), (230, 370), (200, 353), (158, 331)]
    steel = cut(p, pommel)
    for shape in (blade, bow):
        over(steel, cut(p, shape), (0, 0))
    a, b = (98, 291), (396, 419)
    angle = np.degrees(np.arctan2(b[1] - a[1], b[0] - a[0]))
    m = cv2.getRotationMatrix2D(a, angle, 1)
    m[:, 2] += (12 - a[0], 60 - a[1])
    pre = steel.astype(np.float32)
    pre[..., :3] *= pre[..., 3:] / 255
    q = cv2.warpAffine(pre, m, (350, 120), flags=cv2.INTER_CUBIC).clip(0, 255)
    q[..., :3] = np.where(q[..., 3:] > 1, q[..., :3] * 255 / np.maximum(q[..., 3:], 1), 0).clip(0, 255)
    flat = q.astype(np.uint8)
    grip = paint((120, 350), [(18, 53), (72, 55), (72, 66), (18, 65)], (60, 84, 120), (34, 48, 72), INK, [((x, 53), (x + 3, 66), 1.2) for x in range(24, 72, 7)], 1.8)
    over(grip, flat, (0, 0))
    ends = np.nonzero(grip[..., 3] > 40)[1]
    return grip, (47, 60), (int(ends.max()), 62)


def long_sword():
    """Old steel with a groove, a straight guard and a grip that is long enough for two fists. It points to the right."""
    size = (90, 260)
    p = np.zeros((*size, 4), np.uint8)
    blade = [(80, 37), (226, 39.5), (252, 45), (226, 50.5), (80, 53)]
    over(p, paint(size, blade, (190, 186, 178), (118, 112, 106), INK, (), 1.8), (0, 0))
    over(p, paint(size, [(82, 38.6), (224, 40.8), (248, 45), (82, 45)], (226, 222, 214), (158, 152, 146), INK, [((82, 45), (206, 45), 1.6), ((114, 39), (119, 43), 0.8), ((161, 50), (166, 47), 0.8), ((190, 40), (193, 43), 0.8)], 0.01), (0, 0))
    over(p, paint(size, [(20, 41), (76, 40), (76, 50), (20, 49)], (52, 60, 86), (30, 36, 54), INK, [((x, 40), (x + 4, 50), 1.1) for x in range(22, 74, 6)], 1.6), (0, 0))
    over(p, paint(size, [(72, 22), (78, 19), (84, 22), (83, 68), (78, 71), (72, 68)], (118, 134, 150), (66, 74, 84), INK, [((78, 26), (78, 64), 0.8)], 1.7), (0, 0))
    over(p, paint(size, [(8, 45), (12, 38), (20, 38), (23, 45), (20, 52), (12, 52)], (118, 134, 150), (66, 74, 84), INK, (), 1.7), (0, 0))
    return p, (60, 45), (252, 45)


def girdle(p, hip):
    """Below the breastplate the pole was painted over by guessing, which left a smudge. A belt and two plates cover it. hip: where the torso turns."""
    x, y = hip[0] - 47, hip[1] - 123
    at = lambda pts: [(x + a, y + b) for a, b in pts]
    steel, shade = (104, 94, 90), (40, 35, 34)
    size = p.shape[:2]
    rivets = lambda pts: [(at([(a - 0.6, b)])[0], at([(a + 0.6, b)])[0], 1.8) for a, b in pts]
    over(p, paint(size, at([(9, 114), (30, 121), (50, 120), (69, 110), (73, 121), (52, 133), (30, 134), (12, 126)]), steel, shade, INK, rivets([(20, 124), (42, 128), (62, 121)]), 1.4), (0, 0))
    over(p, paint(size, at([(5, 102), (28, 110), (50, 109), (72, 97), (74, 110), (52, 122), (29, 123), (8, 114)]), steel, shade, INK, rivets([(16, 112), (40, 117), (63, 110)]), 1.4), (0, 0))
    over(p, paint(size, at([(3, 92), (26, 101), (50, 100), (71, 88), (73, 97), (52, 109), (27, 110), (5, 101)]), (48, 66, 104), (26, 36, 60), INK, (), 1.4), (0, 0))
    over(p, paint(size, at([(43, 98), (55, 95), (57, 108), (45, 112)]), (120, 150, 172), (70, 92, 112), INK, [(at([(50, 100)])[0], at([(51, 107)])[0], 1.4)], 1.4), (0, 0))
    return p


def watchman(folder):
    parts, joints = bend(folder)
    del parts["staff"], joints["staff"]
    # the painted arms are drawn towards the viewer and look short when they are stretched
    k = 1.14
    for name in ("arm_near", "arm_far"):
        p, a, b = parts[name]
        parts[name] = larger(p, k), (a[0] * k, a[1] * k), (b[0] * k, b[1] * k)
        joints[name] = [[x * k, y * k] for x, y in joints[name]]
    k = 0.78
    p, a, b = parts["lantern"]
    parts["lantern"] = larger(p, k), (a[0] * k, a[1] * k), (b[0] * k, b[1] * k)
    joints["lantern"] = [[x * k, y * k] for x, y in joints["lantern"]]
    parts["sabre"] = p, a, b = sabre(folder)
    joints["sabre"] = [[0, 0], [b[0] - a[0], b[1] - a[1]]]
    return parts, joints


def armour(folder):
    old, _ = guard(folder)
    wide = old["torso"][0].shape[1]
    parts, joints = {}, {}

    def part(name, p, *at):
        p = p[:, ::-1].copy()       # painted looking to the left
        at = [(wide - x, y) for x, y in at]
        parts[name] = (largest(smooth(p)), at[0], at[-1])
        joints[name] = [[a[0] - at[0][0], a[1] - at[0][1]] for a in at]

    img = lambda name: old[name][0]
    part("arm_near", whole(img("arm_n"), img("fore_n")), (282, 72), (311, 128), (296, 160), (285, 180))
    # the painted far arm lay behind the pole and is half guessed, so the near one is used twice
    p, a, b = parts["arm_near"]
    k = 0.82
    parts["arm_far"] = larger(p, k), (a[0] * k, a[1] * k), (b[0] * k, b[1] * k)
    joints["arm_far"] = [[x * k, y * k] for x, y in joints["arm_near"]]
    part("leg", whole(img("thigh"), img("shin")), (206, 176), (190, 238), (188, 306), (150, 330))
    part("torso", img("torso"), (238, 170), (238, 118), (238, 60))
    p, a, b = parts["torso"]
    parts["torso"] = girdle(p, a), a, b
    part("head", img("head"), (230, 60), (228, 48), (225, 10))
    part("skirt", img("cloth"), (240, 172), (240, 290))
    parts["sword"] = p, a, b = long_sword()
    joints["sword"] = [[0, 0], [b[0] - a[0], b[1] - a[1]]]
    return parts, joints


def main():
    folder, out = Path(sys.argv[1]), Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    for name, make in (("watchman", watchman), ("armour", armour)):
        parts, joints = make(folder)
        sheet, places = pack(parts, False)
        table = {}
        for key, d in places.items():
            x, y, w, h = d["rect"]
            px, py = d["pivot"]
            ring = [[round(a - px, 1), round(b - py, 1)] for a, b in outline(sheet[y:y + h, x:x + w])]
            table[key] = {"rect": d["rect"], "pivot": d["pivot"], "joints": [[round(a, 1), round(b, 1)] for a, b in joints[key]], "outline": ring}
        cv2.imwrite(str(out / f"{name}.png"), sheet)
        (out / f"{name}.json").write_text("{\n" + ",\n".join(f' "{k}": {json.dumps(v)}' for k, v in table.items()) + "\n}\n")
        print(name, sheet.shape[1], "x", sheet.shape[0], {k: v["joints"] for k, v in table.items()})


if __name__ == "__main__":
    main()
