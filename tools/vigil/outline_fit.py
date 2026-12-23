#!/usr/bin/env python3
"""How well a figure's outline matches its turnaround drawing (front, left side, back on a plain ground).

    godot res://Room3D/DuelRoom3D.tscn -- --dump-figure=/tmp/figure.obj --shot=/tmp/x.png
    python3 tools/vigil/outline_fit.py /tmp/figure.obj src/LanternLane.Vigil.Godot/Characters/hunter/turnaround.png overlay.png

Prints the overlap and the mean distance between the outlines for each view. In the overlay grey is both, red only the drawing,
blue only the figure. Needs Pillow, numpy and scipy.
"""
import sys

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage


def main(obj, sheet, overlay):
    verts, faces = [], []
    for line in open(obj):
        s = line.split()
        if s and s[0] == "v":
            verts.append([float(x) for x in s[1:4]])
        elif s and s[0] == "f":
            faces.append([int(x) - 1 for x in s[1:4]])
    verts = np.array(verts)
    height = verts[:, 2].max()

    im = np.array(Image.open(sheet).convert("RGB")).astype(int)
    lab, n = ndimage.label(ndimage.binary_opening(np.abs(im - im[3, 3]).sum(2) > 30))
    sizes = ndimage.sum(lab > 0, lab, range(1, n + 1))
    figures = sorted((np.nonzero(lab == i + 1)[1].min(), i + 1) for i in np.argsort(sizes)[-3:])

    panels = []
    for (_, i), view in zip(figures, ["front", "side", "back"]):
        drawn = lab == i
        ys = np.nonzero(drawn)[0]
        top, bottom = ys.min(), ys.max() + 1
        per_metre = (bottom - top) / height
        hat = np.nonzero(drawn[top : top + (bottom - top) // 14].any(0))[0]
        middle = (hat[0] + hat[-1] + 1) / 2
        canvas = Image.new("L", (drawn.shape[1], drawn.shape[0]), 0)
        pen = ImageDraw.Draw(canvas)
        across = {"front": -verts[:, 0], "side": -verts[:, 1], "back": verts[:, 0]}[view]
        for f in faces:
            pen.polygon([(middle + across[v] * per_metre, bottom - verts[v, 2] * per_metre) for v in f], fill=255)
        figure = np.array(canvas) > 0

        def outline(a):
            return a & ~ndimage.binary_erosion(a)

        e1, e2 = outline(figure), outline(drawn)
        apart = (ndimage.distance_transform_edt(~e2)[e1].mean() + ndimage.distance_transform_edt(~e1)[e2].mean()) / 2
        print(f"{view}: overlap {(drawn & figure).sum() / (drawn | figure).sum():.3f}, outline apart {apart / per_metre * 100:.1f} cm")
        rgb = np.zeros(drawn.shape + (3,), np.uint8)
        rgb[drawn & figure] = (150, 150, 150)
        rgb[drawn & ~figure] = (220, 60, 60)
        rgb[figure & ~drawn] = (60, 120, 220)
        x = max(0, int(middle) - 170)
        panels.append(rgb[:, x : x + 340])
    Image.fromarray(np.concatenate(panels, 1)).save(overlay)


if __name__ == "__main__":
    main(*sys.argv[1:4])
