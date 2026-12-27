#!/usr/bin/env python3
"""Cuts painted figures into the parts of a jointed puppet: one picture (atlas) and one list of parts per figure.

usage: cut_puppets.py <folder with the paintings> <folder for the result>
needs: pip install pillow numpy opencv-python-headless

A part is a polygon on the painting, the point it turns around, and the point where the next part hangs. Neighbours
overlap at the joint, so that no gap opens when it bends. All figures leave here looking to the right.
"""
import json
import math
import sys
from pathlib import Path

import cv2
import numpy as np

GAP = 4  # empty pixels between two parts, so that they never bleed into each other


def load(folder, name):
    p = cv2.imread(str(folder / f"{name}.png"), cv2.IMREAD_UNCHANGED)
    if p is None or p.shape[2] != 4:
        raise SystemExit(f"{name}.png is missing or has no alpha")
    return p


def fade_pink(p):
    """The cut-out left pink around everything that glows. Turn it into the amber of the lantern."""
    b, g, r = (p[..., i].astype(int) for i in range(3))
    pink = (r > 190) & (b > 95) & (g < r - 45) & (b > g - 30)
    p[..., 0] = np.where(pink, b * 45 // 100, b)
    p[..., 1] = np.where(pink, np.minimum(255, g * 115 // 100), g)


def heal(p, polygons):
    """Paints over something that lies in front of a part (the shaft of a weapon), from what is around it."""
    mask = np.zeros(p.shape[:2], np.uint8)
    for poly in polygons:
        cv2.fillPoly(mask, [np.int32(poly)], 255)
    mask[p[..., 3] == 0] = 0
    q = p.copy()
    # what is transparent must not be used as a colour
    q[..., :3] = cv2.inpaint(p[..., :3], mask, 5, cv2.INPAINT_TELEA)
    return q


def cut(p, poly):
    """Four times finer mask, so that the edge is soft."""
    h, w = p.shape[:2]
    m = np.zeros((h * 4, w * 4), np.uint8)
    cv2.fillPoly(m, [np.int32(np.array(poly) * 4)], 255)
    m = cv2.resize(m, (w, h), interpolation=cv2.INTER_AREA)
    q = p.copy()
    q[..., 3] = (p[..., 3].astype(int) * m // 255).astype(np.uint8)
    return q


def straighten(p, a, b, half, wide, holes):
    """Turns a weapon so that it lies flat, keeps a band around it and fills the places where hands were."""
    length = int(math.dist(a, b)) + 24
    tall = 2 * max(half, *(w for _, _, w, _ in wide)) + 4
    ang = math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))
    m = cv2.getRotationMatrix2D(((a[0] + b[0]) / 2, (a[1] + b[1]) / 2), ang, 1)
    m[0, 2] += length / 2 - (a[0] + b[0]) / 2
    m[1, 2] += tall / 2 - (a[1] + b[1]) / 2
    pre = p.astype(np.float32)
    pre[..., :3] *= pre[..., 3:] / 255
    q = cv2.warpAffine(pre, m, (length, tall), flags=cv2.INTER_CUBIC).clip(0, 255)
    q[..., :3] = np.where(q[..., 3:] > 1, q[..., :3] * 255 / np.maximum(q[..., 3:], 1), 0).clip(0, 255)
    q = q.astype(np.uint8)
    keep = np.zeros((length,), int) + half
    for x0, x1, w, _ in wide:
        keep[x0:x1] = w
    for x in range(length):
        q[: max(0, tall // 2 - keep[x]), x, 3] = 0
        q[tall // 2 + keep[x]:, x, 3] = 0
    for x0, x1, source in holes:  # copy a clean piece of the shaft, there and back, over the hand
        n = x1 - x0
        s = [source + (i % 20 if i % 40 < 20 else 19 - i % 20) for i in range(n)]
        q[:, x0:x1] = q[:, s]
    return q


def pack(parts, flip):
    """Puts all parts into rows of one picture and writes down where each one is."""
    crops = []
    for name, (p, pivot, end) in parts.items():
        if flip:
            p = p[:, ::-1]
            w = p.shape[1]
            pivot, end = (w - pivot[0], pivot[1]), (w - end[0], end[1])
        ys, xs = np.nonzero(p[..., 3] > 8)
        x0, x1, y0, y1 = xs.min(), xs.max() + 1, ys.min(), ys.max() + 1
        crops.append((name, p[y0:y1, x0:x1], pivot, end, (int(x0), int(y0))))
    crops.sort(key=lambda c: -c[1].shape[0])
    width, x, y, row = 640, GAP, GAP, 0
    sheet = np.zeros((2000, width, 4), np.uint8)
    out = {}
    for name, c, pivot, end, (x0, y0) in crops:
        h, w = c.shape[:2]
        if x + w + GAP > width:
            x, y, row = GAP, y + row + GAP, 0
        sheet[y:y + h, x:x + w] = c
        out[name] = {
            "rect": [x, y, w, h],
            "pivot": [round(pivot[0] - x0, 1), round(pivot[1] - y0, 1)],
            "end": [round(end[0] - pivot[0], 1), round(end[1] - pivot[1], 1)],
            "at": [round(pivot[0], 1), round(pivot[1], 1)],
        }
        x += w + GAP
        row = max(row, h)
    return sheet[: y + row + GAP], dict(sorted(out.items()))


def hunter(folder):
    s, t = load(folder, "hunter_staff"), load(folder, "hunter_sabre")
    fade_pink(s)
    shaft = [[(150, 226), (345, 152), (349, 168), (150, 244)]]
    clean = heal(s, shaft)
    staff = straighten(s, (4, 285), (516, 97), 7, [(0, 75, 24, 0), (420, 570, 30, 0)], [(143, 208, 118), (366, 424, 340)])
    return {
        "head": (cut(t, [(150, 0), (300, 0), (300, 80), (262, 72), (258, 92), (250, 108), (232, 112), (205, 104), (182, 96), (170, 92), (172, 60), (150, 42)]), (216, 98), (216, 20)),
        "torso": (cut(t, [(178, 80), (196, 80), (212, 94), (232, 102), (247, 96), (256, 104), (258, 116), (272, 126), (275, 150), (270, 185), (270, 232), (277, 262),
                          (274, 292), (262, 298), (226, 303), (196, 296), (178, 290), (150, 284), (158, 245), (168, 215), (160, 190), (146, 165), (134, 135), (140, 116), (158, 104)]), (212, 280), (212, 110)),
        "scarf": (cut(s, [(50, 128), (80, 80), (115, 82), (150, 96), (180, 74), (218, 70), (222, 98), (186, 90), (166, 108), (150, 116), (125, 126), (100, 120)]), (212, 84), (60, 120)),
        "coat": (cut(s, [(205, 215), (180, 236), (135, 262), (95, 295), (0, 325), (0, 420), (20, 462), (50, 462), (72, 400), (100, 385), (98, 400), (120, 396), (130, 365), (145, 340), (165, 318), (215, 290)]), (200, 240), (60, 400)),
        "coat2": (cut(s, [(228, 290), (285, 340), (297, 352), (286, 400), (276, 442), (240, 460), (205, 430), (165, 410), (198, 368), (222, 320)]), (245, 300), (245, 430)),
        "lantern": (cut(s, [(182, 252), (196, 232), (212, 240), (214, 262), (210, 316), (194, 322), (194, 338), (178, 337), (154, 326), (152, 306), (168, 262)]), (203, 236), (184, 290)),
        "thigh": (cut(s, [(222, 262), (290, 268), (312, 286), (336, 310), (356, 334), (363, 362), (365, 392), (316, 388), (310, 360), (298, 352), (268, 336), (235, 314), (216, 292)]), (256, 288), (338, 372)),
        "shin": (cut(s, [(312, 362), (330, 352), (352, 352), (364, 366), (376, 416), (367, 426), (370, 462), (386, 484), (416, 498), (420, 516), (338, 514), (336, 455), (325, 425), (314, 416)]), (338, 372), (354, 500)),
        "arm_l": (cut(clean, [(192, 86), (206, 108), (192, 140), (181, 156), (156, 170), (110, 170), (106, 150), (125, 128), (150, 110), (170, 92)]), (176, 112), (132, 166)),
        "fore_l": (cut(s, [(110, 158), (157, 158), (158, 185), (168, 200), (182, 204), (192, 230), (178, 241), (155, 240), (144, 215), (125, 202), (110, 185)]), (134, 166), (168, 222)),
        "arm_r": (cut(clean, [(300, 108), (314, 113), (326, 150), (342, 170), (344, 214), (325, 219), (307, 202), (298, 180)]), (308, 124), (326, 204)),
        "fore_r": (cut(s, [(331, 184), (352, 172), (362, 154), (364, 140), (378, 128), (398, 133), (401, 150), (386, 166), (386, 182), (362, 210), (338, 212), (330, 200)]), (336, 200), (383, 148)),
        "staff": (staff, (150, staff.shape[0] / 2), (560, staff.shape[0] / 2)),
    }, False


def guard(folder):
    p = load(folder, "enemy_hallguard")
    clean = heal(p, [[(150, 118), (278, 166), (276, 184), (200, 156), (158, 138)]])
    pole = straighten(p, (4, 66), (370, 214), 4, [(0, 118, 62, 0), (372, 420, 14, 0)], [(147, 186, 224), (283, 330, 250)])
    leg = [(212, 152), (222, 165), (223, 190), (218, 222), (207, 246), (180, 252), (168, 240), (174, 218), (184, 200), (196, 168)]
    return {
        "head": (cut(p, [(198, 0), (252, 0), (256, 48), (246, 54), (236, 62), (216, 73), (198, 52)]), (230, 60), (225, 10)),
        "torso": (cut(clean, [(204, 60), (222, 52), (262, 46), (276, 60), (284, 92), (285, 135), (282, 150), (272, 163), (258, 178),
                              (222, 172), (206, 198), (184, 201), (194, 170), (212, 150), (204, 120), (200, 90)]), (238, 170), (238, 60)),
        "cloth": (cut(clean, [(212, 160), (264, 160), (264, 215), (260, 282), (240, 298), (216, 282), (217, 200)]), (240, 172), (240, 290)),
        "cape": (cut(p, [(296, 200), (308, 202), (322, 235), (352, 285), (318, 277), (306, 250), (290, 215)]), (298, 204), (345, 280)),
        "thigh": (cut(p, leg), (206, 176), (190, 238)),
        "shin": (cut(p, [(172, 218), (194, 230), (207, 238), (210, 272), (202, 300), (204, 329), (143, 336), (143, 324), (174, 304), (180, 270), (167, 245)]), (190, 238), (190, 326)),
        "arm_n": (cut(p, [(246, 82), (258, 48), (278, 39), (302, 58), (312, 85), (317, 110), (332, 113), (335, 132), (326, 146), (294, 134), (280, 114), (270, 101), (250, 97)]), (282, 72), (311, 128)),
        "fore_n": (cut(p, [(294, 120), (330, 122), (327, 143), (316, 150), (314, 163), (301, 174), (300, 193), (268, 192), (266, 168), (284, 154), (288, 138)]), (311, 130), (285, 178)),
        "arm_f": (cut(p, [(200, 58), (210, 85), (206, 104), (206, 134), (178, 132), (181, 90), (189, 68)]), (197, 76), (191, 130)),
        "fore_f": (cut(clean, [(178, 116), (207, 122), (203, 150), (182, 157), (164, 152), (138, 142), (136, 116), (150, 110), (164, 124)]), (192, 136), (152, 128)),
        "pole": (pole, (246, pole.shape[0] / 2), (10, pole.shape[0] / 2)),
    }, True


def bearer(folder):
    p = load(folder, "enemy_censerserver")
    fade_pink(p)
    return {
        "head": (cut(p, [(118, 0), (190, 0), (196, 42), (182, 60), (170, 82), (155, 82), (130, 72), (118, 40)]), (166, 74), (150, 20)),
        "body": (cut(p, [(134, 70), (160, 70), (176, 40), (196, 38), (242, 78), (250, 120), (236, 140), (256, 165), (252, 186), (262, 208), (296, 228), (302, 295), (255, 296),
                         (180, 306), (112, 292), (124, 250), (128, 212), (150, 178), (168, 134), (156, 112), (126, 98)]), (200, 290), (166, 74)),
        "arm": (cut(p, [(134, 96), (160, 108), (153, 135), (128, 156), (112, 156), (105, 122), (95, 126), (78, 124), (78, 108), (95, 101), (108, 106), (125, 106)]), (148, 112), (92, 115)),
        "foot": (cut(p, [(108, 284), (138, 280), (160, 292), (162, 308), (108, 310)]), (146, 286), (120, 302)),
        "censer": (cut(p, [(8, 217), (26, 206), (35, 198), (46, 190), (58, 190), (64, 212), (62, 232), (69, 239), (69, 248), (52, 259), (42, 262), (44, 272), (14, 268), (10, 256), (22, 253), (12, 235)]), (50, 192), (38, 262)),
    }, True


def hound(folder):
    p = load(folder, "enemy_shadowlurker")
    return {
        "head": (cut(p, [(0, 12), (95, 12), (112, 30), (122, 60), (112, 92), (76, 92), (52, 122), (35, 130), (0, 112)]), (104, 62), (10, 90)),
        "body": (cut(p, [(78, 45), (96, 12), (140, 0), (190, 8), (240, 44), (264, 47), (292, 75), (296, 98), (284, 112), (255, 105), (218, 90), (180, 109), (150, 116), (120, 112), (98, 92), (84, 80)]), (190, 70), (104, 62)),
        "tail": (cut(p, [(276, 56), (300, 74), (325, 98), (350, 101), (364, 85), (356, 56), (379, 68), (379, 100), (350, 121), (318, 117), (288, 90)]), (286, 74), (370, 100)),
        "fn1": (cut(p, [(122, 50), (140, 24), (166, 32), (168, 70), (178, 95), (199, 114), (192, 128), (160, 126), (138, 94), (126, 80)]), (146, 62), (178, 118)),
        "fn2": (cut(p, [(161, 106), (180, 104), (199, 114), (192, 132), (182, 152), (156, 172), (150, 196), (136, 219), (92, 217), (88, 205), (110, 191), (130, 185), (140, 163), (155, 138)]), (178, 118), (126, 210)),
        "ff1": (cut(p, [(98, 84), (132, 88), (128, 125), (130, 138), (103, 142), (102, 118)]), (116, 92), (114, 132)),
        "ff2": (cut(p, [(98, 122), (128, 122), (126, 142), (90, 160), (70, 188), (55, 196), (12, 199), (12, 186), (40, 180), (60, 162)]), (114, 132), (36, 192)),
        "rn1": (cut(p, [(236, 58), (260, 48), (292, 80), (298, 120), (304, 132), (297, 149), (276, 147), (258, 116), (244, 92)]), (264, 74), (287, 138)),
        "rn2": (cut(p, [(276, 126), (298, 123), (320, 136), (342, 138), (349, 165), (358, 185), (360, 208), (320, 205), (334, 185), (330, 166), (316, 153), (278, 150)]), (287, 138), (344, 202)),
        "rf1": (cut(p, [(216, 90), (257, 100), (237, 132), (204, 141), (206, 115)]), (236, 98), (218, 134)),
        "rf2": (cut(p, [(204, 122), (237, 124), (259, 155), (242, 175), (232, 194), (192, 197), (198, 184), (222, 179), (238, 160), (210, 146)]), (218, 134), (212, 190)),
    }, True


def main():
    folder, out = Path(sys.argv[1]), Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    for make in (hunter, guard, bearer, hound):
        sheet, parts = pack(*make(folder))
        cv2.imwrite(str(out / f"{make.__name__}.png"), sheet)
        (out / f"{make.__name__}.json").write_text(json.dumps(parts, indent=1) + "\n")
        print(make.__name__, sheet.shape[1], "x", sheet.shape[0], len(parts), "parts")


if __name__ == "__main__":
    main()
