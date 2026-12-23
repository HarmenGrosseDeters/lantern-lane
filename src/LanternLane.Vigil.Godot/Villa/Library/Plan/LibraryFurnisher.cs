using System;
using System.Collections.Generic;
using System.Linq;
using g3;
using LanternLane.Vigil.Core.Villa;

namespace LanternLane.Vigil.Godot.Villa.Furnish;

/// <summary>
/// The furnished Library, as a plan of boxes, prisms and facets. It knows nothing of the engine: the Godot side turns the plan
/// into meshes, a test runs it into a <see cref="FootprintLedger"/> to check the rule that everything higher than 2 cm stands
/// within 0.3 m of an obstacle of the rules or outside the fighting floor. Points are in game space: x east, y north, z up.
/// Everything here is seeded and in fixed order, so the plan is the same on every run.
/// </summary>
public sealed partial class LibraryFurnisher
{
    private readonly IFurnishSink s;
    private readonly VillaLayout layout;
    private readonly FurnishFeatures f = new();
    private readonly Random rng = new(1207);

    private LibraryFurnisher(VillaLayout layout, IFurnishSink sink)
    {
        this.layout = layout;
        s = sink;
    }

    /// <summary>Sends the whole furnishing of the Library to <paramref name="sink"/> and returns what the engine must animate.</summary>
    public static FurnishFeatures Build(VillaLayout layout, IFurnishSink sink)
    {
        var b = new LibraryFurnisher(layout, sink);
        b.Plan();
        return b.f;
    }

    private void Plan()
    {
        Shell();
        Parquet();
        Carpet();
        Skins();
        Ceiling();
        Doorways();
        Pillars();
        Gallery();
        NorthWall();
        Niches();
        Furniture();
        Bookcases();
        Traces();
        Light();
    }

    // ---------------------------------------------------------------- palette

    private static Tint C(double r, double g, double b, double a = 1) => new((float)r, (float)g, (float)b, (float)a);

    private static readonly Tint Oak = C(0.47, 0.33, 0.20);
    private static readonly Tint WarmOak = C(0.55, 0.39, 0.24);
    private static readonly Tint DarkOak = C(0.30, 0.20, 0.13);
    private static readonly Tint Walnut = C(0.21, 0.13, 0.09);
    private static readonly Tint Brass = C(0.84, 0.66, 0.30);
    private static readonly Tint StoneLight = C(0.52, 0.50, 0.56);
    private static readonly Tint Stone = C(0.40, 0.38, 0.46);
    private static readonly Tint StoneDark = C(0.30, 0.29, 0.37);
    private static readonly Tint Marble = C(0.74, 0.74, 0.78);
    private static readonly Tint Parchment = C(0.88, 0.82, 0.68);
    private static readonly Tint Lamp = C(1.0, 0.78, 0.36);
    private static readonly Tint Sky = C(0.20, 0.28, 0.46);
    private static readonly Tint Soot = C(0.09, 0.07, 0.07);
    private static readonly Tint Velvet = C(0.14, 0.30, 0.30);
    private static readonly Tint Leather = C(0.40, 0.14, 0.12);

    private static readonly Tint[] BookPalette =
    {
        C(0.56, 0.20, 0.22), C(0.22, 0.38, 0.28), C(0.24, 0.32, 0.50), C(0.72, 0.56, 0.30),
        C(0.42, 0.24, 0.38), C(0.52, 0.34, 0.22), C(0.30, 0.18, 0.14), C(0.64, 0.62, 0.52)
    };

    private static readonly Vector3d Up = new(0, 0, 1);

    private Tint BookColour(Random r)
    {
        var c = BookPalette[r.Next(BookPalette.Length)];
        return c.Scaled((float)(0.82 + 0.3 * r.NextDouble()));
    }

    // ---------------------------------------------------------------- noise

    private static double Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)x * 374761393u + (uint)y * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return h / 4294967296.0;
        }
    }

    /// <summary>Smooth value noise in 0..1.</summary>
    internal static double Noise(double x, double y)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        double fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
        return (a + (b - a) * fx) + ((c + (d - c) * fx) - (a + (b - a) * fx)) * fy;
    }

    // ---------------------------------------------------------------- frames of reference

    /// <summary>A wall (or the floor's own axes) as a line: u runs along it, o runs away from it into the room.</summary>
    private readonly record struct Run(double X, double Y, double Dx, double Dy, double Nx, double Ny)
    {
        public Vector2d P(double u, double o) => new(X + Dx * u + Nx * o, Y + Dy * u + Ny * o);
        public Vector3d P3(double u, double o, double z) { var p = P(u, o); return new(p.x, p.y, z); }
        public Vector3d Normal => new(Nx, Ny, 0);
    }

    private static readonly Run North = new(0, 40, 1, 0, 0, -1);
    private static readonly Run West = new(0, 20, 0, 1, 1, 0);       // u = y - 20
    private static readonly Run East = new(19.5, 20, 0, 1, -1, 0);   // u = y - 20
    private static readonly Run South = new(0, 20, 1, 0, 0, 1);
    private static readonly Run AbsX = new(0, 0, 1, 0, 0, 1);        // u = x, o = y
    private static readonly Run AbsY = new(0, 0, 0, 1, 1, 0);        // u = y, o = x

    private readonly record struct Opening(double U0, double U1, double Z0, double Z1, double Depth);

    private void RBox(Run r, double u0, double u1, double o0, double o1, double z0, double z1, Tint c, string tag,
        FurnishLayer layer = FurnishLayer.Solid, bool bottom = false)
    {
        var ring = new[] { r.P(u0, o0), r.P(u1, o0), r.P(u1, o1), r.P(u0, o1) };
        if (Ring.Area(ring) < 0) Array.Reverse(ring);
        s.Prism(layer, ring, z0, z1, c, tag, bottom);
    }

    /// <summary>One upright facet in the plane <paramref name="o"/> away from the wall, its front towards the room.</summary>
    private void RFace(Run r, double u0, double u1, double o, double z0, double z1, Tint c, string tag, FurnishLayer layer = FurnishLayer.Solid) =>
        s.Quad(layer, r.P3(u0, o, z0), r.P3(u1, o, z0), r.P3(u1, o, z1), r.P3(u0, o, z1), r.Normal, c, tag);

    private void RDisc(Run r, double uc, double zc, double rad, double o, Tint c, string tag, int n = 14, FurnishLayer layer = FurnishLayer.Solid)
    {
        for (int i = 0; i < n; i++)
        {
            double a0 = Math.PI * 2 * i / n, a1 = Math.PI * 2 * (i + 1) / n;
            s.Tri(layer, r.P3(uc, o, zc), r.P3(uc + Math.Cos(a0) * rad, o, zc + Math.Sin(a0) * rad),
                r.P3(uc + Math.Cos(a1) * rad, o, zc + Math.Sin(a1) * rad), r.Normal, c, tag);
        }
    }

    private void Box(double x0, double y0, double x1, double y1, double z0, double z1, Tint c, string tag,
        FurnishLayer layer = FurnishLayer.Solid, bool bottom = false) =>
        s.Prism(layer, Ring.Rect(x0, y0, x1, y1), z0, z1, c, tag, bottom);

    private void Cyl(double cx, double cy, double rad, double z0, double z1, Tint c, string tag, int n = 10,
        FurnishLayer layer = FurnishLayer.Solid, bool bottom = false) =>
        s.Prism(layer, Ring.Disc(cx, cy, rad, n), z0, z1, c, tag, bottom);

    private void Flat(FurnishLayer layer, double x0, double y0, double x1, double y1, double z, Tint c, string tag) =>
        s.Quad(layer, new(x0, y0, z), new(x1, y0, z), new(x1, y1, z), new(x0, y1, z), Up, c, tag);

    /// <summary>A flat polygon fan on the floor (a wax drop, a puddle).</summary>
    private void FlatDisc(FurnishLayer layer, double cx, double cy, double rad, double z, Tint c, string tag, int n = 6, double squash = 1, double turn = 0)
    {
        for (int i = 0; i < n; i++)
        {
            double a0 = turn + Math.PI * 2 * i / n, a1 = turn + Math.PI * 2 * (i + 1) / n;
            s.Tri(layer, new(cx, cy, z), new(cx + Math.Cos(a0) * rad, cy + Math.Sin(a0) * rad * squash, z),
                new(cx + Math.Cos(a1) * rad, cy + Math.Sin(a1) * rad * squash, z), Up, c, tag);
        }
    }

    /// <summary>A box turned about its centre; the front of the piece looks along <paramref name="yaw"/>.</summary>
    private void Turned(double cx, double cy, double fwd, double side, double yaw, double z0, double z1, Tint c, string tag,
        FurnishLayer layer = FurnishLayer.Solid, bool bottom = false) =>
        s.Prism(layer, Ring.Turned(cx, cy, fwd, side, yaw), z0, z1, c, tag, bottom);

    private static Vector2d Local(double cx, double cy, double yaw, double u, double v) =>
        new(cx + u * Math.Cos(yaw) - v * Math.Sin(yaw), cy + u * Math.Sin(yaw) + v * Math.Cos(yaw));

    // ---------------------------------------------------------------- shell and the surfaces on it

    private const double Top = 6.6;
    private const double Thick = 1.2;

    private static readonly Opening[] NorthOpenings =
    {
        new(0.9, 3.3, 0.0, 3.1, 1.1),    // niche with a window, under the gallery
        new(8.5, 11.1, 0.0, 1.3, 0.6),   // fire box
        new(8.7, 10.9, 3.85, 5.35, 0.7), // lunette over the fireplace
        new(15.4, 17.8, 0.0, 4.7, 1.1),  // tall window niche in the east
    };

    private static readonly Opening[] WestOpenings =
    {
        new(3.2, 6.8, 3.35, 5.10, 0.75),   // y 23.2 .. 26.8
        new(9.55, 11.05, 0.0, 2.7, 1.1),   // niche behind the west desk (y 29.55 .. 31.05)
        new(13.0, 16.8, 3.35, 5.10, 0.75), // y 33 .. 36.8
    };

    private void Shell()
    {
        ShellRun(North, -Thick, 19.5, NorthOpenings, "shell:north");
        ShellRun(West, -1.0, 20.0, WestOpenings, "shell:west");
        foreach (var o in NorthOpenings.Concat(WestOpenings).Select((o, i) => (o, i)))
        {
            var r = o.i < NorthOpenings.Length ? North : West;
            Window(r, o.o);
        }
    }

    private void ShellRun(Run r, double uMin, double uMax, Opening[] ops, string tag)
    {
        var cuts = new SortedSet<double> { uMin, uMax };
        foreach (var o in ops) { cuts.Add(o.U0); cuts.Add(o.U1); }
        var us = cuts.ToArray();
        var wall = C(0.30, 0.28, 0.35);
        for (int i = 0; i < us.Length - 1; i++)
        {
            double a = us[i], b = us[i + 1];
            if (b - a < 0.02) continue;
            double mid = (a + b) / 2;
            var gaps = ops.Where(o => mid >= o.U0 && mid <= o.U1).OrderBy(o => o.Z0).ToList();
            double z = 0;
            foreach (var g in gaps)
            {
                if (g.Z0 > z + 0.01) RBox(r, a, b, -Thick, 0, z, g.Z0, wall, tag);
                RBox(r, a, b, -Thick, -g.Depth, g.Z0, g.Z1, wall, tag);
                z = Math.Max(z, g.Z1);
            }
            if (Top > z + 0.01) RBox(r, a, b, -Thick, 0, z, Top, wall, tag);
        }
    }

    /// <summary>Glass lit by the sky, a lattice and a sill at the back of an opening (all of it outside the floor).</summary>
    private void Window(Run r, Opening o)
    {
        if (o.Z0 < 0.01 && o.Z1 < 2.0) return; // the fire box has no window
        double zb = o.Z0 + (o.Z0 < 0.01 ? 0.65 : 0.12), zt = o.Z1 - 0.12;
        double u0 = o.U0 + 0.14, u1 = o.U1 - 0.14, oo = -o.Depth + 0.03;
        RFace(r, u0, u1, oo, zb, zt, Sky, "window:glass", FurnishLayer.Glow);
        RFace(r, u0, u1, oo + 0.01, zb, zt, C(0.55, 0.70, 0.95, 0.20), "window:pane", FurnishLayer.Glass);
        int nv = Math.Max(1, (int)Math.Round((u1 - u0) / 0.62));
        for (int i = 0; i <= nv; i++)
        {
            double u = u0 + (u1 - u0) * i / nv;
            RBox(r, u - 0.025, u + 0.025, oo + 0.01, oo + 0.09, zb - 0.03, zt + 0.03, Stone, "window:bar");
        }
        int nh = Math.Max(1, (int)Math.Round((zt - zb) / 0.75));
        for (int j = 0; j <= nh; j++)
        {
            double z = zb + (zt - zb) * j / nh;
            RBox(r, u0 - 0.03, u1 + 0.03, oo + 0.01, oo + 0.09, z - 0.025, z + 0.025, Stone, "window:bar");
        }
        // sill
        RBox(r, o.U0, o.U1, -o.Depth + 0.01, -o.Depth + 0.40, zb - 0.1, zb - 0.03, StoneLight, "window:sill");
    }

    // ---------------------------------------------------------------- floor

    private const double CarpetX0 = 6.2, CarpetX1 = 13.4, CarpetY0 = 21.0, CarpetY1 = 37.56;

    private bool InsideLibraryObstacle(double x, double y)
    {
        var p = new Vector2d(x, y);
        foreach (var o in layout.Obstacles)
            if (o.Room == VillaRoomId.Library && o.PropKind != VillaPropKind.Wall && LibraryRules.Inside(o.Ring.ToArray(), p)) return true;
        return false;
    }

    private void Parquet()
    {
        Flat(FurnishLayer.Floor, 0, 20, 19.5, 40, 0.0, C(0.10, 0.075, 0.06), "floor:base");
        const double panel = 0.72;
        for (int i = 0; i * panel < 19.5; i++)
            for (int j = 0; j * panel < 20.0; j++)
            {
                double x0 = i * panel, y0 = 20 + j * panel;
                double x1 = Math.Min(x0 + panel, 19.5), y1 = Math.Min(y0 + panel, 40);
                if (x0 >= CarpetX0 - 0.01 && x1 <= CarpetX1 + 0.01 && y0 >= CarpetY0 - 0.01 && y1 <= CarpetY1 + 0.01) continue;
                bool across = (i + j) % 2 == 0;
                double tone = ((i + j) % 2 == 0 ? 1.0 : 0.86) * (0.92 + 0.16 * Noise(i * 0.7, j * 0.7));
                for (int b = 0; b < 8; b++)
                {
                    double t0 = b * 0.09, t1 = t0 + 0.084;
                    var col = C(0.50, 0.36, 0.22).Scaled((float)(tone * (0.86 + 0.28 * Hash(i * 8 + b, j))));
                    double bx0, by0, bx1, by1;
                    if (across) { bx0 = x0; bx1 = x1 - 0.004; by0 = y0 + t0; by1 = Math.Min(y1, y0 + t1); }
                    else { by0 = y0; by1 = y1 - 0.004; bx0 = x0 + t0; bx1 = Math.Min(x1, x0 + t1); }
                    if (bx1 <= bx0 + 0.01 || by1 <= by0 + 0.01) continue;
                    if (InsideLibraryObstacle((bx0 + bx1) / 2, (by0 + by1) / 2)) continue;
                    Flat(FurnishLayer.Floor, bx0, by0, bx1, by1, 0.004, col, "floor:board");
                }
            }
    }

    private void Carpet()
    {
        const double cell = 0.24;
        int nx = (int)Math.Round((CarpetX1 - CarpetX0) / cell), ny = (int)Math.Round((CarpetY1 - CarpetY0) / cell);
        var gold = C(0.74, 0.58, 0.28);
        var wine = C(0.40, 0.10, 0.13);
        var deep = C(0.24, 0.06, 0.09);
        var navy = C(0.13, 0.17, 0.30);
        var faded = C(0.50, 0.40, 0.34);
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < ny; j++)
            {
                int ring = Math.Min(Math.Min(i, nx - 1 - i), Math.Min(j, ny - 1 - j));
                Tint c;
                if (ring == 0) c = deep;
                else if (ring == 1) c = gold;
                else if (ring == 2) c = deep;
                else if (ring is 3 or 4) c = ((i + j) / 2) % 2 == 0 ? gold.Scaled(0.85f) : navy;
                else if (ring == 5) c = deep;
                else
                {
                    c = wine;
                    double cx = (nx - 1) / 2.0;
                    int row = (int)Math.Round((j - 8) / 20.0) * 20 + 8;
                    double a = Math.Abs(i - cx), b = Math.Abs(j - row);
                    double d = a / 7.0 + b / 10.0;
                    if (d < 0.55) c = gold.Scaled(0.8f);
                    else if (d < 1.0) c = navy;
                    else if (d < 1.15) c = gold.Scaled(0.7f);
                    else if (((i + j) % 8 == 0) && (Math.Abs(i - cx) > 2)) c = wine.Scaled(0.8f);
                }
                double wear = Noise(i * 0.17 + 4, j * 0.17);
                double path = Math.Exp(-Math.Pow((i - (nx - 1) / 2.0) / 7.0, 2));
                double w = Math.Clamp((wear - 0.40) * 1.2 * (0.35 + 0.65 * path), 0, 0.34);
                c = Tint.Mix(c, faded, (float)w);
                double stain = Noise(i * 0.8 + 40, j * 0.8 + 7);
                if (stain > 0.84) c = c.Scaled(0.78f);
                Flat(FurnishLayer.Floor, CarpetX0 + i * cell + 0.003, CarpetY0 + j * cell + 0.003, CarpetX0 + (i + 1) * cell - 0.003, CarpetY0 + (j + 1) * cell - 0.003,
                    0.010, c, "carpet");
            }
        // fringe at both ends
        for (int end = 0; end < 2; end++)
            for (int k = 0; k < nx * 2; k++)
            {
                double x = CarpetX0 + (k + 0.5) * cell / 2;
                double yA = end == 0 ? CarpetY0 : CarpetY1;
                double dy = end == 0 ? -0.18 : 0.18;
                Flat(FurnishLayer.Floor, x - 0.012, Math.Min(yA, yA + dy), x + 0.012, Math.Max(yA, yA + dy), 0.009, k % 2 == 0 ? Parchment.Scaled(0.8f) : Parchment.Scaled(0.62f), "carpet:fringe");
            }
        // moonlight from the lunette
        var l0 = new Vector3d(8.0, 39.6, 0.020); var r0 = new Vector3d(11.6, 39.6, 0.020);
        var l1 = new Vector3d(6.4, 33.4, 0.020); var r1 = new Vector3d(13.2, 33.4, 0.020);
        var l2 = new Vector3d(5.3, 27.2, 0.020); var r2 = new Vector3d(14.3, 27.2, 0.020);
        var near = C(0.58, 0.74, 1.0, 0.34); var mid = C(0.50, 0.68, 0.98, 0.18); var far = C(0.45, 0.62, 0.95, 0.0);
        s.Tri(FurnishLayer.Shine, l0, r0, r1, Up, near, near, mid, "moon");
        s.Tri(FurnishLayer.Shine, l0, r1, l1, Up, near, mid, mid, "moon");
        s.Tri(FurnishLayer.Shine, l1, r1, r2, Up, mid, mid, far, "moon");
        s.Tri(FurnishLayer.Shine, l1, r2, l2, Up, mid, far, far, "moon");
    }

    // ---------------------------------------------------------------- wainscot and wallpaper

    private void Skins()
    {
        Skin(North, 0, 19.5, NorthOpenings, new (double, double)[] { (6.35, 7.15), (7.7, 11.9), (12.45, 13.75), (14.7, 15.0) }, "skin:north");
        Skin(West, 0, 20, WestOpenings, new (double, double)[] { (0, 0.0) }, "skin:west");
        Skin(East, 0, 20, new[] { new Opening(11.8, 15.4, 0, 4.6, 0.0) }, Array.Empty<(double, double)>(), "skin:east");
    }

    private void Skin(Run r, double uMin, double uMax, Opening[] ops, (double A, double B)[] bare, string tag)
    {
        // wood panelling up to 1.2 m: stiles, rails and a panel field per 0.6 m
        for (double u = uMin; u < uMax - 0.01; u += 0.6)
        {
            double a = u, b = Math.Min(u + 0.6, uMax);
            if (ops.Any(o => o.Z0 < 1.2 && o.U1 > a && o.U0 < b) || bare.Any(x => x.B > a && x.A < b)) continue;
            double shade = 0.9 + 0.2 * Hash((int)(u * 10), (int)(r.X * 3 + r.Y));
            RBox(r, a, b, 0, 0.045, 0, 0.11, DarkOak.Scaled((float)shade), tag);
            RBox(r, a, b, 0, 0.055, 1.08, 1.2, DarkOak.Scaled((float)shade), tag);
            RBox(r, a, a + 0.05, 0, 0.05, 0.11, 1.08, DarkOak.Scaled((float)shade), tag);
            RBox(r, a + 0.05, b, 0, 0.03, 0.11, 1.08, Walnut.Scaled((float)(shade * 1.15)), tag);
        }
        // striped wallpaper above, worn by water stains
        var cuts = new SortedSet<double> { uMin, uMax };
        for (double u = uMin; u < uMax; u += 0.3) cuts.Add(u);
        foreach (var o in ops) { cuts.Add(Math.Clamp(o.U0, uMin, uMax)); cuts.Add(Math.Clamp(o.U1, uMin, uMax)); }
        var us = cuts.ToArray();
        for (int i = 0; i < us.Length - 1; i++)
        {
            double a = us[i], b = us[i + 1];
            if (b - a < 0.02) continue;
            double mid = (a + b) / 2;
            int stripe = (int)Math.Floor(mid / 0.3);
            double stain = Noise(mid * 0.9 + r.X, r.Y * 0.4 + 3);
            var col = (stripe % 2 == 0 ? C(0.34, 0.40, 0.42) : C(0.27, 0.32, 0.36)).Scaled((float)(0.82 + 0.3 * stain));
            double z = 1.26;
            foreach (var g in ops.Where(o => mid > o.U0 && mid < o.U1 && o.Z1 > 1.26).OrderBy(o => o.Z0))
            {
                if (g.Z0 > z + 0.02) RFace(r, a, b, 0.03, z, Math.Min(g.Z0, 4.4), col, tag);
                z = Math.Max(z, g.Z1);
            }
            if (z < 4.4 - 0.02) RFace(r, a, b, 0.03, z, 4.4, col, tag);
        }
    }

    // ---------------------------------------------------------------- ceiling edge

    private void Ceiling()
    {
        var beam = Oak.Scaled(0.85f);
        // cornice with dentils all around, hugging the walls
        // (not along the south: the picture is looked at from there, and a band there would cover the fight)
        foreach (var (r, u0, u1) in new[] { (North, 0.0, 19.5), (West, 0.0, 20.0), (East, 0.0, 20.0) })
        {
            RBox(r, u0, u1, 0, 0.28, 4.62, 5.0, StoneLight.Scaled(0.9f), "cornice");
            RBox(r, u0, u1, 0, 0.16, 4.5, 4.62, Stone, "cornice");
            for (double u = u0 + 0.1; u < u1 - 0.1; u += 0.24)
                RBox(r, u, u + 0.11, 0, 0.12, 4.38, 4.5, StoneLight, "dentil");
        }
        // cross beams with brass studs, and two long beams that make coffers
        foreach (double y in new[] { 24.0, 28.5, 33.0, 36.6 })
        {
            RBox(AbsX, 0.1, 19.4, y - 0.19, y + 0.19, 4.80, 5.08, beam, "beam");
            RBox(AbsX, 0.1, 19.4, y - 0.09, y + 0.09, 4.70, 4.80, DarkOak, "beam");
            for (double x = 1.0; x < 19.2; x += 1.8) RBox(AbsX, x - 0.04, x + 0.04, y - 0.2, y + 0.2, 4.86, 4.95, Brass.Scaled(0.7f), "beam:stud");
        }
        foreach (double x in new[] { 5.0, 14.4 })
            RBox(AbsX, x - 0.16, x + 0.16, 20.1, 39.9, 4.80, 5.06, beam.Scaled(0.95f), "beam");
        foreach (double y in new[] { 24.0, 28.5, 33.0, 36.6 })
            foreach (double x in new[] { 0.28, 19.22 })
                RBox(AbsX, x - 0.12, x + 0.12, y - 0.2, y + 0.2, 4.3, 4.80, StoneLight.Scaled(0.85f), "corbel");
    }

    // ---------------------------------------------------------------- doorways and pillars

    private void Doorways()
    {
        // south, from the conservatory (x 8.0 .. 11.6): only stubs. The camera looks in from here, a frame that reaches the
        // ceiling would stand right in front of the lens and cover the fight (docs/vigil/rooms-for-the-flat-camera.md, "South")
        RBox(South, 7.72, 8.0, 0, 0.28, 0, 0.5, StoneLight, "doorstub:south");
        RBox(South, 11.6, 11.88, 0, 0.28, 0, 0.5, StoneLight, "doorstub:south");
        RBox(South, 7.66, 8.04, 0, 0.28, 0.5, 0.58, Stone, "doorstub:south");
        RBox(South, 11.56, 11.94, 0, 0.28, 0.5, 0.58, Stone, "doorstub:south");
        // east, towards the chapel (y 31.8 .. 35.4)
        RBox(East, 11.5, 11.8, 0, 0.28, 0, 4.9, StoneLight, "doorframe:east");
        RBox(East, 15.4, 15.7, 0, 0.28, 0, 4.9, StoneLight, "doorframe:east");
        RBox(East, 11.5, 15.7, 0, 0.28, 3.7, 4.9, StoneLight, "doorframe:east");
        RBox(East, 11.4, 15.8, 0, 0.30, 3.55, 3.7, Stone, "doorframe:east");
        // heavy wooden door leaves standing open against the wall, inside the frame's reach
        RBox(East, 15.7, 16.3, 0.0, 0.06, 0.0, 3.2, DarkOak, "door:east");
        RBox(East, 15.75, 16.25, 0.06, 0.09, 0.2, 3.0, Walnut, "door:east");
    }

    private void Pillars()
    {
        foreach (var o in layout.Obstacles.Where(o => o.Room == VillaRoomId.Library && o.PropKind == VillaPropKind.Pillar))
        {
            var ring = o.Ring.ToArray();
            var c = new Vector2d(ring.Average(p => p.x), ring.Average(p => p.y));
            string tag = "pillar:" + o.Name;
            s.Bind(o.Id);
            s.Prism(FurnishLayer.Solid, Ring.Scale(ring, c, 1.24), 0, 0.28, StoneDark, tag, true);
            s.Prism(FurnishLayer.Solid, Ring.Scale(ring, c, 1.12), 0.28, 0.52, Stone, tag);
            double z = 0.52;
            for (int k = 0; z < 3.95; k++)
            {
                double h = 0.44 + 0.08 * (k % 3), top = Math.Min(z + h, 3.95);
                double shade = 0.86 + 0.24 * Hash(o.Id * 7 + k, 3);
                s.Prism(FurnishLayer.Solid, Ring.Scale(ring, c, k % 2 == 0 ? 1.0 : 0.975), z, top - 0.012, StoneLight.Scaled((float)shade), tag);
                z = top;
            }
            s.Prism(FurnishLayer.Solid, Ring.Scale(ring, c, 1.10), 3.95, 4.18, Stone, tag);
            s.Prism(FurnishLayer.Solid, Ring.Scale(ring, c, 1.22), 4.18, 4.45, StoneLight.Scaled(0.92f), tag);
            s.Prism(FurnishLayer.Solid, Ring.Scale(ring, c, 1.34), 4.45, 4.85, Stone, tag);
            s.Bind(-1);
        }
    }

    // ---------------------------------------------------------------- gallery and spiral stair

    private const double DeckZ0 = 3.30, DeckZ1 = 3.46;

    private void Gallery()
    {
        // the deck hangs from the walls over the north-west corner; nothing stands on the floor beneath it
        RBox(North, 0.0, 6.3, 0, 2.6, DeckZ0, DeckZ1, WarmOak, "gallery:deck", bottom: true);
        RBox(West, 10.0, 17.4, 0, 2.3, DeckZ0, DeckZ1, WarmOak, "gallery:deck", bottom: true);
        RBox(North, 0.0, 6.3, 2.5, 2.62, 3.02, DeckZ0, DarkOak, "gallery:fascia");
        RBox(West, 10.0, 17.4, 2.2, 2.32, 3.02, DeckZ0, DarkOak, "gallery:fascia");
        for (double u = 0.3; u < 6.0; u += 0.9) RBox(North, u, u + 0.12, 0, 0.26, 2.7, DeckZ0, DarkOak, "gallery:corbel");
        for (double u = 10.3; u < 17.2; u += 0.9) RBox(West, u, u + 0.12, 0, 0.26, 2.7, DeckZ0, DarkOak, "gallery:corbel");

        // railing: rail, mid rail and balusters
        void Rail(Vector2d a, Vector2d b)
        {
            double len = (b - a).Length;
            var d = (b - a).Normalized;
            int n = Math.Max(2, (int)Math.Round(len / 0.30));
            s.Beam(FurnishLayer.Solid, new(a.x, a.y, 4.38), new(b.x, b.y, 4.38), 0.045, WarmOak, "gallery:rail");
            s.Beam(FurnishLayer.Solid, new(a.x, a.y, 3.62), new(b.x, b.y, 3.62), 0.03, DarkOak, "gallery:rail");
            for (int i = 0; i <= n; i++)
            {
                var p = a + d * (len * i / n);
                s.Beam(FurnishLayer.Solid, new(p.x, p.y, DeckZ1), new(p.x, p.y, 4.34), 0.022, i % 3 == 0 ? WarmOak : DarkOak, "gallery:baluster");
            }
        }
        Rail(new(2.3, 37.4), new(4.85, 37.4));
        Rail(new(2.3, 30.0), new(2.3, 37.4));
        Rail(new(0.05, 30.0), new(2.3, 30.0));
        Rail(new(6.3, 37.4), new(6.3, 39.6));

        // bookshelves on the wall behind the gallery
        Case(North, "case:gallery-north", 0.3, 4.8, 0, 0.29, new[] { 5.0, 4.7, 5.0 }, false, true, 4411, 1.5, 3.6);
        Case(West, "case:gallery-west", 10.3, 17.0, 0, 0.29, new[] { 5.0, 4.8, 5.0, 4.6 }, false, true, 4412, 1.65, 3.6);

        // spiral stair winding round the north-west pillar, bound to it
        var pillar = layout.Obstacles.First(o => o.Name == "LibraryPillarNW");
        var ring = pillar.Ring.ToArray();
        var c = new Vector2d(ring.Average(p => p.x), ring.Average(p => p.y));
        s.Bind(pillar.Id);
        const int steps = 11;
        const double rIn = 0.52, rOut = 0.88, dA = 24.0 * Math.PI / 180;
        double a0 = Math.PI / 2 - dA * (steps - 1) - 0.1;
        double rise = DeckZ1 / steps;
        for (int i = 0; i < steps; i++)
        {
            double a = a0 + dA * i, b = a + dA * 1.12;
            Vector2d P(double rr, double aa) => new(c.x + Math.Cos(aa) * rr, c.y + Math.Sin(aa) * rr);
            var tread = new[] { P(rIn, a), P(rOut, a), P(rOut, b), P(rIn, b) };
            double top = rise * (i + 1);
            s.Prism(FurnishLayer.Solid, tread, top - 0.07, top, i % 2 == 0 ? WarmOak : Oak, "stair:tread", true);
            if (i % 2 == 0)
            {
                var pp = P(rOut - 0.04, a + dA * 0.5);
                s.Beam(FurnishLayer.Solid, new(pp.x, pp.y, top), new(pp.x, pp.y, top + 0.86), 0.018, DarkOak, "stair:post");
            }
        }
        for (int i = 0; i < steps - 1; i += 2)
        {
            var p0 = new Vector2d(c.x + Math.Cos(a0 + dA * (i + 0.5)) * (rOut - 0.04), c.y + Math.Sin(a0 + dA * (i + 0.5)) * (rOut - 0.04));
            var p1 = new Vector2d(c.x + Math.Cos(a0 + dA * (i + 2.5)) * (rOut - 0.04), c.y + Math.Sin(a0 + dA * (i + 2.5)) * (rOut - 0.04));
            s.Beam(FurnishLayer.Solid, new(p0.x, p0.y, rise * (i + 1) + 0.88), new(p1.x, p1.y, rise * (i + 3) + 0.88), 0.03, WarmOak, "stair:rail");
        }
        s.Bind(-1);
    }
}
