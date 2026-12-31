#!/usr/bin/env python3
"""Puts the dining room and the cellar of the trial with the light together (docs/vigil/lure-trial.md).

usage: paint_rooms.py <folder with the paintings> <folder with the textures: docs/vigil/textures> <folder for the result>
needs: pip install pillow numpy

One metre is 104 pixels, as in the game. The pictures hold colour only; the light comes from the game.
"""
import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter
import numpy as np

M = 104
LEFT, WIDE, TALL, GROUND = -70, 1820, 720, 596     # the picture begins 70 pixels left of the room
INK = (13, 10, 16, 255)
S = 2       # everything is painted twice as large


class Board:
    """A picture that is painted with textures, folds of shade and lines of ink. Coordinates are pixels of the game."""

    def __init__(self, wide, tall, textures):
        self.size = (wide * S, tall * S)
        self.im = Image.new("RGBA", self.size)
        self.textures = textures

    def fill(self, poly, texture, tint=(1, 1, 1), size=1.0, light=(1, 1, 1, 1), ink=1.6, move=(0, 0)):
        """light: how bright it is at the top, the bottom, the left and the right."""
        pts = [(x * S, y * S) for x, y in poly]
        x0, y0 = int(min(p[0] for p in pts)), int(min(p[1] for p in pts))
        x1, y1 = int(max(p[0] for p in pts)) + 1, int(max(p[1] for p in pts)) + 1
        w, h = max(1, x1 - x0), max(1, y1 - y0)
        t = self.textures[texture]
        k = size * S
        t = t.resize((max(1, int(t.width * k)), max(1, int(t.height * k))), Image.LANCZOS)
        tile = Image.new("RGB", (w, h))
        ox, oy = int(move[0] * S + x0) % t.width, int(move[1] * S + y0) % t.height
        for yy in range(-oy, h, t.height):
            for xx in range(-ox, w, t.width):
                tile.paste(t, (xx, yy))
        top, bottom, left, right = light
        g = np.linspace(top, bottom, h, dtype=np.float32)[:, None] * np.linspace(left, right, w, dtype=np.float32)[None, :]
        a = np.asarray(tile, np.float32) * g[..., None] * np.array(tint, np.float32)
        tile = Image.fromarray(a.clip(0, 255).astype(np.uint8)).convert("RGBA")
        mask = Image.new("L", (w, h))
        ImageDraw.Draw(mask).polygon([(x - x0, y - y0) for x, y in pts], fill=255)
        layer = Image.new("RGBA", self.size)
        layer.paste(tile, (x0, y0), mask)
        self.im = Image.alpha_composite(self.im, layer)
        if ink:
            ImageDraw.Draw(self.im).line(pts + [pts[0], pts[1]], fill=INK, width=int(ink * S), joint="curve")

    def box(self, x0, y0, x1, y1, texture, **k):
        self.fill([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], texture, **k)

    def line(self, pts, colour=INK, width=1.5):
        ImageDraw.Draw(self.im).line([(x * S, y * S) for x, y in pts], fill=colour, width=max(1, int(width * S)), joint="curve")

    def oval(self, x, y, rx, ry, fill, ink=1.4):
        ImageDraw.Draw(self.im).ellipse([(x - rx) * S, (y - ry) * S, (x + rx) * S, (y + ry) * S], fill=fill, outline=INK if ink else None, width=int(ink * S) if ink else 0)

    def put(self, picture, x, y, size=1.0, bright=1.0, colour=1.0, flip=False):
        """x, y: the upper left corner."""
        p = picture.resize((int(picture.width * size * S), int(picture.height * size * S)), Image.LANCZOS)
        if flip:
            p = p.transpose(Image.FLIP_LEFT_RIGHT)
        a = p.getchannel("A")
        p = ImageEnhance.Color(ImageEnhance.Brightness(p.convert("RGB")).enhance(bright)).enhance(colour).convert("RGBA")
        p.putalpha(a)
        layer = Image.new("RGBA", self.size)
        layer.paste(p, (int(x * S), int(y * S)))
        self.im = Image.alpha_composite(self.im, layer)

    def shade(self, x0, y0, x1, y1, soft, much):
        """A soft dark place, as under a table or beside a pillar. Only on what is painted."""
        m = Image.new("L", self.size)
        ImageDraw.Draw(m).rectangle([x0 * S, y0 * S, x1 * S, y1 * S], fill=int(255 * much))
        small = m.resize((m.width // 8, m.height // 8)).filter(ImageFilter.GaussianBlur(soft * S / 8)).resize(m.size)
        dark = Image.new("RGBA", self.size, (8, 5, 14, 255))
        dark.putalpha(ImageChops.multiply(small, self.im.getchannel("A")))
        self.im = Image.alpha_composite(self.im, dark)

    def save(self, path):
        self.im.resize((self.size[0] // S, self.size[1] // S), Image.LANCZOS).save(path, optimize=True)
        print(path.name, self.size[0] // S, "x", self.size[1] // S)


def unlit(p):
    """Candles whose flames have been put out: what is bright and yellow above a wick goes."""
    a = np.asarray(p).copy()
    r, g, b = (a[..., i].astype(int) for i in range(3))
    flame = (r > 215) & (g > 120) & (b < 175) & (r - b > 70)
    grown = np.asarray(Image.fromarray((flame * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(3))) > 0
    a[grown, :3] = (a[grown, :3] * np.array([0.42, 0.40, 0.42])).astype(np.uint8)
    return Image.fromarray(a)


def wainscot(b, x0, x1, top, bottom):
    b.box(x0, top, x1, bottom, "wood-dark", tint=(1.5, 1.28, 1.2), size=0.3, light=(1.05, 0.72, 1, 1), ink=0)
    x, wide = x0 + 6, 74
    while x < x1 - 20:
        e = min(x + wide - 12, x1 - 6)
        for y0, y1 in ((top + 16, top + 52), (top + 62, bottom - 22)):
            b.box(x, y0, e, y1, "wood-dark-plain", tint=(1.32, 1.1, 1.05), size=0.35, light=(0.72, 1.0, 0.9, 1.05), ink=1.4, move=(x * 3, 0))
            b.box(x + 7, y0 + 7, e - 7, y1 - 7, "wood-dark-plain", tint=(1.75, 1.42, 1.3), size=0.35, light=(1.1, 0.85, 1.05, 0.9), ink=1.1, move=(x * 5, 9))
            b.line([(x + 8, y0 + 8.5), (e - 8, y0 + 8.5)], (150, 118, 92, 130), 0.8)
        x += wide
    b.box(x0, top - 6, x1, top + 8, "wood-dark-plain", tint=(2.2, 1.75, 1.5), size=0.35, light=(1.15, 0.7, 1, 1))
    b.box(x0, bottom - 14, x1, bottom, "wood-dark-plain", tint=(1.5, 1.2, 1.1), size=0.35, light=(1.1, 0.7, 1, 1))


def framed(b, face, cx, cy, wide, tall):
    """A portrait in a frame of old gold."""
    x0, y0, x1, y1 = cx - wide / 2, cy - tall / 2, cx + wide / 2, cy + tall / 2
    b.shade(x0 + 2, y0 + 6, x1 + 12, y1 + 14, 7, 0.75)
    f = 11
    for poly, l in ((((x0, y0), (x1, y0), (x1 - f, y0 + f), (x0 + f, y0 + f)), 1.25), (((x0, y1), (x1, y1), (x1 - f, y1 - f), (x0 + f, y1 - f)), 0.75),
                    (((x0, y0), (x0 + f, y0 + f), (x0 + f, y1 - f), (x0, y1)), 1.0), (((x1, y0), (x1 - f, y0 + f), (x1 - f, y1 - f), (x1, y1)), 0.85)):
        b.fill(poly, "brass", tint=(1.5 * l, 1.25 * l, 0.85 * l), size=0.2, ink=1.2)
    pw, ph = wide - 2 * f, tall - 2 * f
    k = max(pw / face.width, ph / face.height)
    part = face.resize((int(face.width * k * S) + 1, int(face.height * k * S) + 1), Image.LANCZOS)
    dx = (part.width - int(pw * S)) // 2
    part = part.crop((dx, 0, dx + int(pw * S), int(ph * S)))
    part = ImageEnhance.Brightness(part).enhance(1.25).convert("RGBA")
    b.im.paste(part, (int((x0 + f) * S), int((y0 + f) * S)))
    ImageDraw.Draw(b.im).rectangle([(x0 + f) * S, (y0 + f) * S, (x1 - f) * S, (y1 - f) * S], outline=INK, width=3)
    for x, y in ((x0 + 5, y0 + 5), (x1 - 5, y0 + 5), (x0 + 5, y1 - 5), (x1 - 5, y1 - 5)):
        b.oval(x, y, 6, 6, (150, 120, 62, 255), 1)


def pipe(b, pts, wide=9):
    """A pipe of brass; the light of the house is fed through these."""
    b.line(pts, INK, wide + 3)
    b.line(pts, (104, 78, 40, 255), wide)
    b.line([(x - 1.5, y - 1.8) for x, y in pts], (176, 138, 74, 255), wide * 0.35)
    for (x, y), (u, v) in zip(pts, pts[1:]):
        n = int((abs(u - x) + abs(v - y)) // 90)
        for i in range(n + 1):
            k = (i + 0.5) / (n + 1)
            cx, cy = x + (u - x) * k, y + (v - y) * k
            r = (4, wide * 0.85) if abs(u - x) > abs(v - y) else (wide * 0.85, 4)
            b.oval(cx, cy, *r, (126, 94, 48, 255), 1.2)


def dining(art, tex, out):
    b = Board(WIDE, TALL, tex)
    at = lambda m: m * M - LEFT        # metres of the room to pixels of the picture
    floor = 566
    b.box(0, 0, WIDE, floor, "wall-stone", tint=(0.80, 0.72, 0.86), size=0.26, light=(0.55, 1.0, 1, 1), ink=0)
    rail = floor - 142
    wainscot(b, 0, WIDE, rail, floor)

    # the high windows, with the night behind them
    for x in (5.55, 9.68, 13.15):
        w = art["hall_lancet_stained"]
        k = 0.405
        b.shade(at(x) - w.width * k / 2 - 6, 10, at(x) + w.width * k / 2 + 6, rail - 2, 12, 0.6)
        b.put(w, at(x) - w.width * k / 2, rail - w.height * k + 6, k, 0.88, 1.1)

    # pillars that carry the vault
    for x in (0.45, 3.42, 7.62, 11.70):
        c = art["carved_gothic_column"]
        k = 0.40
        cx = at(x)
        b.shade(cx - 34, 0, cx + 52, floor, 14, 0.5)
        b.put(c, cx - c.width * k / 2, floor - 1053 * k + 4, k, 0.95)
        for s in (-1, 1):
            rib = [(cx + s * 6, 150), (cx + s * 30, 150), (cx + s * 66, 76), (cx + s * 138, 14), (cx + s * 190, -10), (cx + s * 120, -10), (cx + s * 60, 40), (cx + s * 22, 100)]
            b.fill(rib, "wall-stone", tint=(0.92, 0.84, 1.0), size=0.2, light=(0.55, 1.05, 1, 1), ink=2)
        b.box(cx - 30, -4, cx + 30, 152, "wall-stone", tint=(0.98, 0.9, 1.05), size=0.2, light=(0.5, 1.05, 0.85, 1.05), ink=2)

    faces = art["portraits"]
    four = [faces.crop((x + 14, y + 14, x + 498, y + 498)) for y in (0, 512) for x in (0, 512)]
    framed(b, four[0], at(1.75), 262, 128, 160)
    framed(b, four[3], at(14.42), 226, 92, 116)
    framed(b, four[2], at(4.12) - 6, 236, 84, 108)

    # the pipes that feed the lamps
    line = 432
    pipe(b, [(0, line), (at(14.55), line)])
    pipe(b, [(at(2.75), line), (at(2.75), 508)], 7)
    for x in (7.6, 11.7, 14.55):
        b.oval(at(x), line, 9, 9, (132, 100, 52, 255))

    # the way in, left, bricked with a curtain; the door is drawn by the game
    cur = art["prop_velvet_curtain"]
    b.put(cur, at(0.42) - 100, 196, 0.98, 0.95)

    # parquet that lies flat: every row of it is a little larger than the one behind
    p = tex["parquet"]
    big = p.resize((520, 520), Image.LANCZOS)
    rows = Image.new("RGB", (WIDE, TALL - floor))
    for y in range(TALL - floor):
        z = 1 / (0.62 + 0.75 * y / (TALL - floor))      # distance
        src = int(620 * (1 - z) * 1.15) % 520
        strip = Image.new("RGB", (int(WIDE * z) + 520, 1))
        row = big.crop((0, src, 520, src + 1))
        for x in range(0, strip.width, 520):
            strip.paste(row, (x, 0))
        mid = int(WIDE * (1 - z) / 2) % 520
        rows.paste(strip.crop((mid, 0, mid + int(WIDE * z), 1)).resize((WIDE, 1), Image.BILINEAR), (0, y))
    a = np.asarray(rows, np.float32) * np.linspace(1.05, 1.75, TALL - floor)[:, None, None]
    rows = Image.fromarray(a.clip(0, 255).astype(np.uint8)).convert("RGBA").resize((WIDE * S, (TALL - floor) * S), Image.LANCZOS)
    b.im.paste(rows, (0, floor * S))
    b.line([(0, floor), (WIDE, floor)], INK, 2)
    b.shade(0, floor - 4, WIDE, floor + 6, 9, 0.6)
    # the carpet under the table
    q = art["carpet"].resize((760 * S, 62 * S), Image.LANCZOS)
    quad = q.transform((760 * S, 62 * S), Image.QUAD, (-60 * S, 0, 0, 62 * S, 760 * S, 62 * S, 820 * S, 0), Image.BICUBIC)
    keep = Image.new("L", quad.size)
    ImageDraw.Draw(keep).polygon([(56 * S, 0), (704 * S, 0), (759 * S, 61 * S), (0, 61 * S)], fill=255)
    b.im.paste(ImageEnhance.Brightness(quad.convert("RGB")).enhance(1.0), (int((at(9.0) - 380) * S), (floor + 12) * S), keep)
    b.save(out / "dining_wall.png")

    table(art, tex, out)


def chair(b, x, y, side, back):
    """A high chair seen from the front or from behind."""
    w = 25
    b.fill([(x - w, y - 150), (x - w + 4, y - 162), (x, y - 172), (x + w - 4, y - 162), (x + w, y - 150), (x + w - 2, y - 62), (x - w + 2, y - 62)], "wood-dark-plain", tint=(2.4, 1.75, 1.45), size=0.3, light=(1.2, 0.75, 1.1, 0.85), ink=2)
    b.fill([(x - w + 7, y - 143), (x, y - 154), (x + w - 7, y - 143), (x + w - 8, y - 72), (x - w + 8, y - 72)], "curtain-velvet", tint=(1.75, 0.95, 0.95), size=0.3, light=(1.15, 0.7, 1.1, 0.85), ink=1.4)
    for i in range(3):
        for j in range(2):
            b.oval(x - 7 + j * 14, y - 130 + i * 20, 1.7, 1.7, (168, 130, 70, 255), 0.6)
    b.oval(x - w + 2, y - 163, 4.5, 5.5, (120, 84, 56, 255), 1.2)
    b.oval(x + w - 2, y - 163, 4.5, 5.5, (120, 84, 56, 255), 1.2)
    if back:
        return
    b.fill([(x - w - 3, y - 64), (x + w + 3, y - 64), (x + w + 6, y - 50), (x - w - 6, y - 50)], "curtain-velvet", tint=(1.9, 1.0, 1.0), size=0.3, ink=1.6)
    for s in (-1, 1):
        b.fill([(x + s * w, y - 50), (x + s * (w - 7), y - 50), (x + s * (w - 5), y), (x + s * w, y)], "wood-dark-plain", tint=(2.0, 1.5, 1.3), size=0.3, ink=1.5)


def candlestick(b, x, y):
    """Three arms, three candles, no flame."""
    brass = dict(texture="brass", tint=(1.35, 1.15, 0.85), size=0.15)
    b.fill([(x - 13, y), (x - 9, y - 6), (x - 2.5, y - 10), (x - 2.5, y - 44), (x + 2.5, y - 44), (x + 2.5, y - 10), (x + 9, y - 6), (x + 13, y)], ink=1.3, **brass)
    b.line([(x - 20, y - 46), (x - 19, y - 36), (x, y - 30), (x + 19, y - 36), (x + 20, y - 46)], INK, 4.4)
    b.line([(x - 20, y - 46), (x - 19, y - 36), (x, y - 30), (x + 19, y - 36), (x + 20, y - 46)], (142, 112, 60, 255), 2.4)
    for dx, up in ((-20, 0), (0, 5), (20, 1)):
        b.box(x + dx - 3.4, y - 64 - up, x + dx + 3.4, y - 46, "plaster", tint=(1.75, 1.45, 1.2), size=0.2, ink=1)
        b.line([(x + dx, y - 64 - up), (x + dx + 0.6, y - 69 - up)], INK, 1.2)
        b.box(x + dx - 6, y - 47, x + dx + 6, y - 44, ink=1, **brass)


def table(art, tex, out):
    """The long table, laid for eight who never came. 600 pixels wide; its feet stand at the lower edge."""
    b = Board(640, 200, tex)
    foot, top = 190, 98
    for x in (95, 215, 345, 465, 560):
        chair(b, x, 176, 0, True)
    b.shade(40, foot - 14, 600, foot, 6, 0.6)
    for x in (70, 320, 570):
        b.fill([(x - 14, top), (x + 14, top), (x + 9, top + 34), (x + 13, top + 52), (x + 8, foot - 12), (x + 20, foot), (x - 20, foot), (x - 8, foot - 12), (x - 13, top + 52), (x - 9, top + 34)],
               "wood-dark-plain", tint=(2.2, 1.65, 1.4), size=0.3, light=(0.7, 1, 1.15, 0.8), ink=2)
    # the cloth falls in folds
    edge = []
    for i in range(41):
        x = 14 + i * 612 / 40
        edge.append((x, top + 40 + (7 if i % 4 == 2 else -5 if i % 4 == 0 else 1) + (6 if i in (0, 40) else 0)))
    b.fill([(26, top - 12), (614, top - 12), (626, top + 2)] + edge[::-1] + [(14, top + 2)], "trousers-cloth", tint=(1.5, 1.45, 1.6), size=0.3, light=(1.05, 0.62, 1, 1), ink=2)
    b.fill([(26, top - 13), (614, top - 13), (626, top + 2), (14, top + 2)], "trousers-cloth", tint=(1.95, 1.9, 2.05), size=0.3, ink=1.2)
    for i in range(1, 40):
        x, y = edge[i]
        if i % 4 == 0:
            b.line([(x, top + 5), (x + 1, y)], (40, 34, 52, 170), 2.2)
        elif i % 4 == 2:
            b.line([(x, top + 6), (x, y - 3)], (214, 206, 214, 70), 2.4)
    for x in (58, 150, 262, 378, 490, 582):
        b.oval(x, top - 5, 21, 4.4, (178, 176, 186, 255), 1.2)
        b.oval(x, top - 5.6, 13, 2.5, (146, 142, 156, 255), 0.7)
        g = x + 30
        b.fill([(g - 6, top - 30), (g + 6, top - 30), (g + 4.5, top - 20), (g + 1.2, top - 16), (g + 1.2, top - 7), (g + 6, top - 4), (g - 6, top - 4), (g - 1.2, top - 7), (g - 1.2, top - 16), (g - 4.5, top - 20)],
               "brass", tint=(1.2, 1.1, 1.0), size=0.12, ink=1.1)
    candlestick(b, 205, top - 5)
    candlestick(b, 440, top - 5)
    b.save(out / "dining_table.png")

    c = unlit(art["prop_chandelier"])
    c.save(out / "chandelier_out.png")


def screen(tex, out, wheels):
    """A folding screen, three leaves of leather in a wooden frame. The middle of the picture stands where the light is stopped."""
    b = Board(150, 236, tex)
    ground = 230
    low = ground - (9 if wheels else 2)
    tall = 213
    leaves = [((16, 0), (56, 9)), ((56, 9), (94, 0)), ((94, 0), (134, 9))]
    for i, ((x0, d0), (x1, d1)) in enumerate(leaves):
        quad = lambda a, c: [(x0 + (x1 - x0) * u, low + (d0 + (d1 - d0) * u) * 0.5 - 4 - v * tall) for u, v in ((a, c), (1 - a, c), (1 - a, 1 - c * 0.8), (a, 1 - c * 0.8))]
        k = (1.1, 0.72, 1.0)[i]
        mid = ((x0 + x1) / 2, low + (d0 + d1) * 0.25 - 4 - tall - 9)
        o = quad(0, 0)
        b.fill([o[0], o[1], o[2], mid, o[3]], "wood-dark-plain", tint=(2.6 * k, 1.85 * k, 1.5 * k), size=0.3, light=(1.15, 0.8, 1, 1), ink=2.2)
        b.fill(quad(0.13, 0.035), "chair-leather", tint=((0.95 * k, 1.12 * k, 1.05 * k) if wheels else (1.3 * k, 1.0 * k, 0.95 * k)), size=0.24, light=(1.1, 0.75, 1, 1), ink=1.6, move=(i * 40, 0))
        # a moon and a lamp stamped in gold on the leaves
        cx, cy = (x0 + x1) / 2, low - tall * 0.62
        gold = (170, 132, 66, 210)
        b.line([(cx + 8 * np.cos(t), cy + 11 * np.sin(t)) for t in np.linspace(0.9, 5.4, 18)], gold, 1.8)
        b.line([(cx + 3.5 + 5.5 * np.cos(t), cy + 8.8 * np.sin(t)) for t in np.linspace(1.0, 5.3, 14)], gold, 1.5)
        for v in (0.30, 0.86):
            y = low - tall * v
            b.line([(cx - 11, y), (cx, y - 7), (cx + 11, y), (cx, y + 7), (cx - 11, y)], gold, 1.2)
        for v in (0.08, 0.5, 0.92):
            b.oval(x0 + 3, low + d0 * 0.5 - 4 - tall * v, 2, 2, (176, 140, 74, 255), 0.7)
    if wheels:
        for x, d in ((18, 0), (56, 5), (94, 0), (132, 5)):
            b.oval(x, ground - 5 + d * 0.6, 6, 6, (120, 92, 48, 255), 1.6)
            b.oval(x, ground - 5 + d * 0.6, 2, 2, (30, 24, 24, 255), 0)
    b.save(out / ("screen_wheels.png" if wheels else "screen.png"))


def sconce(tex, out):
    """A lamp of the house: a glass on a bracket. The flame is drawn by the game. The flame's place is (30, 34)."""
    b = Board(60, 100, tex)
    brass = dict(texture="brass", size=0.14)
    b.fill([(24, 60), (36, 60), (39, 86), (30, 96), (21, 86)], tint=(1.1, 0.95, 0.7), ink=1.6, **brass)
    b.fill([(15, 52), (45, 52), (38, 64), (22, 64)], tint=(1.6, 1.35, 0.9), ink=1.6, **brass)
    ImageDraw.Draw(b.im).polygon([(x * S, y * S) for x, y in ((19, 52), (14, 36), (19, 20), (25, 12), (35, 12), (41, 20), (46, 36), (41, 52))], fill=(120, 128, 140, 70), outline=INK, width=3)
    b.line([(19, 40), (22, 24), (26, 17)], (210, 220, 230, 120), 1.6)
    b.fill([(23, 12), (37, 12), (34, 4), (26, 4)], tint=(1.3, 1.1, 0.8), ink=1.5, **brass)
    b.save(out / "sconce.png")


def door(tex, out):
    """The door to the cellar stair with its iron, 1.25 m wide, and the dark behind it."""
    for name, opened in (("door_shut", False), ("door_open", True)):
        b = Board(180, 290, tex)
        cx, g = 90, 284
        arch = lambda r, h, y0: [(cx - r, g)] + [(cx - r * np.cos(t), y0 - h * np.sin(t)) for t in np.linspace(0, np.pi, 24)] + [(cx + r, g)]
        b.fill(arch(84, 92, 104), "wall-stone", tint=(1.05, 0.95, 1.12), size=0.2, light=(1.05, 0.85, 1, 1), ink=2.4)
        for t in np.linspace(0, np.pi, 10):
            b.line([(cx - 84 * np.cos(t), 104 - 92 * np.sin(t)), (cx - 64 * np.cos(t), 104 - 72 * np.sin(t))], INK, 1.6)
        for y in range(140, 284, 36):
            b.line([(cx - 84, y), (cx - 64, y)], INK, 1.6)
            b.line([(cx + 64, y), (cx + 84, y)], INK, 1.6)
        if opened:
            ImageDraw.Draw(b.im).polygon([(x * S, y * S) for x, y in arch(63, 71, 104)], fill=(6, 5, 10, 255), outline=INK)
            for i in range(5):      # steps going down
                y = g - 6 - i * 15
                b.box(cx - 50 + i * 5, y - 9, cx + 58 - i * 3, y, "wall-stone", tint=(0.62 - i * 0.1, 0.56 - i * 0.09, 0.7 - i * 0.1), size=0.2, ink=1.4)
            b.fill([(cx - 63, g), (cx - 63, 104), (cx - 56, 72), (cx - 46, 56), (cx - 40, 70), (cx - 38, g + 4)], "wood-dark", tint=(1.9, 1.35, 1.15), size=0.25, ink=2)
        else:
            b.fill(arch(63, 71, 104), "wood-dark", tint=(2.3, 1.6, 1.35), size=0.30, light=(0.9, 0.95, 1.1, 0.85), ink=2.4)
            for y in (112, 178, 246):
                b.fill([(cx - 61, y - 6), (cx + 40, y - 5), (cx + 52, y), (cx + 40, y + 5), (cx - 61, y + 6)], "iron", tint=(1.35, 1.3, 1.35), size=0.2, ink=1.6)
                for x in range(-52, 36, 21):
                    b.oval(cx + x, y, 2.4, 2.4, (120, 118, 128, 255), 1)
            # the lock is clockwork
            b.oval(cx + 40, 206, 13, 13, (126, 96, 50, 255), 2)
            for i in range(8):
                t = i * np.pi / 4
                b.line([(cx + 40 + 5 * np.cos(t), 206 + 5 * np.sin(t)), (cx + 40 + 12 * np.cos(t), 206 + 12 * np.sin(t))], INK, 1.4)
            b.oval(cx + 40, 206, 4, 4, (30, 24, 26, 255), 0)
        b.save(out / f"{name}.png")


def bell(tex, out):
    """The bell of the cellar: the picture hangs from the point (80, 8)."""
    b = Board(160, 190, tex)
    b.box(68, 0, 92, 26, "iron", tint=(1.4, 1.35, 1.4), size=0.2, ink=2)
    left = [(62, 28), (54, 40), (50, 66), (46, 100), (36, 128), (18, 148)]
    right = [(160 - x, y) for x, y in left[::-1]]
    b.oval(80, 160, 9, 11, (70, 62, 66, 255), 2)
    b.fill(left + right, "brass", tint=(1.45, 1.22, 0.9), size=0.3, light=(1.1, 0.85, 1.15, 0.62), ink=2.8)
    b.fill([(18, 146), (142, 146), (147, 156), (13, 156)], "brass", tint=(1.7, 1.42, 1.0), size=0.3, light=(1.1, 0.8, 1.1, 0.7), ink=2.4)
    for y, r in ((52, 27), (58, 28), (122, 42), (128, 45)):
        b.line([(80 - r, y), (80 + r, y)], INK, 1.4)
    for i in range(6):
        x = 50 + i * 12
        b.line([(x, 80), (x + 4, 74), (x + 8, 80), (x + 8, 104), (x, 104), (x, 80)], (60, 44, 26, 220), 1.4)
    b.line([(62, 36), (57, 66), (52, 104), (42, 136)], (236, 206, 142, 170), 3)
    b.save(out / "cellar_bell.png")


def cellar(art, out):
    """The painted cellar, as long as the room. Its painted lamps are put out, because the lamps that count are drawn by the game."""
    p = art["villa_cellar_boiler"].convert("RGB")
    a = np.asarray(p, np.float32).copy()
    yy, xx = np.mgrid[0:a.shape[0], 0:a.shape[1]]
    for x, y, r in ((521, 362, 80), (738, 352, 58), (686, 436, 38)):
        k = np.exp(-((xx - x) ** 2 + (yy - y) ** 2) / (2 * (r * 0.55) ** 2))[..., None]
        grey = a.mean(axis=2, keepdims=True)
        a = a * (1 - k) + (grey * 0.42 * np.array([0.95, 0.92, 1.12])) * k
    p = Image.fromarray(a.clip(0, 255).astype(np.uint8))
    k = 1.32
    p = p.resize((int(p.width * k), int(p.height * k)), Image.LANCZOS)
    top = int(636 * k - GROUND)
    p.crop((0, top, p.width, top + TALL)).save(out / "cellar_wall.png", optimize=True)
    print("cellar_wall.png", p.width, "x", TALL)


def main():
    paintings, textures, out = (Path(a) for a in sys.argv[1:4])
    art = {n: Image.open(paintings / f"{n}.png").convert("RGBA") for n in
           ("hall_lancet_stained", "carved_gothic_column", "prop_velvet_curtain", "prop_chandelier", "villa_cellar_boiler")}
    tex = {n: Image.open(textures / f"{n}.png").convert("RGB") for n in
           ("wood-dark", "wood-dark-plain", "wall-stone", "curtain-velvet", "brass", "iron", "plaster", "parquet", "chair-leather", "trousers-cloth")}
    art["portraits"] = Image.open(textures / "portraits.png").convert("RGB")
    art["carpet"] = Image.open(textures / "carpet.png").convert("RGB")
    out.mkdir(parents=True, exist_ok=True)
    dining(art, tex, out)
    screen(tex, out, False)
    screen(tex, out, True)
    sconce(tex, out)
    door(tex, out)
    bell(tex, out)
    cellar(art, out)


if __name__ == "__main__":
    main()
