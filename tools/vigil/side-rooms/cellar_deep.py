#!/usr/bin/env python3
"""Reads depth out of the finished layers of the duel's cellar (docs/vigil/cellar-relief-depth-trial.md). No new paintings are needed.

usage: cellar_deep.py <depth_anything_v2_vits.onnx> <Cellar folder> [folder for pictures to look at]
needs: pip install onnxruntime opencv-python-headless numpy
model: Depth Anything V2 Small (Apache-2.0), as ONNX from github.com/fabio-sim/Depth-Anything-ONNX, release v2.0.0. It is not part of the repository.

For each layer it writes {name}_deep.png: how much nearer (bright) or further (dark) than the layer every spot lies, as a change of the layer's share
of the camera's way. Grey 127.5 is "as the layer"; black and white are -0.1 and +0.1. Run it again after cellar_layers.py.
"""
import json
import sys
from pathlib import Path

import cv2
import numpy as np
import onnxruntime

SPAN = 0.2                      # share from black to white, as in DeepCellar.cs and layer.gdshaderinc
FURTHER, NEARER = -0.028, 0.03   # nothing moves more than this, and the far gates are one flat plane, so their bars stay straight
BIG = 1344                      # the back is worked on at its own size


def estimate(session, bgr):
    x = cv2.resize(bgr, (518, 518), interpolation=cv2.INTER_AREA)[..., ::-1].astype(np.float32) / 255
    x = (x - [0.485, 0.456, 0.406]) / [0.229, 0.224, 0.225]
    y = session.run(None, {session.get_inputs()[0].name: x.transpose(2, 0, 1)[None].astype(np.float32)})[0][0]
    return cv2.resize(y, (bgr.shape[1], bgr.shape[0]), interpolation=cv2.INTER_CUBIC)


def depth(session, bgr):
    """The whole picture once, and square pieces of it for finer forms, each brought to the scale of the whole."""
    whole = estimate(session, bgr)
    h, w = whole.shape
    side = min(h, w)
    total, much = np.zeros_like(whole), np.zeros_like(whole)
    for x in np.linspace(0, w - side, max(2, int(np.ceil(w / side)) + 1)).astype(int):
        part = estimate(session, bgr[:side, x:x + side])
        a, b = np.polyfit(part.ravel(), whole[:side, x:x + side].ravel(), 1)
        ramp = np.minimum(np.arange(side) + 1, side - np.arange(side)).astype(np.float32)
        total[:side, x:x + side] += (part * a + b) * ramp
        much[:side, x:x + side] += ramp
    fine = np.where(much > 0, total / np.maximum(much, 1e-6), whole)
    return 0.5 * whole + 0.5 * fine


def calm(d, wide, soft):
    """Near things grow by a few spots, so that what is stretched lies in the far part; then the steps are softened."""
    d = cv2.dilate(d, np.ones((wide, wide)))
    return cv2.GaussianBlur(d, (0, 0), soft)


def main():
    session = onnxruntime.InferenceSession(sys.argv[1], providers=["CPUExecutionProvider"])
    folder = Path(sys.argv[2])
    look = Path(sys.argv[3]) if len(sys.argv) > 3 else None
    about = json.loads((folder / "layers.json").read_text())
    rect = lambda n: about[n]["rect"]

    # the back: measured against the line where wall and floor meet, so most of the foot of the wall stays where it is
    back = cv2.imread(str(folder / "back.png"))
    d = depth(session, back)
    x0, y0, rw, rh = rect("back")
    k = back.shape[1] / rw                       # painting spots per spot of the game
    line = np.array(about["back"]["ground"])
    foot = (np.interp(np.arange(back.shape[1]) / k + x0, line[:, 0], line[:, 1]) - y0) * k
    ys = np.arange(back.shape[0])[:, None]
    wall = np.array([d[int(f) - 6, i] for i, f in enumerate(foot)])
    ref = float(np.median(wall))
    spread = float(np.percentile(d[ys < foot - 6], 98) - np.percentile(d[ys < foot - 6], 1))
    share = np.clip((d - ref) / spread * 0.11, FURTHER, NEARER)
    share = calm(share, 9, 7)
    # The floor already has its own depth. What stands on it keeps its shape down to the foot, and the floor just in front goes along,
    # less and less: a pillar held fast at its foot would bend there.
    at_foot = np.array([share[int(f) - 6, c] for c, f in enumerate(foot)], np.float32)
    at_foot = cv2.GaussianBlur(at_foot[None], (0, 0), 6)[0]
    down = np.clip((ys - (foot - 6)) / 100, 0, 1)
    share = np.where(ys < foot - 6, share, at_foot * (1 - down * down * (3 - 2 * down)))
    write(folder / "back_deep.png", share, look)

    # the things in front: measured where they stand, on the wall behind them, and only inside them
    scene = back.astype(np.float32)
    for name in ("machines", "props", "arcade"):
        im = cv2.imread(str(folder / f"{name}.png"), cv2.IMREAD_UNCHANGED)
        rx, ry, w, h = rect(name)
        size = (round(w * k), round(h * k))
        im = cv2.resize(im, size, interpolation=cv2.INTER_AREA)
        left, top = round((rx - x0) * k), round((ry - y0) * k)
        sx, sy = max(0, -left), max(0, -top)
        ex, ey = min(size[0], back.shape[1] - left), min(size[1], back.shape[0] - top)
        a = im[..., 3].astype(np.float32) / 255
        place = scene[top + sy:top + ey, left + sx:left + ex]
        over = a[sy:ey, sx:ex, None]
        place[:] = im[sy:ey, sx:ex, :3] * over + place * (1 - over)
        d = np.zeros_like(a)
        d[sy:ey, sx:ex] = depth(session, scene.astype(np.uint8))[top + sy:top + ey, left + sx:left + ex]
        solid = (a > 0.5).astype(np.uint8)
        n, label = cv2.connectedComponents(solid)
        share = np.zeros_like(a)
        for i in range(1, n):
            these = label == i
            share[these] = np.clip((d[these] - np.median(d[these])) / spread * 0.11, -0.025, 0.025)
        share = cv2.GaussianBlur(share, (0, 0), 4)
        # the outline and the foot of a thing stay where they are
        inside = cv2.distanceTransform(solid, cv2.DIST_L2, 5)
        t = np.clip(inside / 30, 0, 1)
        if name != "arcade":
            low = np.zeros_like(a)
            for i in range(1, n):
                rows = np.where((label == i).any(axis=1))[0]
                low[label == i] = rows.max()
            t *= np.clip((low - np.arange(a.shape[0])[:, None]) / 40, 0, 1)
        write(folder / f"{name}_deep.png", share * t * t * (3 - 2 * t), look)


def write(path, share, look):
    out = np.clip((share / SPAN + 0.5) * 255, 0, 255).round().astype(np.uint8)
    cv2.imwrite(str(path), out, [cv2.IMWRITE_PNG_COMPRESSION, 9])
    print(path.name, f"{share.min():.3f} .. {share.max():.3f}")
    if look:
        look.mkdir(parents=True, exist_ok=True)
        cv2.imwrite(str(look / path.name), np.clip((share / 0.11 + 0.5) * 255, 0, 255).astype(np.uint8))


if __name__ == "__main__":
    main()
