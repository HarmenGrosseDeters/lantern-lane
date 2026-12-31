#!/usr/bin/env python3
"""Builds doors, arches and stairs into the villa's room paintings.

    python3 tools/villa_art/compose_rooms.py [preview folder]

Reads Art/rooms/bg_*.jpg and writes Art/manor/room_*.jpg (1920x1080, the painting with
every way out built in) and Art/manor/p_<link>_<room>.png (what can move: door leaves,
opened secrets) with their places in Art/manor/portals.json. Every piece is cut from the
project's own paintings, so line, colour and light stay the same. Needs numpy and Pillow.
"""
import json
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter

ART = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../src/LanternLane.Hunt.Godot/Art/")
W, H = 1920, 1080
ROOMS = ["foyer", "kitchen", "gallery", "library", "conservatory", "bedroom", "cellar", "clockloft", "belfry"]
SRC = {k: Image.open(f"{ART}rooms/bg_{k}.jpg").convert("RGB").resize((W, H), Image.LANCZOS) for k in ROOMS}
OUT = {k: v.copy() for k, v in SRC.items()}
PARTS = {}


def polygon(points, blur=0.8, size=(W, H)):
    m = Image.new("L", (size[0] * 2, size[1] * 2), 0)
    ImageDraw.Draw(m).polygon([(x * 2, y * 2) for x, y in points], fill=255)
    m = m.resize(size, Image.LANCZOS)
    return m.filter(ImageFilter.GaussianBlur(blur)) if blur else m


def rect(x0, y0, x1, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def arch(x0, x1, top, spring, foot, n=24):
    """Opening with straight sides and a round top."""
    c, r = (x0 + x1) / 2, (x1 - x0) / 2
    curve = [(c - r * np.cos(np.pi * i / n), spring - (spring - top) * np.sin(np.pi * i / n)) for i in range(n + 1)]
    return [(x0, foot)] + curve + [(x1, foot)]


def flip(points):
    return [(W - x, y) for x, y in points]


def tone(img, like, amount=0.7, bright=1.0):
    """Shifts the colours of img towards the mean and spread of another picture."""
    a, b = np.asarray(img, np.float32), np.asarray(like, np.float32).reshape(-1, 3)
    m, s = a.reshape(-1, 3).mean(0), a.reshape(-1, 3).std(0) + 1
    t = (a - m) * (1 - amount + amount * np.clip(b.std(0) / s, 0.6, 1.4)) + m * (1 - amount) + b.mean(0) * amount
    return Image.fromarray(np.clip(t * bright, 0, 255).astype(np.uint8))


def layer(piece, at):
    """A piece on an otherwise black full-size picture."""
    full = Image.new("RGB", (W, H))
    full.paste(piece, (int(at[0]), int(at[1])))
    return full


def paint(room, full, mask):
    OUT[room].paste(full, (0, 0), mask)


def shadow(room, points, strength=0.5, blur=9):
    """Soft dark rim, so that a new piece stands in the room and not on it."""
    m = polygon(points, blur).point(lambda v: int(v * strength))
    OUT[room].paste(Image.new("RGB", (W, H), (8, 8, 14)), (0, 0), m)


def part(name, full, points, hinge, closed=True, blur=0.7):
    """Cuts a movable piece out of a full-size picture."""
    m = polygon(points, blur)
    box = m.getbbox()
    img = full.convert("RGBA")
    img.putalpha(m)
    img.crop(box).save(f"{ART}manor/p_{name}.png")
    PARTS[name] = dict(x=box[0], y=box[1], w=box[2] - box[0], h=box[3] - box[1], hinge=hinge, closed=closed)


def dark(points, top=(12, 13, 24), bottom=(34, 32, 40)):
    ys = [p[1] for p in points]
    g = np.zeros((H, W, 3), np.uint8)
    f = np.clip((np.arange(H) - min(ys)) / (max(ys) - min(ys)), 0, 1)[:, None]
    g[:] = (np.array(top) * (1 - f) + np.array(bottom) * f)[:, None, :]
    return Image.fromarray(g)


def view(room, points, other, x, scale=0.42, light=0.5):
    """What one sees through an open door: the next room, small, dim and blurred."""
    xs, ys = [p[0] for p in points], [p[1] for p in points]
    v = SRC[other].resize((int(W * scale), int(H * scale)), Image.LANCZOS).filter(ImageFilter.GaussianBlur(1.6))
    full = dark(points)
    top = int(max(ys) - v.height * 0.94)
    full.paste(v, (int((min(xs) + max(xs)) / 2 - x * scale), top))
    a = np.asarray(full, np.float32) * light + np.asarray(dark(points), np.float32) * (1 - light)
    paint(room, Image.fromarray(a.astype(np.uint8)), polygon(points))


# ------------------------------------------------------------------ pieces

LEAF = Image.open(ART + "manor/door_leaf.png").convert("RGB").crop((60, 80, 228, 560))   # planks with iron hinges
STEPS = SRC["foyer"].crop((985, 668, 1172, 900))                                           # staircase seen from the front

# Stone arch at the right edge of the entrance hall.
ARCH_OUT = [(1920, 452), (1868, 458), (1828, 480), (1790, 522), (1768, 575), (1757, 640), (1762, 905), (1826, 908), (1920, 936)]
ARCH_IN = [(1920, 516), (1890, 528), (1862, 552), (1838, 590), (1826, 645), (1824, 900), (1920, 926)]
# Carved wooden arch at the left edge of the gallery (outer shape, opening).
WOOD_OUT = [(66, 380), (150, 392), (246, 440), (246, 452), (232, 470), (226, 560), (222, 850), (236, 925), (170, 925), (100, 985), (58, 990), (0, 990), (0, 380)]
WOOD_IN = [(100, 580), (104, 530), (122, 488), (146, 468), (168, 472), (188, 500), (196, 540), (196, 905), (172, 915), (100, 965)]


def steps_in(points, up=True, tint=None, bright=0.95):
    """The staircase, fitted into an opening; it gets darker where it leads to."""
    xs, ys = [p[0] for p in points], [p[1] for p in points]
    x0, x1, y0, y1 = int(min(xs)), int(max(xs)), int(min(ys)), int(max(ys))
    h = int((y1 - y0) * (0.80 if up else 0.62))
    s = STEPS.resize((x1 - x0 + 20, h), Image.LANCZOS)
    if tint is not None:
        s = tone(s, tint, 0.55)
    a = np.asarray(s, np.float32)
    f = np.linspace(0.10 if up else 0.95, 1.0 if up else 0.06, h)[:, None, None]
    if not up:
        a = a[::-1] * 0.9
    full = dark(points, (12, 13, 24), (12, 13, 24))
    a = a * f * bright + np.array([12, 13, 24]) * (1 - f)
    s = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))
    full.paste(s, (x0 - 10, y1 - h))
    return full


def leaf_in(points, tint=None, bright=0.8, mirror=False, wide=1.0):
    xs, ys = [p[0] for p in points], [p[1] for p in points]
    w, h = int((max(xs) - min(xs)) * wide) + 8, int(max(ys) - min(ys)) + 10
    l = LEAF.resize((w, h), Image.LANCZOS)
    if tint is not None:
        l = tone(l, tint, 0.45)
    if mirror:
        l = l.transpose(Image.FLIP_LEFT_RIGHT)
    return layer(ImageEnhance.Brightness(l).enhance(bright), (min(xs) - 4 if not mirror else max(xs) + 4 - w, min(ys) - 6))


def stone_arch(room, left, tint, bright=1.0, dy=0, inside=None):
    """Puts the hall's stone arch at the left or right edge of another room. Returns its opening."""
    src = tone(SRC["foyer"].crop((1740, 440, 1920, 940)), tint, 0.62, bright)
    full = layer(src, (1740, 440 + dy))
    outer, inner = [(x, y + dy) for x, y in ARCH_OUT], [(x, y + dy) for x, y in ARCH_IN]
    if left:
        full, outer, inner = full.transpose(Image.FLIP_LEFT_RIGHT), flip(outer), flip(inner)
    shadow(room, outer)
    paint(room, full, polygon(outer))
    if inside:
        paint(room, steps_in(inner, inside == "up", tint), polygon(inner))
    return inner


def floor_patch(room, src_box, at, points, blur=5):
    paint(room, layer(SRC[room].crop(src_box), at), polygon(points, blur))


# ------------------------------------------------------------------ rooms

def foyer():
    im = SRC["foyer"]
    # The big front door leads to the winter garden: the leaf moves, behind it is a dark passage.
    leaf = [(152, 1010), (150, 640), (158, 590), (178, 545), (205, 515), (232, 502), (258, 522), (282, 560), (298, 610), (304, 660), (304, 940)]
    part("4_0", im, leaf, "l")
    view("foyer", leaf, "conservatory", 960, 0.6, 0.62)
    part("0_0", leaf_in(ARCH_IN, im.crop((1750, 600, 1920, 900)), 0.72, wide=1.6), ARCH_IN, "l")
    # Secret 13: a gap in the wall beside the door. Secret 14: the old chest is a way down.
    gap = arch(366, 408, 712, 740, 926)
    rim = arch(355, 413, 694, 734, 926)
    for q, dy in ((gap, 9), (rim, 13)):  # the wall runs into the picture, so its foot rises to the right
        q[0], q[-1] = (q[0][0], q[0][1] + dy), (q[-1][0], q[-1][1] - dy + 2)
    full = ImageEnhance.Brightness(im).enhance(0.72)
    full.paste(dark(gap, (6, 8, 16), (16, 34, 38)), (0, 0), polygon(gap))
    part("13_0", full, rim, "l", closed=False)
    chest = im.crop((630, 795, 830, 895))
    full = layer(chest, (630, 795))
    lid = ImageEnhance.Brightness(chest.crop((12, 10, 188, 34)).resize((176, 52), Image.LANCZOS)).enhance(0.8)
    full.paste(lid, (642, 752))
    d = ImageDraw.Draw(full)
    d.rectangle([642, 752, 818, 804], outline=(22, 17, 16), width=4)
    d.polygon([(642, 804), (818, 804), (824, 828), (636, 828)], fill=(8, 16, 22))
    d.line([(636, 828), (824, 828)], fill=(22, 17, 16), width=4)
    part("14_0", full, [(640, 750), (820, 750), (822, 804), (828, 830), (824, 890), (640, 890), (634, 830), (638, 804)], "l", closed=False)


def kitchen():
    im = SRC["kitchen"]
    stone = im.crop((330, 300, 420, 560))
    # Left edge: jars, table end and barrel make room for the arch to the hall.
    floor_patch("kitchen", (900, 850, 1100, 1080), (-20, 850), rect(-20, 868, 178, 1090))
    inner = stone_arch("kitchen", True, stone, 0.95)
    part("0_1", leaf_in(inner, im.crop((0, 780, 260, 1000)), 0.8, mirror=True, wide=1.6), inner, "r")
    paint("kitchen", im, polygon([(166, 1080), (168, 960), (176, 902), (190, 905), (212, 940), (250, 930), (296, 955), (300, 985), (304, 1080)], 1.2))
    # Right edge: stairs up to the library.
    floor_patch("kitchen", (900, 850, 1140, 1080), (1700, 850), rect(1748, 872, 1940, 1090))
    inner = stone_arch("kitchen", False, stone, 0.95, inside="up")
    paint("kitchen", im, polygon([(1640, 1080), (1628, 1030), (1640, 985), (1680, 968), (1692, 940), (1712, 944), (1712, 964), (1760, 980), (1786, 1030), (1776, 1080)], 1.2))
    stairwell("kitchen", 300, 800, im.crop((300, 700, 440, 900)), 1.15)


def stairwell(room, x, y, tint, bright, w=250, h=150):
    """A staircase that goes down behind a wooden railing, taken from the gallery."""
    g = SRC["gallery"]
    post = 30
    full = Image.new("RGB", (w, h))
    full.paste(dark(rect(0, 0, w, h), (30, 26, 30), (5, 5, 9)).crop((0, 0, w, h)), (0, 0))
    steps = np.asarray(STEPS.resize((w, h), Image.LANCZOS), np.float32) * np.linspace(0.42, 0.0, h)[:, None, None]
    full = Image.fromarray(np.maximum(np.asarray(full), steps.astype(np.uint8)))
    half = [(38, 8), (52, 8), (58, 4.7), (64, 5.7), (71, 4.3), (80, 4.3), (100, 6), (120, 7.7), (132, 4.2), (137, 5.7), (142, 4.7), (146, 8), (166, 8)]
    shape = [(12 - q, y - 37) for y, q in half] + [(12 + q, y - 37) for y, q in reversed(half)]
    post_img = g.crop((411, 757, 435, 887))
    cut = polygon(shape, 0.4, (24, 130))
    bh = int(h * 0.80)
    for i in range(8):
        px = int(post + (w - 2 * post) * (i + 0.5) / 8 - bh * 24 / 260)
        size = (int(bh * 24 / 130), bh)
        full.paste(post_img.resize(size, Image.LANCZOS), (px, int(h * 0.12)), cut.resize(size, Image.LANCZOS))
    full.paste(g.crop((320, 738, 560, 757)).resize((w, int(h * 0.15)), Image.LANCZOS), (0, int(h * 0.02)))
    full.paste(g.crop((320, 882, 560, 898)).resize((w, int(h * 0.11)), Image.LANCZOS), (0, int(h * 0.88)))
    newel = g.crop((605, 736, 641, 899)).resize((post, h), Image.LANCZOS)
    full.paste(newel, (0, 0))
    full.paste(newel, (w - post, 0))
    full = layer(tone(full, tint, 0.4, bright), (x, y))
    shadow(room, rect(x - 5, y + 10, x + w + 5, y + h + 8), 0.55, 8)
    paint(room, full, polygon(rect(x, y + 1, x + w, y + h), 0.7))


def gallery():
    im = SRC["gallery"]
    tint = im.crop((60, 600, 240, 900))
    part("6_2", leaf_in(WOOD_IN, tint, 0.62), WOOD_IN, "l")
    right = [(1828, 965), (1826, 560), (1816, 510), (1796, 476), (1770, 462), (1744, 476), (1726, 510), (1716, 560), (1716, 912), (1750, 918)]
    part("2_2", leaf_in(right, tint, 0.62, mirror=True), right, "r")


def wood_arch(room, left, tint, bright=1.0):
    full = layer(tone(SRC["gallery"].crop((0, 370, 260, 1000)), tint, 0.6, bright), (0, 370))
    outer, inner = WOOD_OUT, WOOD_IN
    if not left:
        full, outer, inner = full.transpose(Image.FLIP_LEFT_RIGHT), flip(outer), flip(inner)
    shadow(room, outer)
    paint(room, full, polygon(outer))
    return inner


def library():
    im = SRC["library"]
    tint = im.crop((60, 760, 420, 1000))
    inner = wood_arch("library", True, tint, 1.05)
    part("2_3", leaf_in(inner, tint, 0.66), inner, "l")
    # Secret 13: the bookcase between two candles slides aside.
    case = arch(446, 526, 744, 792, 958)
    full = dark(case, (8, 8, 18), (18, 34, 40))
    d = ImageDraw.Draw(full)
    d.line(case, fill=(58, 34, 28), width=14, joint="curve")
    d.line(case, fill=(20, 13, 16), width=4, joint="curve")
    part("13_3", full, case, "l", closed=False)


def conservatory():
    im = SRC["conservatory"]
    inner = stone_arch("conservatory", False, im.crop((1400, 640, 1900, 1000)), 0.95, dy=36)
    part("4_4", leaf_in(inner, im.crop((1400, 700, 1900, 1000)), 0.8, wide=1.6), inner, "l")
    # The big fern grows in front of the arch again: its light green tells it from the dark behind.
    a = np.asarray(im, np.float32)
    green = np.clip((a[..., 1] - 0.55 * a[..., 0] - 0.62 * a[..., 2] - 6) / 14, 0, 1)
    yy, xx = np.mgrid[0:H, 0:W]
    keep = green * np.clip((yy - 800) / 60, 0, 1) * (xx > 1600)
    paint("conservatory", im, Image.fromarray((keep * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.GaussianBlur(0.8)))


def bedroom():
    im = SRC["bedroom"]
    # A door like the left one, in the corner behind the stairs.
    outer = [(16, 300), (100, 275), (150, 330), (172, 345), (196, 372), (196, 402), (188, 410), (184, 925), (110, 930), (76, 985), (50, 990), (34, 985), (40, 390), (16, 330)]
    shift = 86
    src = Image.new("RGB", (W, H))
    src.paste(im.transpose(Image.FLIP_LEFT_RIGHT), (shift, 0))
    pts = [(W - x + shift, y) for x, y in outer]
    keep = polygon([(1500, 1080), (1500, 700), (1700, 640), (1756, 560), (1800, 560), (1808, 700), (1868, 850), (1896, 930), (1700, 940)], 1.0)
    shadow("bedroom", pts, 0.4)
    paint("bedroom", src, polygon(pts))
    paint("bedroom", im, keep)
    # Secret 14: the wardrobe has no back.
    doors = rect(832, 442, 1068, 748)
    full = dark(doors, (8, 9, 18), (18, 40, 46))
    leaf = im.crop((832, 442, 950, 748))
    for x, f in ((800, False), (1062, True)):
        l = ImageEnhance.Brightness((leaf.transpose(Image.FLIP_LEFT_RIGHT) if f else leaf).resize((44, 306), Image.LANCZOS)).enhance(0.8)
        full.paste(l, (x, 442))
        ImageDraw.Draw(full).rectangle([x, 442, x + 43, 747], outline=(24, 16, 12), width=3)
    robes = im.crop((338, 440, 370, 560))
    for x in (850, 886, 1006):
        full.paste(ImageEnhance.Brightness(robes.resize((36, 286), Image.LANCZOS)).enhance(0.6), (x, 462))
    part("14_5", full, rect(800, 442, 1106, 748), "l", closed=False)
    # Link 7: a narrow door in the panelling, where the night table stood.
    door = SRC["bedroom"].crop((834, 446, 946, 746)).resize((98, 342), Image.LANCZOS)
    x0, y0 = 1094, 506
    frame = rect(x0 - 8, y0 - 10, x0 + 106, y0 + 354)
    shadow("bedroom", frame, 0.4, 5)
    full = layer(tone(im.crop((52, 420, 72, 900)).resize((114, 364), Image.LANCZOS), im.crop((60, 420, 130, 900)), 0.2, 1.05), (x0 - 8, y0 - 10))
    ImageDraw.Draw(full).rectangle([x0 - 8, y0 - 10, x0 + 105, y0 + 353], outline=(24, 16, 12), width=4)
    cornice = tone(im.crop((806, 384, 1084, 436)), im.crop((60, 420, 130, 900)), 0.2).resize((126, 26), Image.LANCZOS)
    full.paste(cornice, (x0 - 14, y0 - 30))
    paint("bedroom", full, polygon(frame, 0.6))
    paint("bedroom", full, polygon(rect(x0 - 13, y0 - 29, x0 + 111, y0 - 5), 0.6))
    hole = rect(x0, y0, x0 + 98, y0 + 354)
    view("bedroom", hole, "library", 940, 0.46, 0.7)
    full = layer(tone(door, im.crop((60, 420, 130, 900)), 0.15, 0.95), (x0, y0 + 2))
    ImageDraw.Draw(full).rectangle([x0, y0 + 2, x0 + 97, y0 + 343], outline=(24, 16, 12), width=3)
    part("7_5", full, rect(x0, y0 + 2, x0 + 98, y0 + 344), "l")


def cellar():
    im = SRC["cellar"]
    # Brick arch like the ones around the fires, large enough to walk through.
    half = im.crop((470, 622, 566, 806))
    src = Image.new("RGB", (192, 184))
    src.paste(half.transpose(Image.FLIP_LEFT_RIGHT), (0, 0))
    src.paste(half, (96, 0))
    for left in (True, False):
        w, h = 270, 262
        big = src.resize((w, h), Image.LANCZOS)
        x, y, foot = (24 if left else W - 24 - w), 560, 956
        full = layer(big, (x, y))
        jamb = big.crop((0, 176, w, 236))
        for yy in range(y + 230, foot, 58):
            full.paste(jamb, (x, yy))
        cap = im.crop((200, 846, 480, 876)).resize((w + 34, 34), Image.LANCZOS)
        full.paste(cap, (x - 17, y - 26))
        body = rect(x, y, x + w, foot)
        shadow("cellar", body, 0.6, 12)
        paint("cellar", full, polygon(body))
        paint("cellar", full, polygon(rect(x - 17, y - 26, x + w + 17, y + 8)))
        inner = arch(x + 56, x + w - 56, y + 46, y + 128, foot)
        paint("cellar", steps_in(inner, True, im.crop((200, 850, 600, 1000)), 0.95), polygon(inner))


def clockloft():
    im = SRC["clockloft"]
    tint = im.crop((0, 780, 500, 1000))
    left = arch(86, 392, 822, 958, 960)
    paint("clockloft", steps_in(left, False, tint, 1.05), polygon(left))
    right = arch(1500, 1832, 780, 940, 960)
    paint("clockloft", steps_in(right, True, tint, 1.0), polygon(right))
    grid = Image.new("RGB", (W, H), (0, 0, 0))
    alpha = Image.new("L", (W, H), 0)
    d, e = ImageDraw.Draw(grid), ImageDraw.Draw(alpha)
    for x in range(1512, 1832, 34):
        for w, c in ((12, (14, 14, 20)), (6, (74, 80, 98))):
            d.line([(x, 770), (x, 966)], fill=c, width=w)
        e.line([(x, 770), (x, 966)], fill=255, width=12)
    for y in (850, 926):
        for w, c in ((12, (14, 14, 20)), (6, (74, 80, 98))):
            d.line([(1495, y), (1838, y)], fill=c, width=w)
        e.line([(1495, y), (1838, y)], fill=255, width=12)
    m = Image.fromarray(np.minimum(np.asarray(alpha), np.asarray(polygon(right))))
    img = grid.convert("RGBA")
    img.putalpha(m)
    box = (1495, 775, 1840, 962)
    img.crop(box).save(ART + "manor/p_12_7.png")
    PARTS["12_7"] = dict(x=box[0], y=box[1], w=box[2] - box[0], h=box[3] - box[1], hinge="up", closed=True)
    stairwell("clockloft", 1236, 818, tint, 1.2)


def belfry():
    im = SRC["belfry"]
    stone_arch("belfry", True, im.crop((250, 640, 420, 860)), 1.0, dy=40, inside="down")


def boards():
    """Wooden signs, and the planks nailed across a way that is still closed tonight."""
    wood = SRC["foyer"].crop((205, 690, 262, 860)).transpose(Image.ROTATE_90)
    for name, bright, tint in (("sign", 1.25, (96, 62, 40)), ("sign_dark", 0.55, (44, 26, 24))):
        w, h = 480, 76
        img = wood.resize((w, h), Image.LANCZOS)
        a = np.asarray(img, np.float32)
        a = (a - a.mean((0, 1))) * 0.7 * bright + np.array(tint)
        img = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)).convert("RGBA")
        d = ImageDraw.Draw(img)
        edge = [(5, 10), (14, 4), (w - 12, 5), (w - 4, 13), (w - 6, h // 2), (w - 3, h - 12), (w - 13, h - 4), (12, h - 5), (4, h - 13), (7, h // 2)]
        d.line(edge + edge[:2], fill=(20, 13, 12, 255), width=5, joint="curve")
        inner = [(12 if x < w / 2 else w - 12, 12 if y < h / 2 else h - 12) for x, y in ((0, 0), (w, 0), (w, h), (0, h))]
        d.line(inner + inner[:1], fill=(168, 118, 58, 255) if name == "sign_dark" else (58, 36, 26, 255), width=2)
        for x in (22, w - 22):
            d.ellipse([x - 4, h // 2 - 4, x + 4, h // 2 + 4], fill=(24, 18, 18, 255))
            d.ellipse([x - 2, h // 2 - 3, x + 1, h // 2], fill=(150, 130, 104, 255))
        img.putalpha(polygon(edge, 0.6, (w, h)))
        img.save(f"{ART}manor/{name}.png")
    img = Image.new("RGBA", (300, 240))
    plank = wood.resize((300, 44), Image.LANCZOS).convert("RGBA")
    d = ImageDraw.Draw(plank)
    d.rectangle([0, 0, 299, 43], outline=(20, 13, 12, 255), width=4)
    for x in (16, 284):
        d.ellipse([x - 5, 17, x + 5, 27], fill=(24, 20, 20, 255))
    for angle, y in ((9, 26), (-13, 98), (5, 168)):
        q = plank.rotate(angle, Image.BICUBIC, expand=True)
        q.thumbnail((292, 200))
        img.alpha_composite(q, (4, y - (q.height - 44) // 2))
    img.save(ART + "manor/boards.png")


def dumbwaiter():
    """A cupboard like the wardrobe, with the lift shaft where its doors were."""
    im = SRC["bedroom"].crop((800, 372, 1090, 906)).convert("RGBA")
    shape = [(14, 48), (4, 30), (20, 12), (112, 16), (144, 0), (178, 16), (272, 12), (286, 30), (274, 50), (272, 380), (284, 392), (278, 470), (284, 524), (254, 528), (238, 508), (54, 508), (34, 528), (8, 524), (14, 470), (8, 392), (20, 380)]
    hole = rect(34, 72, 258, 374)
    shaft = np.zeros((534, 290, 3), np.uint8)
    shaft[:] = (np.linspace(10, 34, 534)[:, None, None] * np.array([1.0, 0.92, 0.95])).astype(np.uint8)
    im.paste(Image.fromarray(shaft), (0, 0), polygon(hole, 0.6, im.size))
    ImageDraw.Draw(im).line(hole + hole[:1], fill=(20, 13, 12, 255), width=5)
    im.putalpha(polygon(shape, 0.7, im.size))
    im.resize((218, 400), Image.LANCZOS).save(ART + "manor/dumbwaiter.png")
    car = SRC["foyer"].crop((641, 809, 820, 893)).convert("RGBA").resize((150, 92), Image.LANCZOS)
    ImageDraw.Draw(car).rectangle([0, 0, 149, 91], outline=(20, 13, 12, 255), width=4)
    car.save(ART + "manor/dumbwaiter_car.png")


def lamp():
    """The brass lantern on an iron stand, so that it can stand in front of anything."""
    lantern = Image.open(ART + "props/prop_brass_sconce.png").convert("RGBA")
    k = lantern.height / 400
    cut = polygon([(x * k, y * k) for x, y in ((150, 38), (174, 38), (184, 92), (212, 138), (214, 176), (242, 184), (238, 205), (222, 322), (194, 346), (172, 372), (152, 372), (130, 346), (102, 322), (86, 205), (82, 184), (110, 176), (112, 138), (140, 92))], 0.5, lantern.size)
    lantern.putalpha(cut)
    lantern = lantern.crop(cut.getbbox())
    lantern = lantern.resize((116, int(116 * lantern.height / lantern.width)), Image.LANCZOS)
    w, h = 180, 700
    img = Image.new("RGBA", (w, h))
    d = ImageDraw.Draw(img)
    top = lantern.height - 16
    ink, iron, light = (14, 13, 16, 255), (58, 50, 46, 255), (122, 100, 76, 255)
    for width, colour in ((18, ink), (10, iron)):
        d.line([(90, top), (90, h - 34)], fill=colour, width=width)
        for m in (-1, 1):  # curled feet and curled brackets under the lantern
            d.line([(90 + m * q[0], q[1]) for q in ((0, h - 92), (22, h - 60), (46, h - 34), (70, h - 14))], fill=colour, width=width, joint="curve")
            box = [90 + m * 26 - 22, top + 14, 90 + m * 26 + 22, top + 62]
            d.arc(box, 0, 360, fill=colour, width=width - 6)
    d.line([(87, top + 8), (87, h - 40)], fill=light, width=2)
    for y, q in ((top + 6, 26), (top + 76, 16), (h // 2 + 60, 14), (h - 96, 17)):
        d.rounded_rectangle([90 - q, y - 8, 90 + q, y + 8], 7, fill=(112, 84, 48, 255), outline=ink, width=4)
    for x in (18, 162):
        d.ellipse([x - 11, h - 24, x + 11, h - 3], fill=iron, outline=ink, width=4)
    img.alpha_composite(lantern, (90 - lantern.width // 2, 0))
    img.save(ART + "manor/lampstand.png")


# Where the sign of each way out hangs (centre, in pixels of the painting).
SIGNS = {
    "4_0": (230, 446), "0_0": (1840, 418), "1_0": (1078, 596), "9_0": (1322, 588), "13_0": (392, 660), "14_0": (730, 716),
    "0_1": (84, 418), "3_1": (1836, 418), "8_1": (425, 760),
    "6_2": (150, 352), "2_2": (1770, 352), "1_2": (450, 690),
    "2_3": (150, 344), "3_3": (1790, 812), "10_3": (1620, 640), "7_3": (960, 726), "13_3": (486, 700),
    "5_4": (505, 770), "4_4": (1836, 454),
    "5_5": (132, 236), "11_5": (1650, 560), "6_5": (1790, 236), "7_5": (1143, 436), "14_5": (948, 340),
    "9_6": (159, 494), "8_6": (1761, 494),
    "11_7": (240, 770), "12_7": (1666, 728), "10_7": (1361, 776),
    "12_8": (84, 456),
}


# Where the floor begins in each painting, or the walkway that the game lays over an abyss.
FLOOR = dict(foyer=885, kitchen=868, gallery=850, library=850, conservatory=930, bedroom=845, cellar=945, clockloft=945, belfry=940)
# Every way out: left and right edge, and where it stands. A test checks this against FLOOR and against the layout.
FEET = {
    "4_0": (150, 304, 960), "0_0": (1824, 1920, 910), "1_0": (985, 1172, 915), "9_0": (1255, 1390, 895), "13_0": (366, 408, 926), "14_0": (634, 828, 890),
    "0_1": (0, 96, 910), "3_1": (1824, 1920, 910), "8_1": (300, 550, 950),
    "6_2": (100, 196, 930), "2_2": (1716, 1828, 930), "1_2": (292, 646, 898),
    "2_3": (100, 196, 930), "3_3": (1540, 1860, 1040), "10_3": (1560, 1700, 860), "7_3": (870, 1045, 950), "13_3": (446, 526, 958),
    "5_4": (480, 640, 966), "4_4": (1824, 1920, 945),
    "5_5": (50, 184, 950), "11_5": (1650, 1790, 915), "6_5": (1820, 1920, 950), "7_5": (1094, 1192, 852), "14_5": (832, 1068, 900),
    "9_6": (80, 238, 956), "8_6": (1682, 1840, 956),
    "11_7": (86, 392, 960), "12_7": (1500, 1832, 960), "10_7": (1236, 1486, 968),
    "12_8": (0, 96, 950),
}


# What is painted of each way out (left, top, right, bottom): only a tap inside (or on its sign) means that way.
DOORS = {
    "4_0": (150, 500, 304, 960),
    "0_0": (1757, 452, 1920, 936),
    "1_0": (960, 600, 1200, 930),
    "9_0": (1250, 620, 1395, 915),
    "13_0": (352, 690, 420, 935),
    "14_0": (630, 740, 830, 895),
    "0_1": (0, 452, 163, 936),
    "3_1": (1757, 452, 1920, 936),
    "8_1": (300, 800, 550, 955),
    "6_2": (60, 440, 220, 965),
    "2_2": (1716, 462, 1828, 965),
    "1_2": (292, 730, 646, 915),
    "2_3": (97, 466, 199, 968),
    "3_3": (1690, 430, 1870, 1050),
    "10_3": (1520, 620, 1690, 960),
    "7_3": (850, 600, 1080, 955),
    "13_3": (443, 740, 529, 960),
    "5_4": (440, 780, 660, 975),
    "4_4": (1757, 488, 1920, 970),
    "5_5": (30, 290, 196, 990),
    "11_5": (1610, 600, 1800, 940),
    "6_5": (1800, 290, 1920, 990),
    "7_5": (1086, 476, 1200, 860),
    "14_5": (800, 442, 1106, 900),
    "9_6": (24, 540, 294, 960),
    "8_6": (1626, 540, 1896, 960),
    "11_7": (86, 822, 392, 965),
    "12_7": (1495, 775, 1840, 965),
    "10_7": (1236, 818, 1486, 968),
    "12_8": (0, 492, 170, 976),
}


def main():
    os.makedirs(ART + "manor", exist_ok=True)
    boards()
    dumbwaiter()
    lamp()
    for k in ROOMS:
        globals()[k]()
    for k in ROOMS:
        OUT[k].save(f"{ART}manor/room_{k}.jpg", quality=90)
    with open(ART + "manor/portals.json", "w") as f:
        json.dump(dict(parts=PARTS, signs=SIGNS, floor=FLOOR, feet=FEET, doors=DOORS), f, indent=1, sort_keys=True)
    if len(sys.argv) > 1:
        for k in ROOMS:
            c = OUT[k].copy()
            for n, p in PARTS.items():
                if ROOMS[int(n.split("_")[1])] == k:
                    q = Image.open(f"{ART}manor/p_{n}.png")
                    c.paste(q, (p["x"], p["y"]), q)
            c.save(f"{sys.argv[1]}/{k}.jpg", quality=88)


if __name__ == "__main__":
    main()
