"""The witch doll, modelled from code: soft shapes (distance fields) turned into meshes, hair and straw as tubes.

x to the right of the picture, y up, z towards the viewer. She is about one unit tall without the hat.
build(pose) returns a list of parts: name, vertices, faces, colour per vertex.
"""
import numpy as np
from skimage.measure import marching_cubes

V = lambda *a: np.array(a, dtype=float)


# ---------------------------------------------------------------- shapes
def ball(p, c, r):
    return np.linalg.norm(p - c, axis=1) - r


def egg(p, c, r):
    r = np.asarray(r, float)
    q = (p - c) / r
    k0, k1 = np.linalg.norm(q, axis=1), np.linalg.norm(q / r, axis=1)
    return k0 * (k0 - 1) / np.maximum(k1, 1e-9)


def rod(p, a, b, ra, rb):
    d = b - a
    h = np.clip((p - a) @ d / max(d @ d, 1e-12), 0, 1)
    return np.linalg.norm(p - a - h[:, None] * d, axis=1) - (ra + (rb - ra) * h)


def join(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0, 1)
    return b + (a - b) * h - k * h * (1 - h)


def cut(a, b, k):
    return -join(-a, b, k)


def chain(p, pts, rs, k):
    d = None
    for i in range(len(pts) - 1):
        e = rod(p, pts[i], pts[i + 1], rs[i], rs[i + 1])
        d = e if d is None else join(d, e, k)
    return d


def curve(pts, n):
    """Smooth curve through points (Catmull-Rom)."""
    P = np.asarray(pts, float)
    P = np.vstack([2 * P[0] - P[1], P, 2 * P[-1] - P[-2]])
    t = np.linspace(0, len(P) - 3 - 1e-9, n)
    i = t.astype(int)
    f = (t - i)[:, None]
    a, b, c, d = P[i], P[i + 1], P[i + 2], P[i + 3]
    return 0.5 * (2 * b + (c - a) * f + (2 * a - 5 * b + 4 * c - d) * f ** 2 + (3 * b - a - 3 * c + d) * f ** 3)


def mesh(f, lo, hi, step):
    lo, hi = np.asarray(lo, float), np.asarray(hi, float)
    n = np.ceil((hi - lo) / step).astype(int) + 1
    ax = [lo[i] + step * np.arange(n[i]) for i in range(3)]
    G = np.stack(np.meshgrid(*ax, indexing="ij"), -1).reshape(-1, 3)
    d = np.concatenate([f(G[i:i + 400000]) for i in range(0, len(G), 400000)]).reshape(n)
    v, t, _, _ = marching_cubes(d, 0.0, spacing=(step,) * 3)
    return v + lo, t[:, ::-1]


def tubes(lines, radii, sides=6):
    vs, fs, us, base = [], [], [], 0
    for L, R in zip(lines, radii):
        n = len(L)
        T = np.gradient(L, axis=0)
        T /= np.linalg.norm(T, axis=1)[:, None] + 1e-12
        up = np.where(np.abs(T[:, 1:2]) < 0.9, V(0, 1, 0), V(1, 0, 0))
        A = np.cross(T, up)
        for i in range(1, n):  # keep neighbours from twisting
            if A[i] @ A[i - 1] < 0:
                A[i] = -A[i]
        A /= np.linalg.norm(A, axis=1)[:, None] + 1e-12
        B = np.cross(T, A)
        ang = np.arange(sides) * 2 * np.pi / sides
        ring = L[:, None] + R[:, None, None] * (np.cos(ang)[None, :, None] * A[:, None] + np.sin(ang)[None, :, None] * B[:, None])
        vs.append(ring.reshape(-1, 3))
        us.append(np.repeat(np.linspace(0, 1, n), sides))
        i, j = np.meshgrid(np.arange(n - 1), np.arange(sides), indexing="ij")
        a, b = i * sides + j, i * sides + (j + 1) % sides
        fs.append(np.stack([np.stack([a, b, a + sides], -1), np.stack([b, b + sides, a + sides], -1)], 2).reshape(-1, 3) + base)
        base += n * sides
    return np.vstack(vs), np.vstack(fs), np.concatenate(us)


def turn(yaw=0, pitch=0, roll=0):
    y, p, r = np.radians([yaw, pitch, roll])
    Y = np.array([[np.cos(y), 0, np.sin(y)], [0, 1, 0], [-np.sin(y), 0, np.cos(y)]])
    X = np.array([[1, 0, 0], [0, np.cos(p), -np.sin(p)], [0, np.sin(p), np.cos(p)]])
    Z = np.array([[np.cos(r), -np.sin(r), 0], [np.sin(r), np.cos(r), 0], [0, 0, 1]])
    return Y @ X @ Z


# ---------------------------------------------------------------- colours (0..1, as painted)
SKIN, SKIN_RED, MOUTH = V(.86, .66, .50), V(.84, .42, .36), V(.36, .07, .09)
HAT, BAND, PINK = V(.17, .14, .21), V(.52, .22, .66), V(1.0, .30, .66)
PURPLE, HAIR0, HAIR1 = V(.56, .27, .74), V(.36, .17, .46), V(.74, .46, .82)
SHAWL, BLACK = V(.16, .13, .20), V(.15, .15, .20)
WOOD, STRAW, NAIL = V(.66, .43, .22), V(.88, .75, .48), V(.55, .44, .30)

POSES = {
    # she sits
    "sit": dict(
        head=V(.015, .690, .085), look=turn(-14, 4, 7), neck=V(.0, .52, .0), hip=V(0, .12, 0),
        arm_r=[V(-.13, .475, .0), V(-.285, .40, .09), V(-.300, .535, .195)], arm_l=[V(.13, .475, .0), V(.275, .30, .10), V(.135, .265, .27)],
        leg_r=[V(-.09, .11, .04), V(-.25, .15, .25), V(-.36, .055, .42)], leg_l=[V(.09, .11, .04), V(.23, .16, .27), V(.31, .055, .47)],
        foot_r=turn(-34, -52, 8), foot_l=turn(24, -56, -6),
        broom=[V(-.375, .004, .30), V(-.318, .90, .165)], straw_at_end=True, wind=V(0, 0, 0), hem_drop=0.0, tooth=.026),
    # the ghost: side-saddle on the flying broom, everything blows behind her
    "fly": dict(
        head=V(.085, .705, .10), look=turn(26, 6, -5), neck=V(.045, .53, .0), hip=V(-.02, .14, 0),
        arm_r=[V(-.10, .475, .03), V(-.20, .31, .15), V(-.035, .245, .315)], arm_l=[V(.17, .48, .0), V(.33, .43, .08), V(.44, .56, .16)],
        leg_r=[V(-.09, .13, .04), V(-.03, .06, .25), V(-.06, -.17, .24)], leg_l=[V(.07, .13, .04), V(.13, .07, .26), V(.13, -.14, .29)],
        foot_r=turn(20, 28, 0), foot_l=turn(34, 22, 0),
        broom=[V(.62, .125, .19), V(-.60, .045, .10)], straw_at_end=True, wind=V(-.34, .06, -.05), hem_drop=.05, tooth=-.034),
}


def head_shape(p):
    q = p.copy()
    q[:, 0] = np.abs(p[:, 0])
    d = egg(p, V(0, .02, 0), (.145, .165, .145))
    d = join(d, egg(q, V(.082, -.035, .098), (.052, .040, .045)), .035)                       # cheekbones
    d = join(d, rod(p, V(0, -.10, .055), V(0, -.165, .115), .070, .042), .05)                  # jaw
    d = join(d, rod(p, V(0, -.175, .125), V(0, -.205, .185), .036, .027), .03)                 # long chin, turned up
    d = cut(d, egg(q, V(.125, -.105, .10), (.045, .055, .05)), .04)                           # hollow cheeks
    d = cut(d, ball(q, V(.062, .022, .150), .046), .018)                                      # eye sockets
    d = join(d, rod(q, V(.022, .058, .150), V(.112, .098, .098), .021, .015), .016)           # angry brow
    d = join(d, chain(p, [V(0, .045, .140), V(0, .005, .200), V(.0, -.045, .238), V(.004, -.088, .240)], [.020, .028, .030, .015], .02), .018)  # nose
    d = join(d, ball(q, V(.027, -.040, .188), .019), .014)
    d = join(d, ball(p, V(.024, -.018, .222), .0095), .004)                                   # wart
    # laughing mouth: a sickle, higher at the corners
    m = p - V(0, -.112, .13)
    m[:, 1] -= 2.6 * p[:, 0] ** 2
    lip = egg(m, V(0, 0, 0), (.083, .036, .085))
    d = join(d, np.maximum(np.abs(lip) - .008, d - .010), .010)
    d = cut(d, egg(m, V(0, 0, .01), (.074, .026, .085)), .006)
    # wrinkles beside nose and on the brow
    for x0, y0, x1, y1 in ((.045, -.045, .092, -.095), (.030, .100, .075, .118)):
        d = cut(d, rod(q, V(x0, y0, .165), V(x1, y1, .125), .006, .004), .008)
    return d


def fold(p, axis_a, axis_b, n, amp, seed=0.0):
    """Cloth folds that run along a limb: ripples around its axis, growing towards b."""
    d = axis_b - axis_a
    L = np.linalg.norm(d)
    d = d / L
    h = np.clip((p - axis_a) @ d / L, 0, 1.2)
    u = np.cross(d, V(.3, .2, 1))
    u /= np.linalg.norm(u)
    w = np.cross(d, u)
    a = np.arctan2((p - axis_a) @ w, (p - axis_a) @ u)
    return amp * h * (np.sin(n * a + seed + 1.6 * h) + 0.45 * np.sin((2 * n + 1) * a + 2.1 * seed))


def hand(p, wrist, aim, palm, side, curl, spread=1.0):
    """Bony hand: aim = where the fingers point, palm = where the palm looks."""
    aim = aim / np.linalg.norm(aim)
    palm = palm - aim * (palm @ aim)
    palm /= np.linalg.norm(palm)
    s = np.cross(aim, palm) * side
    q = np.stack([(p - wrist) @ s, (p - wrist) @ aim, (p - wrist) @ palm], 1)
    d = join(rod(q, V(0, -.05, 0), V(0, .01, 0), .017, .019), egg(q, V(0, .036, 0), (.031, .033, .016)), .014)
    tips = []
    for i, (x, l) in enumerate(((-.025, .82), (-.009, 1.0), (.009, .95), (.025, .74))):
        a = V(x, .056, 0)
        out = V(x * .55 * spread, 0, 0)
        c1, c2, c3 = curl * .6, curl * 1.35, curl * 1.9
        b = a + l * .034 * V(0, np.cos(c1), np.sin(c1)) + out * .5
        c = b + l * .030 * V(0, np.cos(c2), np.sin(c2)) + out * .4
        e = c + l * .026 * V(0, np.cos(c3), np.sin(c3)) + out * .2
        d = join(d, chain(q, [a, b, c, e], [.0108, .0100, .0088, .0066], .006), .008)
        d = join(d, ball(q, b, .0122), .005)
        tips.append((c, e))
    b = V(-.045, .038, .018)
    c = b + V(-.012, .024, .020)
    d = join(d, chain(q, [V(-.020, .012, .006), b, c], [.013, .0112, .0078], .006), .010)
    tips.append((b, c))
    M = np.stack([s, aim, palm])
    return d, [(wrist + a @ M, wrist + e @ M) for a, e in tips]


def foot(p, ankle, R, side):
    q = (p - ankle) @ R  # z = towards the toes, y = instep
    q[:, 0] *= side
    d = join(rod(q, V(0, .05, -.004), V(0, -.022, -.012), .026, .031), rod(q, V(0, -.030, .015), V(.004, -.036, .105), .029, .027), .03)
    d = join(d, egg(q, V(.004, -.036, .110), (.047, .019, .032)), .02)
    for x, r, l in ((-.036, .0185, .040), (-.010, .0135, .038), (.009, .0122, .033), (.026, .0112, .026), (.041, .0105, .017)):
        d = join(d, rod(q, V(x * .9, -.036, .128), V(x * 1.12, -.030, .130 + l), r * .9, r), .007)
    return d


def spider(c, n, up, size):
    """Little spider lying on a surface: returns balls and legs in space."""
    n = n / np.linalg.norm(n)
    up = up - n * (up @ n)
    up /= np.linalg.norm(up)
    s = np.cross(up, n)
    at = lambda x, y, h=.05: c + size * (x * s + y * up + h * n)
    legs = []
    for k, (y0, x1, y1, x2, y2) in enumerate(((.25, .75, .75, 1.0, 1.5), (.12, .95, .35, 1.6, .75), (-.02, .95, -.2, 1.6, -.75), (-.14, .7, -.65, .95, -1.5))):
        for e in (-1, 1):
            legs.append(curve([at(e * .12, y0), at(e * x1, y1, .22), at(e * x2, y2, .02)], 9))
    return at, legs


def build(pose="sit", detail=1.0, seed=3):
    J, rng, parts = POSES[pose], np.random.default_rng(seed), []
    H, LOOK, wind = J["head"], J["look"], J["wind"]

    def add(name, v, f, col):
        col = np.broadcast_to(np.asarray(col, float), (len(v), 3)).copy()
        parts.append((name, v, f, col))

    st = .0045 / detail
    toh = lambda v: v @ LOOK.T + H

    # ---- head
    v, f = mesh(head_shape, (-.19, -.27, -.17), (.19, .21, .30), st * .8)
    col = np.broadcast_to(SKIN, (len(v), 3)).copy()
    q = v.copy(); q[:, 0] = np.abs(q[:, 0])
    red = np.exp(-((q - V(.088, -.040, .135)) ** 2).sum(1) / .0016) * .55 + np.exp(-((v - V(.004, -.085, .25)) ** 2).sum(1) / .0011) * .65 + np.exp(-((v - V(0, -.21, .20)) ** 2).sum(1) / .0010) * .35
    col += np.clip(red, 0, .8)[:, None] * (SKIN_RED - col)
    m = v - V(0, -.112, .13); m[:, 1] -= 2.6 * v[:, 0] ** 2
    inside = egg(m, V(0, 0, .01), (.0745, .0265, .086)) < .0012
    col[inside & (v[:, 2] < .185)] = MOUTH
    lid = np.exp(-(ball(q, V(.062, .022, .150), .046) / .010) ** 2) * (q[:, 2] > .08)
    col += (lid * .5)[:, None] * (V(.55, .34, .46) - col)
    wart = ball(v, V(.024, -.018, .222), .010) < .001
    col[wart] = V(.62, .36, .28)
    add("skin", toh(v), f, col)

    # ---- eyes: pale blue, wide open; the lids cut them
    for e, r in ((-1, .043), (1, .046)):
        c = V(e * .062, .020, .128)
        v, f = mesh(lambda p: ball(p, c, r), c - .055, c + .055, .0014 / detail)
        g = V(-e * .10 + .10, -.06, 1.0); g /= np.linalg.norm(g)
        a = np.arccos(np.clip(((v - c) / r) @ g, -1, 1))
        col = np.where((a < .58)[:, None], V(.50, .82, .95), V(.97, .96, .90))
        col = np.where((np.abs(a - .56) < .07)[:, None], V(.16, .34, .50), col)
        col = np.where((a < .24)[:, None], V(.05, .05, .10), col)
        hl = np.linalg.norm((v - c) / r - (g + V(-.22, .26, .0)) / np.linalg.norm(g + V(-.22, .26, 0)), axis=1) < .13
        col = np.where(hl[:, None], V(1, 1, 1), col)
        add("eye", toh(v), f, col)
        lidf = lambda p, c=c, r=r, e=e: np.maximum(np.maximum(ball(p, c, r + .0055), -ball(p, c, r - .002)), -(p[:, 1] - c[1] - .019 + e * (p[:, 0] - c[0]) * -.34))
        v, f = mesh(lidf, c - .06, c + .06, .003 / detail)
        add("skin", toh(v), f, SKIN * .55 + V(.62, .36, .52) * .45)

    # ---- one tooth
    tx = J["tooth"]
    tf = lambda p: egg(p, V(tx, -.098 + 2.6 * tx * tx, .186 if tx < 0 else .192), (.0135, .0195, .009))
    v, f = mesh(tf, V(tx - .026, -.125, .168), V(tx + .026, -.065, .21), .002)
    add("tooth", toh(v), f, V(.98, .94, .78))

    # ---- hat
    spine = [V(0, .125, -.025), V(.004, .235, -.035), V(-.030, .345, -.040), V(-.095, .425, -.028), V(-.170, .445, -.01), V(-.228, .400, .005)]
    if pose == "fly":
        spine = [V(0, .125, -.025), V(-.012, .235, -.04), V(-.055, .335, -.045), V(-.135, .395, -.03), V(-.225, .400, -.01), V(-.285, .345, .0)]
    rad = [.158, .118, .078, .050, .029, .012]

    def hat(p):
        d = chain(p, spine, rad, .03)
        d = np.maximum(d, -(p[:, 1] - .105))
        d += .0045 * np.sin(62 * p[:, 1] + 9 * p[:, 0] + 3 * np.sin(14 * p[:, 2])) * np.clip((p[:, 1] - .14) * 9, 0, 1)
        a, r = np.arctan2(p[:, 0], p[:, 2]), np.hypot(p[:, 0], p[:, 2] + .015)
        y = .134 + .020 * np.cos(a) + .022 * np.sin(2 * a + .8) + .010 * np.sin(5 * a + 2) - .22 * np.clip(r - .15, 0, 1) ** 1.3
        R = .262 + .012 * np.sin(3 * a + 1) + .006 * np.sin(11 * a)
        brim = np.maximum(np.abs(p[:, 1] - y) - .0075, r - R) * .8
        return join(d, brim, .022)

    v, f = mesh(hat, (-.33, -.03, -.33), (.29, .50, .29), st)
    col = np.broadcast_to(HAT, (len(v), 3)).copy()
    r = np.hypot(v[:, 0], v[:, 2] + .015)
    col[(v[:, 1] > .158) & (v[:, 1] < .200) & (r < .165)] = BAND
    add("hat", toh(v), f, col)

    # ---- pink spiders on hat and shawl (projected onto the surface)
    def onto(fn, p, d, n=60):
        p = p.astype(float).copy()
        for _ in range(n):
            p += d * max(fn(p[None])[0], -.02) * .8
        e = 1e-3
        g = np.array([fn((p + e * a)[None])[0] - fn((p - e * a)[None])[0] for a in np.eye(3)])
        return p, g / np.linalg.norm(g)

    def add_spider(fn, start, direction, up, size, place):
        c, n = onto(fn, start, direction)
        at, legs = spider(c, n, up, size)
        L = []
        for l in legs:
            L.append(np.array([onto(fn, x + n * .03, -n, 25)[0] + n * .004 for x in l]))
        vv, ff, _ = tubes(L, [np.full(9, size * .085)] * 8, 5)
        add("spider", place(vv), ff, PINK)
        body = lambda p: np.minimum(ball(p, at(0, -.32, .15), size * .36), ball(p, at(0, .22, .12), size * .22))
        vv, ff = mesh(body, c - size, c + size, size * .07)
        add("spider", place(vv), ff, PINK)

    add_spider(hat, V(.018, .282, .3), V(0, 0, -1), V(-.3, 1, 0), .037, toh)
    add_spider(hat, V(-.082, .400, .3) if pose == "sit" else V(-.098, .362, .3), V(0, 0, -1), V(-1, .6, 0), .019, toh)

    # ---- hair: wild locks from under the hat
    lines, radii, shade = [], [], []
    n = 150
    for i in range(n):
        a = rng.uniform(-np.pi, np.pi)
        if abs(a) < .62:
            continue
        s = np.sign(a)
        root = V(np.sin(a) * .140, rng.uniform(.06, .125), np.cos(a) * .135 - .01)
        out = V(np.sin(a), 0, np.cos(a) * .7)
        L = rng.uniform(.20, .50) * (1.15 if abs(a) > 1.0 else .8)
        wild = rng.normal(0, 1, 3)
        p1 = root + out * rng.uniform(.03, .08) + V(0, -.05 * L / .4, 0)
        p2 = p1 + out * rng.uniform(.0, .07) + V(0, -.42 * L, .02) + wild * .020
        p3 = p2 + out * rng.uniform(-.03, .06) + V(0, -.42 * L, .02) + rng.normal(0, 1, 3) * .035
        p4 = p3 + V(s * rng.uniform(-.05, .10), rng.uniform(-.10, .03), .01) + rng.normal(0, 1, 3) * .02
        P = np.array([root, p1, p2, p3, p4])
        P = P @ LOOK.T * 1.0 + H
        w = np.array([0, .12, .45, .85, 1.25])[:, None]
        P = P + w * wind * rng.uniform(.55, 1.25) + w * V(0, 1, 0) * np.linalg.norm(wind) * rng.uniform(-.05, .55)
        C = curve(P, 18)
        t = np.linspace(0, 1, 18)
        lines.append(C); radii.append((.0205 * rng.uniform(.55, 1.2)) * (1 - t) ** .7 * (.55 + 1.2 * t * (1 - t)) + .0010)
        shade.append(rng.uniform(0, 1))
    for i in range(34):  # single hairs that stand off
        a = rng.uniform(.75, np.pi) * rng.choice([-1, 1])
        root = V(np.sin(a) * .15, rng.uniform(.0, .10), np.cos(a) * .13)
        out = V(np.sin(a), 0, np.cos(a))
        P = [root, root + out * .07 + rng.normal(0, .02, 3), root + out * rng.uniform(.06, .14) + V(0, rng.uniform(-.22, .02), 0), root + out * rng.uniform(.06, .19) + V(0, rng.uniform(-.42, -.12), 0) + rng.normal(0, .02, 3)]
        P = np.array(P) @ LOOK.T + H + np.array([0, .2, .6, 1.2])[:, None] * wind * rng.uniform(.6, 1.3)
        lines.append(curve(P, 16)); radii.append(np.linspace(.0030, .0012, 16)); shade.append(rng.uniform(.4, 1))
    v, f, u = tubes(lines, radii, 6)
    sh = np.repeat(shade, [len(l) * 6 for l in lines])
    k = np.clip(.15 + .55 * u + .45 * (sh - .5), 0, 1)[:, None]
    add("hair", v, f, HAIR0 * (1 - k) + HAIR1 * k)
    lines, radii = [], []  # bushy white eyebrows
    for e in (-1, 1):
        for i in range(26):
            t = rng.uniform(0, 1)
            a = V(e * (.020 + .092 * t), .066 + .042 * t, .166 - .056 * t ** 1.5)
            b = a + V(e * rng.uniform(.010, .034), rng.uniform(.004, .026), rng.uniform(.004, .014))
            lines.append(toh(curve([a, (a + b) / 2 + V(0, .005, .005), b], 6))); radii.append(np.linspace(.0036, .0008, 6))
    v, f, _ = tubes(lines, radii, 5)
    add("brow", v, f, V(.90, .86, .88))

    # ---- body: dress with a hunched back, wide sleeves, spread skirt
    hip, neck = J["hip"], J["neck"]
    ar, al, lr, ll = J["arm_r"], J["arm_l"], J["leg_r"], J["leg_l"]

    def torso(p):
        d = rod(p, hip + V(0, .02, 0), neck + V(0, -.10, -.015), .155, .112)
        d = join(d, egg(p, neck + V(0, -.075, -.045), (.150, .085, .085)), .05)
        d = join(d, rod(p, neck + V(0, -.06, 0), neck + V(0, .06, .03), .050, .042), .03)
        return d

    def dress(p):
        d = torso(p) + fold(p, neck, hip, 7, .010)
        c = hip + V(0, .10, -.02)  # folds fan out from the waist
        g, out = np.arctan2(p[:, 0] - c[0], p[:, 2] - c[2] + .10), np.hypot(p[:, 0] - c[0], p[:, 2] - c[2])
        fan = np.clip(out * 3.2 - .25, 0, 1.2) * (.011 * np.sin(17 * g + 1.3 * np.sin(5 * g)) + .006 * np.sin(31 * g + 1))
        for L, sd in ((lr, .4), (ll, 2.2)):
            end = L[0] + (L[1] - L[0]) * .86 + V(0, -J["hem_drop"], 0)
            ax = (end - L[0]) / np.linalg.norm(end - L[0])
            over = (p - end) @ ax - .035 - .014 * np.sin(30 * p[:, 0] + 26 * p[:, 1] + sd)
            leg = np.maximum(rod(p, L[0] + V(0, .01, 0), end + ax * .05, .118, .112) + fan, over)
            d = join(d, leg, .07)
        mid = (lr[1] + ll[1]) / 2
        lap = egg(p, hip + (mid - hip) * V(1, .35, .62) + V(0, -.02, 0), (.255, .105, abs(mid[2] - hip[2]) * .62 + .05)) + fan * 1.3
        d = join(d, lap, .06)
        for L, sd in ((lr, .4), (ll, 2.2)):  # the cloth is open where the legs come out
            ax = (L[1] - L[0]) / np.linalg.norm(L[1] - L[0])
            d = cut(d, rod(p, L[1] - ax * .055, L[1] + ax * .25, .088, .10), .012)
        return d

    lo = np.min([hip, *lr, *ll], 0) - .19
    hi = np.max([hip, *lr, *ll, neck], 0) + .19
    if pose == "sit":
        floor = dress
        dress_ = lambda p: np.maximum(floor(p), .004 - p[:, 1])
    else:
        dress_ = dress
    v, f = mesh(dress_, lo, hi, st * 1.15)
    hem = np.min([np.abs(rod(v, L[1] - (L[1] - L[0]) / np.linalg.norm(L[1] - L[0]) * .055, L[1] + (L[1] - L[0]), .088, .16)) for L in (lr, ll)], 0) < .012
    add("dress", v, f, np.where(hem[:, None], PURPLE * .62, PURPLE))

    for A, sd in ((ar, .3), (al, 1.7)):
        d1 = (A[2] - A[1]) / np.linalg.norm(A[2] - A[1])
        end = A[2] - d1 * .055

        def sleeve(p, A=A, end=end, d1=d1, sd=sd):
            d = rod(p, A[0], A[1], .070, .066) + fold(p, A[0], A[1], 5, .007, sd)
            low = rod(p, A[1], end + d1 * .05, .064, .094) + fold(p, A[1], end, 6, .012, sd + 1)
            low = np.maximum(low, (p - end) @ d1 - .006 * np.sin(5 * np.arctan2(p[:, 0] - end[0], p[:, 1] - end[1])))
            d = join(d, low, .035)
            hollow = np.maximum(rod(p, A[1] + d1 * .05, end + d1 * .06, .045, .080), -((p - end) @ d1 + .055))
            return cut(d, hollow, .008)

        v, f = mesh(sleeve, np.min(A, 0) - .13, np.max(A, 0) + .13, st)
        add("dress", v, f, PURPLE * 1.04)

    # ---- black shawl with fringe and a glint of pink thread
    top = lambda p: np.minimum(torso(p) + fold(p, neck, hip, 7, .010), join(rod(p, ar[0], ar[1], .070, .066), rod(p, al[0], al[1], .070, .066), .01))

    def shawl(p):
        d = np.abs(top(p) - .016) - .0065 + .0025 * np.sin(70 * p[:, 1] + 30 * p[:, 0])
        x = np.abs(p[:, 0] - neck[0])
        edge = neck[1] - .315 + .75 * np.maximum(x - .02, 0) + .008 * np.sin(60 * p[:, 0])
        edge = np.where(p[:, 2] < neck[2] - .02, neck[1] - .36 + .3 * x, edge)
        return np.maximum(np.maximum(d, edge - p[:, 1]), x - .245)

    v, f = mesh(shawl, neck + V(-.30, -.42, -.24), neck + V(.30, .10, .24), st)
    net = (np.abs(((v[:, 0] + v[:, 1]) * 26) % 1 - .5) < .055) | (np.abs(((v[:, 0] - v[:, 1]) * 26) % 1 - .5) < .055)
    add("shawl", v, f, np.where(net[:, None], SHAWL * .4 + V(.62, .26, .52) * .6, SHAWL))
    front = v[(v[:, 2] > neck[2] + .02)]
    lines, radii = [], []
    for x in np.linspace(-.20, .20, 38):
        near = front[np.abs(front[:, 0] - neck[0] - x) < .008]
        if len(near) == 0:
            continue
        a = near[np.argmin(near[:, 1])] + V(0, .004, .003)
        l = rng.uniform(.035, .06)
        lines.append(curve([a, a + V(rng.normal(0, .004), -l * .5, .008), a + V(rng.normal(0, .010), -l, .008) + wind * .10], 7)); radii.append(np.linspace(.0036, .0018, 7))
    v, f, _ = tubes(lines, radii, 5)
    add("shawl", v, f, SHAWL * 1.35)
    add_spider(shawl, neck + V(-.055, -.185, .35), V(0, 0, -1), V(.4, 1, 0), .021, lambda x: x)

    # ---- hands
    bd = J["broom"][1] - J["broom"][0]
    bd /= np.linalg.norm(bd)
    def add_hand(A, aim, palm, side, curl, spread=1.0):
        _, tips = hand(A[2][None], A[2], aim, palm, side, curl, spread)
        v, f = mesh(lambda p: hand(p, A[2], aim, palm, side, curl, spread)[0], A[2] - .15, A[2] + .15, .0028 / detail)
        add("skin", v, f, SKIN * V(.97, .95, .93))
        for a, e in tips:  # long nails
            d = (e - a) / np.linalg.norm(e - a)
            v, f, _ = tubes([curve([e - d * .004, e + d * .010, e + d * .021], 6)], [np.array([.0058, .0058, .0052, .0040, .0024, .0008])], 6)
            add("nail", v, f, NAIL)

    if pose == "sit":
        add_hand([*ar[:2], ar[2] + V(.040, .0, -.012)], V(-.92, .34, .06), V(.05, .10, 1), 1, 1.25)
        add_hand(al, V(-.92, .10, .36), V(-.10, .95, .25), 1, .55, 1.6)
    else:
        add_hand(ar, V(.85, -.22, .42), V(.05, -.9, -.3), 1, .55, 1.4)
        add_hand(al, V(.45, .88, .10), V(-.35, .1, .93), 1, .42, 2.0)

    # ---- legs in black, bare feet
    for L, R, side in ((lr, J["foot_r"], 1), (ll, J["foot_l"], -1)):
        shin = L[1] + (L[2] - L[1]) * .93
        d1 = (L[2] - L[1]) / np.linalg.norm(L[2] - L[1])
        leg = lambda p, L=L, shin=shin, d1=d1: np.maximum(join(rod(p, L[0], L[1], .085, .072), rod(p, L[1], L[2], .068, .050), .03) + fold(p, L[1], shin, 5, .006), (p - shin) @ d1 - .004)
        v, f = mesh(leg, np.min(L, 0) - .10, np.max(L, 0) + .10, st)
        if pose == "sit":
            v[:, 1] = np.maximum(v[:, 1], .001)
        add("trousers", v, f, BLACK)
        v, f = mesh(lambda p, L=L, R=R, side=side: foot(p, L[2], R, side), L[2] - .2, L[2] + .2, .0036 / detail)
        add("skin", v, f, SKIN * V(.98, .96, .95))

    # ---- broom
    a, b = J["broom"]
    side = np.cross(bd, V(0, 0, 1)); side /= np.linalg.norm(side)
    dep = np.cross(bd, side)
    joint = b - bd * .27
    C = np.array([a + (joint + bd * .04 - a) * t + side * .004 * np.sin(9 * t) for t in np.linspace(0, 1, 30)])
    v, f, _ = tubes([np.vstack([C[:1] - bd * .001, C, C[-1:] + bd * .001])], [np.concatenate([[1e-4], .0125 + .0012 * np.sin(np.arange(30) * 1.3), [1e-4]])], 10)
    add("wood", v, f, WOOD)
    lines, radii, shade = [], [], []
    for i in range(int(330 * detail)):
        g, r = rng.uniform(0, 2 * np.pi), np.sqrt(rng.uniform(0, 1))
        o = np.cos(g) * side + np.sin(g) * dep * .7
        l = rng.uniform(.22, .30)
        P = [joint - bd * .035 + o * r * .012, joint + o * r * .021, joint + bd * l * .45 + o * r * .052, joint + bd * l + o * r * .066 + rng.normal(0, .009, 3) + wind * .05]
        lines.append(curve(P, 12)); radii.append(np.linspace(.0042, .0016, 12)); shade.append(rng.uniform(.72, 1.08))
    v, f, u = tubes(lines, radii, 5)
    add("straw", v, f, STRAW * (np.repeat(shade, 12 * 5) * (.80 + .25 * u))[:, None])
    for o in (-.012, .0, .012):
        g = np.linspace(0, 2 * np.pi, 25)
        L = joint + bd * o + .0245 * (np.cos(g)[:, None] * side + .9 * np.sin(g)[:, None] * dep)
        v, f, _ = tubes([L], [np.full(25, .0055)], 6)
        add("band", v, f, BAND * .9)
    return parts
