"""Draws the witch like the other figures of the villa: soft paint, coloured shadows, brown ink lines.

python3 draw_witch.py            the three pictures of the game: Art/manor/witch_doll.png, witch_broom.png, ghost_witch.png
python3 draw_witch.py glb <dir>  her two poses as coloured 3D models, for other games

Needs numpy, scipy, scikit-image, trimesh, embreex and pillow. The shapes come from witch_model.py.
"""
import os, sys, time
import numpy as np, trimesh
from scipy import ndimage as nd
from PIL import Image
from trimesh.ray.ray_pyembree import RayMeshIntersector
import witch_model as W

ORDER = ["skin", "eye", "tooth", "hat", "spider", "hair", "brow", "dress", "shawl", "nail", "trousers", "wood", "straw", "band"]

def noise(shape, cell, seed):
    r = np.random.default_rng(seed)
    g = r.normal(size=(int(shape[0] / cell) + 4, int(shape[1] / cell) + 4))
    z = nd.zoom(g, (shape[0] / (g.shape[0] - 3), shape[1] / (g.shape[1] - 3)), order=3)[: shape[0], : shape[1]]
    return z / z.std()

def draw(pose, height, box, samples=20, detail=1.0, only=None, key=(-.55, .75, .75), seed=1):
    t0 = time.time()
    parts = W.build(pose, detail)
    if only: parts = [p for p in parts if p[0] in only]
    v = np.vstack([p[1] for p in parts]); n = np.cumsum([0] + [len(p[1]) for p in parts])
    f = np.vstack([p[2] + o for p, o in zip(parts, n)]); col = np.vstack([p[3] for p in parts])
    pid = np.concatenate([np.full(len(p[2]), ORDER.index(p[0])) for p in parts])
    obj = np.concatenate([np.full(len(p[2]), i) for i, p in enumerate(parts)])
    m = trimesh.Trimesh(v, f, process=False); vn = m.vertex_normals
    print(pose, "triangles", len(f), f"{time.time()-t0:.0f}s")
    R = RayMeshIntersector(m)
    x0, x1, y0, y1 = box; hh = height; ww = int(round(hh * (x1 - x0) / (y1 - y0)))
    X, Y = np.meshgrid(x0 + (np.arange(ww) + .5) / ww * (x1 - x0), y1 - (np.arange(hh) + .5) / hh * (y1 - y0))
    tilt = np.radians(9.0)  # seen a little from above
    D = np.array([0, -np.sin(tilt), -np.cos(tilt)]); U = np.array([0, np.cos(tilt), -np.sin(tilt)])
    O = X.reshape(-1, 1) * np.array([1., 0, 0]) + Y.reshape(-1, 1) * U - D * 3
    tri = np.concatenate([R.intersects_first(O[i:i+300000], np.broadcast_to(D, O[i:i+300000].shape)) for i in range(0, len(O), 300000)])
    hit = tri >= 0; h = np.where(hit)[0]; T = tri[h]
    a, b, c = v[f[T, 0]], v[f[T, 1]], v[f[T, 2]]
    N0 = np.cross(b - a, c - a); den = N0 @ D; s = ((a - O[h]) * N0).sum(1) / np.where(np.abs(den) < 1e-15, 1e-15, den)
    P = O[h] + s[:, None] * D
    bc = trimesh.triangles.points_to_barycentric(np.stack([a, b, c], 1), P); bc = np.clip(np.nan_to_num(bc, nan=.33), 0, 1); bc /= bc.sum(1)[:, None]
    Nn = (vn[f[T]] * bc[..., None]).sum(1); Nn /= np.linalg.norm(Nn, axis=1)[:, None] + 1e-12
    Nn = np.where(((Nn @ D) > 0)[:, None], -Nn, Nn); C = (col[f[T]] * bc[..., None]).sum(1)
    rng = np.random.default_rng(seed)
    base = P + Nn * .0035
    def seen(dirs, far=None):
        out = np.empty(len(h), bool)
        for i in range(0, len(h), 300000): out[i:i+300000] = ~R.intersects_any(base[i:i+300000], dirs[i:i+300000])
        return out
    K = np.array(key, float); K /= np.linalg.norm(K)
    lit = np.zeros(len(h)); ns = max(4, samples // 3)
    for _ in range(ns):
        d = K + rng.normal(0, .10, (len(h), 3)); d /= np.linalg.norm(d, axis=1)[:, None]; lit += seen(d)
    lit /= ns
    ao = np.zeros(len(h))
    for _ in range(samples):
        d = Nn + (lambda q: q / np.linalg.norm(q, axis=1)[:, None])(rng.normal(size=(len(h), 3))); d /= np.linalg.norm(d, axis=1)[:, None] + 1e-9; ao += seen(d)
    ao /= samples
    print(f"rays {time.time()-t0:.0f}s")
    full = lambda q, fill=0.: (lambda z: (z.__setitem__(h, q), z.reshape(hh, ww, *q.shape[1:]))[1])(np.full((hh * ww, *q.shape[1:]), fill, float))
    return dict(mask=hit.reshape(hh, ww), N=full(Nn), C=full(C), lit=full(lit), ao=full(ao), id=full(pid[T].astype(float), -1), obj=full(obj[T].astype(float), -1), z=full(P @ -D, -9), ndl=full(Nn @ K), K=K)

def paint(g, height):
    k = height / 1400
    m = g["mask"]; w = m.astype(float)
    bl = lambda q, s: nd.gaussian_filter(q, (s, s) + (0,) * (q.ndim - 2))
    def soft(q, s):  # blur that does not leak over the outline
        ww = bl(w, s) + 1e-6
        return bl(q * (w if q.ndim == 2 else w[..., None]), s) / (ww if q.ndim == 2 else ww[..., None])
    wob = .5 * noise(m.shape, 38 * k, 5) + .35 * noise(m.shape, 13 * k, 6)
    lit, ao = soft(g["lit"], 5 * k), soft(g["ao"], 2.4 * k)
    sh = np.clip(g["ndl"], 0, 1) * lit
    sh = np.clip(sh + .055 * wob, 0, 1.1)
    st = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))
    tone = .42 * st(.02, .30, sh) + .38 * st(.34, .62, sh) + .20 * st(.72, .95, sh)
    C = g["C"]
    shadow = C ** 1.15 * np.array([.56, .46, .62]) + np.array([.045, .025, .065])
    mid = C
    light = np.clip(C * np.array([1.16, 1.10, .98]) + np.array([.085, .065, .03]), 0, 1)
    t = tone[..., None]
    out = np.where(t < .6, shadow + (mid - shadow) * (t / .6), mid + (light - mid) * ((t - .6) / .4))
    out *= (.42 + .58 * np.clip(ao * 1.25, 0, 1) ** .8)[..., None]
    fres = np.clip(1 - g["N"][..., 2], 0, 1) ** 3 * np.clip(g["N"][..., 0] * 2.5, 0, 1) * np.clip(ao * 1.4, 0, 1)
    out += (fres * .28)[..., None] * np.array([.62, .72, 1.0])
    out *= (1 + .030 * wob + .018 * noise(m.shape, 3.2 * k, 9))[..., None]
    glow = np.isin(g["id"], [1, 2])[..., None]  # eyes and tooth stay bright in the shade of the hat
    out = np.where(glow, out * .45 + C * .55, out)
    # ink: where depth jumps, where another thing begins, where a crease turns away
    def edge(q, lim):
        e = np.zeros(m.shape)
        for dy, dx in ((0, 1), (1, 0), (1, 1), (1, -1)):
            r = max(1, round(1.2 * k)); s = np.roll(q, (dy * r, dx * r), (0, 1)); e = np.maximum(e, np.abs(q - s))
        return e > lim
    ids = edge(g["id"], .5); hair = np.isin(g["id"], [5, 6, 12])
    jump = edge(g["z"], .030) & ~hair; hj = edge(g["z"], .035) & hair
    nx = np.maximum.reduce([np.abs(np.gradient(soft(g["N"][..., i], 1.3 * k), axis=j)) for i in range(3) for j in (0, 1)])
    crease = np.clip(nx / k * k - .10 / max(k, .3) * k, 0, 1) * 3 * (~hair) * (g["id"] != 1)
    width = 1.35 * k * (1 + .35 * noise(m.shape, 60 * k, 12))
    ink = bl((ids | jump).astype(float), 1.1 * k) * 1.9 + bl(hj.astype(float), .8 * k) * .5 + np.clip(crease, 0, .55)
    rim = m & ~nd.binary_erosion(m, iterations=max(1, round(2.6 * k)))
    ink = np.clip(np.maximum(ink * np.clip(.8 + .25 * wob, .3, 1.2), bl(rim.astype(float), .8 * k) * 1.25), 0, .92)
    inkc = np.clip(out * .28 + np.array([.10, .055, .085]) * .8, 0, 1)
    out = out * (1 - ink[..., None]) + inkc * ink[..., None]
    alpha = bl(nd.binary_dilation(m, iterations=1).astype(float), .7 * k)
    # colours run a little over the edge so that no dark fringe appears
    idx = nd.distance_transform_edt(~m, return_distances=False, return_indices=True)
    out = out[idx[0], idx[1]]
    return np.clip(np.dstack([out, alpha]), 0, 1)

def spirit(im, ids):
    """The same drawing as a ghost: pale and see-through, the lower part turns to mist, the eyes shine."""
    h, w = im.shape[:2]; c, a = im[..., :3], im[..., 3]
    lum = (c @ [.3, .55, .15])[..., None]; deep = np.array([.16, .22, .46])
    o = c * .42 + (deep + (np.array([.86, .96, 1.0]) - deep) * np.clip(lum * 1.25, 0, 1) ** .8) * .58
    y = np.linspace(0, 1, h)[:, None]
    fade = np.clip((.97 - y + noise((h, w), h / 22, 3) * .09 + noise((h, w), h / 60, 4) * .045) / .30, 0, 1)
    body = a * (.88 * fade)
    rim = np.clip(a - nd.gaussian_filter(a, h / 160), 0, 1) * 1.6
    o = np.clip(o + rim[..., None] * np.array([.5, .8, 1.]), 0, 1)
    eyes = nd.gaussian_filter((ids == ORDER.index("eye")).astype(float), h / 150)[..., None]
    o = np.clip(o + eyes * np.array([.35, .75, .9]), 0, 1)
    halo = nd.gaussian_filter(a * fade, h / 22) * .55
    al = np.clip(body + halo * (1 - body), 0, 1)
    col = (o * body[..., None] + np.array([.36, .62, 1.]) * (halo * (1 - body))[..., None]) / np.maximum(al, 1e-4)[..., None]
    return np.dstack([np.clip(col, 0, 1), al])


def main():
    box = {"sit": (-.62, .58, -.16, 1.28), "fly": (-.86, .78, -.40, 1.20)}
    if sys.argv[1:2] == ["glb"]:
        for pose in box:
            trimesh.Scene([trimesh.Trimesh(v, f, vertex_colors=np.clip(c * 255, 0, 255).astype(np.uint8), process=False)
                           for _, v, f, c in (q[:4] for q in W.build(pose, 1.0))]).export(os.path.join(sys.argv[2], f"witch_{pose}.glb"))
        return
    out = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../src/LanternLane.Hunt.Godot/Art/manor")
    big = 1200
    for name, pose, only, height in (("witch_doll", "sit", None, 420), ("witch_broom", "sit", ["wood", "straw", "band"], 420), ("ghost_witch", "fly", None, 400)):
        g = draw(pose, big, box[pose], only=only)
        im = paint(g, big)
        if name == "ghost_witch": im = spirit(im, g["id"])
        pic = Image.fromarray((im * 255).astype(np.uint8), "RGBA")
        pic = pic.resize((round(pic.width * height / big), height), Image.LANCZOS)
        if name == "witch_broom": pic = pic.rotate(94, expand=True, resample=Image.BICUBIC)  # the tip of the stick points to the right
        pic.crop(pic.getchannel("A").point(lambda v: 255 if v > 8 else 0).getbbox()).save(os.path.join(out, name + ".png"))


if __name__ == "__main__":
    main()
