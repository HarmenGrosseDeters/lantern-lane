using System;
using System.Collections.Generic;
using System.Linq;
using g3;
using LanternLane.Vigil.Core.Villa;

namespace LanternLane.Vigil.Godot.Villa.Furnish;

public sealed partial class LibraryFurnisher
{
    // ---------------------------------------------------------------- shared small shapes

    private void Sphere(Vector3d c, double rad, int bands, int segs, Func<double, double, Tint> col, string tag)
    {
        Vector3d P(double t, double p) => new(c.x + rad * Math.Sin(t) * Math.Cos(p), c.y + rad * Math.Sin(t) * Math.Sin(p), c.z + rad * Math.Cos(t));
        for (int j = 0; j < bands; j++)
        {
            double t0 = Math.PI * j / bands, t1 = Math.PI * (j + 1) / bands;
            for (int i = 0; i < segs; i++)
            {
                double p0 = Math.PI * 2 * i / segs, p1 = Math.PI * 2 * (i + 1) / segs;
                var a = P(t0, p0); var b = P(t0, p1); var cc = P(t1, p1); var d = P(t1, p0);
                var tint = col((t0 + t1) / 2, (p0 + p1) / 2);
                var out0 = (a + cc) * 0.5 - c;
                if (j == 0) s.Tri(FurnishLayer.Solid, a, cc, d, out0, tint, tag);
                else if (j == bands - 1) s.Tri(FurnishLayer.Solid, a, b, cc, out0, tint, tag);
                else s.Quad(FurnishLayer.Solid, a, b, cc, d, out0, tint, tag);
            }
        }
    }

    /// <summary>A sloped top: <paramref name="zLow"/> at x0 rising to <paramref name="zHigh"/> at x1, on a body whose top is at <paramref name="zBase"/>.</summary>
    private void Wedge(double x0, double y0, double x1, double y1, double zBase, double zLow, double zHigh, Tint c, string tag)
    {
        s.Quad(FurnishLayer.Solid, new(x0, y0, zLow), new(x1, y0, zHigh), new(x1, y1, zHigh), new(x0, y1, zLow), new(0.3, 0, 1), c, tag);
        s.Quad(FurnishLayer.Solid, new(x1, y0, zBase), new(x1, y1, zBase), new(x1, y1, zHigh), new(x1, y0, zHigh), new(1, 0, 0), c.Scaled(0.8f), tag);
        s.Quad(FurnishLayer.Solid, new(x0, y0, zBase), new(x1, y0, zBase), new(x1, y0, zHigh), new(x0, y0, zLow), new(0, -1, 0), c.Scaled(0.85f), tag);
        s.Quad(FurnishLayer.Solid, new(x0, y1, zBase), new(x0, y1, zLow), new(x1, y1, zHigh), new(x1, y1, zBase), new(0, 1, 0), c.Scaled(0.85f), tag);
        if (zLow > zBase + 0.005)
            s.Quad(FurnishLayer.Solid, new(x0, y0, zBase), new(x0, y0, zLow), new(x0, y1, zLow), new(x0, y1, zBase), new(-1, 0, 0), c.Scaled(0.8f), tag);
    }

    /// <summary>Cloth hanging in folds along a wall: a zigzag of upright strips. Curtains sway, the cover of the mirror does not.</summary>
    private void Drape(Run r, double u0, double u1, double zBottom, double zTop, double o, Tint col, string tag, FurnishLayer layer)
    {
        int n = Math.Max(2, (int)Math.Ceiling((u1 - u0) / 0.10));
        for (int i = 0; i < n; i++)
        {
            double ua = u0 + (u1 - u0) * i / n, ub = u0 + (u1 - u0) * (i + 1) / n;
            double oa = o + (i % 2) * 0.07, ob = o + ((i + 1) % 2) * 0.07;
            var shade = col.Scaled(i % 2 == 0 ? 1.0f : 0.80f);
            // curtains: the vertex alpha says how freely a point moves (nothing at the rod, most at the hem)
            var hem = layer == FurnishLayer.Curtain ? shade with { A = 1f } : shade;
            var rod = layer == FurnishLayer.Curtain ? shade with { A = 0f } : shade;
            var a = r.P3(ua, oa, zBottom); var b = r.P3(ub, ob, zBottom); var c = r.P3(ub, ob, zTop); var d = r.P3(ua, oa, zTop);
            s.Tri(layer, a, b, c, r.Normal, hem, hem, rod, tag);
            s.Tri(layer, a, c, d, r.Normal, hem, rod, rod, tag);
        }
    }

    private void Bust(double cx, double cy, double z0, double yaw, string tag)
    {
        Turned(cx, cy, 0.14, 0.30, yaw, z0, z0 + 0.11, Marble, tag);
        Cyl(cx, cy, 0.085, z0 + 0.11, z0 + 0.19, Marble, tag, 8);
        Cyl(cx, cy, 0.045, z0 + 0.19, z0 + 0.26, Marble, tag, 8);
        Sphere(new(cx, cy, z0 + 0.35), 0.085, 5, 8, (_, _) => Marble.Scaled(0.95f), tag);
        var nose = Local(cx, cy, yaw, 0.085, 0);
        Turned(nose.x, nose.y, 0.03, 0.025, yaw, z0 + 0.33, z0 + 0.37, Marble, tag);
    }

    private void Frame(Run r, double u0, double u1, double z0, double z1, int seed, string tag)
    {
        var gold = Brass.Scaled(0.85f);
        double f0 = 0.05;
        RBox(r, u0, u1, 0, 0.05, z0, z0 + f0, gold, tag);
        RBox(r, u0, u1, 0, 0.05, z1 - f0, z1, gold, tag);
        RBox(r, u0, u0 + f0, 0, 0.05, z0 + f0, z1 - f0, gold, tag);
        RBox(r, u1 - f0, u1, 0, 0.05, z0 + f0, z1 - f0, gold, tag);
        // the painting: dusk landscape or a dark portrait, in a few flat colours
        var rnd = new Random(seed);
        int nu = Math.Max(2, (int)Math.Round((u1 - u0) / 0.28)), nz = Math.Max(2, (int)Math.Round((z1 - z0) / 0.28));
        bool portrait = (z1 - z0) > (u1 - u0);
        for (int i = 0; i < nu; i++)
            for (int j = 0; j < nz; j++)
            {
                double fz = j / (double)(nz - 1);
                Tint c = portrait
                    ? C(0.20, 0.14, 0.12).Scaled((float)(0.8 + 0.7 * Noise(i + seed, j * 0.9)))
                    : (fz > 0.5 ? C(0.22, 0.28, 0.44).Scaled((float)(0.8 + 0.5 * fz)) : C(0.16, 0.24, 0.16).Scaled((float)(0.7 + 0.6 * Noise(i * 1.3, j + seed))));
                if (portrait && i == nu / 2 && j == nz / 2 + 1) c = C(0.70, 0.55, 0.44);
                RFace(r, u0 + f0 + (u1 - u0 - 2 * f0) * i / nu, u0 + f0 + (u1 - u0 - 2 * f0) * (i + 1) / nu, 0.01,
                    z0 + f0 + (z1 - z0 - 2 * f0) * j / nz, z0 + f0 + (z1 - z0 - 2 * f0) * (j + 1) / nz, c, tag);
            }
        _ = rnd;
    }

    private void Armchair(double cx, double cy, double yaw, Tint upholstery, string tag)
    {
        var wood = DarkOak;
        foreach (var (u, v) in new[] { (-0.28, -0.30), (-0.28, 0.30), (0.28, -0.30), (0.28, 0.30) })
        {
            var p = Local(cx, cy, yaw, u, v);
            Turned(p.x, p.y, 0.06, 0.06, yaw, 0, 0.20, wood, tag);
        }
        Turned(cx, cy, 0.72, 0.76, yaw, 0.20, 0.38, wood, tag);
        Turned(cx, cy, 0.60, 0.62, yaw, 0.38, 0.50, upholstery, tag);
        var back = Local(cx, cy, yaw, -0.30, 0);
        Turned(back.x, back.y, 0.14, 0.76, yaw, 0.38, 1.12, wood, tag);
        var cushion = Local(cx, cy, yaw, -0.21, 0);
        Turned(cushion.x, cushion.y, 0.10, 0.60, yaw, 0.50, 1.00, upholstery.Scaled(1.1f), tag);
        foreach (double v in new[] { -0.33, 0.33 })
        {
            var a = Local(cx, cy, yaw, 0.02, v);
            Turned(a.x, a.y, 0.64, 0.12, yaw, 0.38, 0.64, wood, tag);
            Turned(a.x, a.y, 0.66, 0.15, yaw, 0.64, 0.70, upholstery, tag);
        }
    }

    private void Globe(double x, double y, double z)
    {
        const string tag = "globe";
        Cyl(x, y, 0.10, z, z + 0.03, Brass, tag, 10);
        Cyl(x, y, 0.02, z + 0.03, z + 0.17, Brass, tag, 6);
        var c = new Vector3d(x, y, z + 0.36);
        Sphere(c, 0.19, 8, 14, (t, p) =>
        {
            double land = Noise(Math.Cos(p) * 2.2 + 5 * Math.Sin(t), Math.Sin(p) * 2.2 + 3 * Math.Cos(t) * 2);
            return land > 0.52 ? C(0.46, 0.44, 0.26) : C(0.16, 0.30, 0.40);
        }, tag);
        // brass meridian
        for (int k = 0; k < 12; k++)
        {
            double a0 = Math.PI * 2 * k / 12, a1 = Math.PI * 2 * (k + 1) / 12;
            s.Beam(FurnishLayer.Solid, new(x + Math.Cos(a0) * 0.215, y, c.z + Math.Sin(a0) * 0.215), new(x + Math.Cos(a1) * 0.215, y, c.z + Math.Sin(a1) * 0.215), 0.009, Brass, tag);
        }
    }

    private void DeskLamp(double x, double y, double z, string tag)
    {
        Cyl(x, y, 0.06, z, z + 0.03, Brass, tag, 8);
        Cyl(x, y, 0.012, z + 0.03, z + 0.30, Brass, tag, 6);
        Cyl(x, y, 0.07, z + 0.30, z + 0.42, Lamp, tag, 8, FurnishLayer.Glow);
        Cyl(x, y, 0.078, z + 0.42, z + 0.45, Brass, tag, 8);
    }

    private void Cup(double x, double y, double z, string tag)
    {
        Cyl(x, y, 0.055, z, z + 0.012, Parchment.Scaled(0.9f), tag, 8);
        Cyl(x, y, 0.036, z + 0.012, z + 0.085, Parchment, tag, 8);
        Box(x + 0.034, y - 0.007, x + 0.058, y + 0.007, z + 0.03, z + 0.07, Parchment, tag);
    }

    // ---------------------------------------------------------------- the north wall

    private void NorthWall()
    {
        var r = North;
        // fireplace: the breast stands 0.28 m off the wall, the firebox is cut into it
        RBox(r, 7.9, 8.5, 0, 0.28, 0, 1.45, StoneLight, "fireplace");
        RBox(r, 11.1, 11.7, 0, 0.28, 0, 1.45, StoneLight, "fireplace");
        RBox(r, 8.4, 11.2, 0, 0.28, 1.3, 1.45, Stone, "fireplace");
        RBox(r, 7.7, 11.9, 0, 0.30, 1.45, 1.62, Stone, "fireplace:mantel");
        RBox(r, 8.0, 11.6, 0, 0.20, 1.62, 3.55, StoneLight.Scaled(0.92f), "fireplace:breast");
        RBox(r, 8.35, 11.25, 0.20, 0.235, 1.95, 3.20, Stone, "fireplace:relief");
        RBox(r, 8.55, 11.05, 0.235, 0.26, 2.15, 3.0, StoneLight.Scaled(0.8f), "fireplace:relief");
        RBox(r, 7.8, 11.8, 0, 0.26, 3.55, 3.75, Stone, "fireplace:cornice");
        RFace(r, 8.5, 11.1, -0.59, 0.0, 1.3, Soot, "fire:back");
        // fire
        s.Beam(FurnishLayer.Solid, r.P3(8.9, -0.25, 0.14), r.P3(10.7, -0.25, 0.15), 0.07, C(0.20, 0.12, 0.08), "fire:log");
        s.Beam(FurnishLayer.Solid, r.P3(9.0, -0.45, 0.14), r.P3(10.5, -0.43, 0.14), 0.07, C(0.17, 0.10, 0.07), "fire:log");
        s.Beam(FurnishLayer.Solid, r.P3(9.3, -0.35, 0.29), r.P3(10.3, -0.36, 0.30), 0.065, C(0.22, 0.13, 0.08), "fire:log");
        RBox(r, 9.0, 10.7, -0.52, -0.12, 0.0, 0.06, C(0.95, 0.40, 0.12), "fire:embers", FurnishLayer.Glow);
        var pivot = r.P3(9.8, -0.34, 0.20);
        f.FirePivot = pivot;
        f.FireLight = r.P3(9.8, 0.45, 0.9);
        s.Pivot(FurnishLayer.Flame, pivot);
        for (int k = 0; k < 6; k++)
        {
            double uk = 9.15 + 0.26 * k, lean = (k % 2 == 0 ? -1 : 1) * 0.04, h = 0.46 + 0.16 * ((k * 7) % 3) / 2.0;
            var bottom = C(1.0, 0.50, 0.12);
            var tip = C(1.0, 0.86, 0.40);
            s.Tri(FurnishLayer.Flame, r.P3(uk - 0.13, -0.34, 0.2), r.P3(uk + 0.13, -0.34, 0.2), r.P3(uk + lean, -0.34, 0.2 + h), r.Normal, bottom, bottom, tip, "fire:flame");
        }
        // hearth stone, flat, and a brass fender
        s.Quad(FurnishLayer.Floor, r.P3(7.7, 0, 0.016), r.P3(11.9, 0, 0.016), r.P3(11.9, 0.3, 0.016), r.P3(7.7, 0.3, 0.016), Up, C(0.26, 0.25, 0.30), "hearth");
        RBox(r, 8.2, 11.4, 0.26, 0.285, 0.10, 0.125, Brass.Scaled(0.8f), "fender");
        foreach (double u in new[] { 8.2, 9.2, 10.4, 11.37 }) RBox(r, u, u + 0.03, 0.26, 0.285, 0.0, 0.10, Brass.Scaled(0.7f), "fender");

        // grandfather clock with a swinging pendulum, left of the fireplace
        const string ck = "clock";
        RBox(r, 6.45, 7.05, 0, 0.28, 0, 0.62, DarkOak, ck);
        RBox(r, 6.50, 7.00, 0, 0.30, 0.62, 0.70, Oak, ck);
        RBox(r, 6.55, 6.95, 0, 0.03, 0.70, 2.2, Walnut, ck);
        RBox(r, 6.52, 6.57, 0, 0.24, 0.70, 2.2, DarkOak, ck);
        RBox(r, 6.93, 6.98, 0, 0.24, 0.70, 2.2, DarkOak, ck);
        RBox(r, 6.52, 6.98, 0.21, 0.24, 0.70, 0.92, DarkOak, ck);
        RBox(r, 6.52, 6.98, 0.21, 0.24, 2.12, 2.2, DarkOak, ck);
        s.Quad(FurnishLayer.Glass, r.P3(6.57, 0.225, 0.92), r.P3(6.93, 0.225, 0.92), r.P3(6.93, 0.225, 2.12), r.P3(6.57, 0.225, 2.12), r.Normal, C(0.7, 0.8, 0.9, 0.12), ck);
        RBox(r, 6.47, 7.03, 0, 0.27, 2.2, 2.56, DarkOak, ck);
        RBox(r, 6.50, 7.00, 0, 0.24, 2.56, 2.66, Oak, ck);
        Cyl(r.P(6.75, 0.12).x, r.P(6.75, 0.12).y, 0.03, 2.66, 2.80, Brass, ck, 6);
        RDisc(r, 6.75, 2.38, 0.14, 0.275, Parchment, ck, 16);
        s.Beam(FurnishLayer.Solid, r.P3(6.75, 0.285, 2.38), r.P3(6.75, 0.285, 2.50), 0.008, Soot, ck);
        s.Beam(FurnishLayer.Solid, r.P3(6.75, 0.285, 2.38), r.P3(6.84, 0.285, 2.35), 0.008, Soot, ck);
        var pend = r.P3(6.75, 0.13, 2.10);
        f.PendulumPivot = pend;
        f.PendulumLength = 0.86;
        s.Pivot(FurnishLayer.Pendulum, pend);
        s.Beam(FurnishLayer.Pendulum, pend, r.P3(6.75, 0.13, 1.30), 0.008, Brass, ck + ":pendulum");
        RBox(r, 6.69, 6.81, 0.10, 0.16, 1.18, 1.30, Brass, ck + ":pendulum", FurnishLayer.Pendulum);

        // busts on pedestals either side of the fireplace
        RBox(r, 7.2, 7.5, 0, 0.28, 0, 0.92, Marble.Scaled(0.55f), "pedestal");
        Bust(r.P(7.35, 0.14).x, r.P(7.35, 0.14).y, 0.92, -Math.PI / 2, "bust:north");
        RBox(r, 11.98, 12.28, 0, 0.28, 0, 0.78, Marble.Scaled(0.55f), "pedestal");
        Bust(r.P(12.13, 0.14).x, r.P(12.13, 0.14).y, 0.78, -Math.PI / 2 + 0.3, "bust:north");

        // the covered mirror, left standing on two feet
        RBox(r, 12.55, 13.65, 0, 0.09, 0.30, 3.05, DarkOak, "mirror");
        RBox(r, 12.60, 12.75, 0, 0.2, 0, 0.30, DarkOak, "mirror");
        RBox(r, 13.45, 13.60, 0, 0.2, 0, 0.30, DarkOak, "mirror");
        Drape(r, 12.62, 13.58, 0.42, 3.0, 0.10, C(0.64, 0.64, 0.68), "mirror:cover", FurnishLayer.Solid);
        RBox(r, 12.58, 13.62, 0.09, 0.20, 2.92, 3.02, C(0.58, 0.58, 0.62), "mirror:cover");

        // pictures
        Frame(North, 3.55, 4.45, 1.55, 2.85, 71, "frame:north");
        Frame(North, 18.1, 19.2, 1.7, 3.0, 72, "frame:north");
        Frame(East, 1.0, 2.5, 3.3, 4.4, 73, "frame:east");
        Frame(East, 3.2, 5.0, 3.3, 4.3, 74, "frame:east");
        Frame(East, 5.8, 6.7, 3.2, 4.5, 75, "frame:east");
        Frame(East, 8.2, 9.8, 3.3, 4.35, 76, "frame:east");
        Frame(West, 0.5, 1.7, 2.2, 3.4, 77, "frame:west");
    }

    // ---------------------------------------------------------------- niches: chairs, curtains, small things

    private void Niches()
    {
        // north-west niche under the gallery
        Armchair(North.P(1.75, -0.55).x, North.P(1.75, -0.55).y, -Math.PI / 2, Leather, "chair:nw");
        Cyl(North.P(2.8, -0.5).x, North.P(2.8, -0.5).y, 0.2, 0.70, 0.74, DarkOak, "table:nw", 10);
        Cyl(North.P(2.8, -0.5).x, North.P(2.8, -0.5).y, 0.025, 0.0, 0.70, DarkOak, "table:nw", 6);
        Cyl(North.P(2.8, -0.5).x, North.P(2.8, -0.5).y, 0.12, 0.0, 0.03, DarkOak, "table:nw", 8);
        Cup(North.P(2.78, -0.48).x, North.P(2.78, -0.48).y, 0.74, "cup:nw");
        Drape(North, 0.62, 1.12, 0.10, 3.18, 0.04, Velvet, "curtain", FurnishLayer.Curtain);
        Drape(North, 3.08, 3.58, 0.10, 3.18, 0.04, Velvet, "curtain", FurnishLayer.Curtain);
        s.Beam(FurnishLayer.Solid, North.P3(0.5, 0.10, 3.22), North.P3(3.7, 0.10, 3.22), 0.018, Brass, "curtain:rod");

        // tall window niche in the north-east
        Armchair(North.P(16.95, -0.6).x, North.P(16.95, -0.6).y, -Math.PI / 2, C(0.20, 0.26, 0.40), "chair:ne");
        RBox(North, 15.7, 15.98, -0.46, -0.18, 0, 0.88, Marble.Scaled(0.55f), "pedestal");
        Bust(North.P(15.84, -0.32).x, North.P(15.84, -0.32).y, 0.88, -Math.PI / 2 - 0.4, "bust:ne");
        Drape(North, 15.08, 15.62, 0.10, 4.62, 0.04, Velvet, "curtain", FurnishLayer.Curtain);
        Drape(North, 17.62, 18.16, 0.10, 4.62, 0.04, Velvet, "curtain", FurnishLayer.Curtain);
        s.Beam(FurnishLayer.Solid, North.P3(14.95, 0.10, 4.68), North.P3(18.3, 0.10, 4.68), 0.02, Brass, "curtain:rod");

        // west niche behind the desk
        Armchair(West.P(10.3, -0.55).x, West.P(10.3, -0.55).y, 0, Leather.Scaled(0.9f), "chair:west");
        Drape(West, 9.22, 9.52, 0.10, 2.78, 0.04, Velvet, "curtain", FurnishLayer.Curtain);
        Drape(West, 11.08, 11.38, 0.10, 2.78, 0.04, Velvet, "curtain", FurnishLayer.Curtain);

        // high west windows: curtains above head height
        foreach (var (a, b) in new[] { (2.95, 3.4), (6.6, 7.05), (12.8, 13.25), (16.55, 17.0) })
            Drape(West, a, b, 3.45, 5.30, 0.04, Velvet, "curtain", FurnishLayer.Curtain);
        s.Beam(FurnishLayer.Solid, West.P3(2.9, 0.10, 5.34), West.P3(7.1, 0.10, 5.34), 0.02, Brass, "curtain:rod");
        s.Beam(FurnishLayer.Solid, West.P3(12.75, 0.10, 5.34), West.P3(17.05, 0.10, 5.34), 0.02, Brass, "curtain:rod");
    }

    // ---------------------------------------------------------------- desks

    private void Furniture()
    {
        // west reading desk with the globe
        {
            const string t = "desk:west";
            Box(0.8, 29.6, 2.0, 31.0, 0, 1.10, DarkOak, t);
            for (int k = 0; k < 2; k++)
            {
                double y0 = 29.7 + k * 0.65;
                Box(1.97, y0, 2.0, y0 + 0.55, 0.15, 1.0, Walnut, t);
                Box(2.0, y0 + 0.24, 2.03, y0 + 0.31, 0.55, 0.60, Brass, t);
            }
            Box(0.78, 29.58, 2.02, 31.02, 1.10, 1.20, WarmOak, t);
            Globe(1.30, 30.25, 1.20);
            DeskLamp(1.75, 30.82, 1.20, "lamp:west");
            Box(1.35, 29.75, 1.70, 30.00, 1.20, 1.245, BookPalette[0], t);
            Box(1.37, 29.77, 1.68, 29.98, 1.245, 1.26, Parchment, t);
            Cyl(1.78, 29.80, 0.03, 1.20, 1.25, Soot, t, 6);
            s.Beam(FurnishLayer.Solid, new(1.60, 29.9, 1.215), new(1.74, 30.05, 1.30), 0.006, Parchment, t);
            // a cup knocked from the desk, the spill beside it
            Turned(1.30, 29.43, 0.08, 0.07, 0.6, 0, 0.07, Parchment, "cup:floor");
            FlatDisc(FurnishLayer.Floor, 1.20, 29.40, 0.13, 0.013, C(0.20, 0.12, 0.07), "spill", 8, 0.7, 0.3);
        }

        // east lectern desk: the open tome on the slope, a lamp, a pile of books, tea
        {
            const string t = "desk:east";
            Box(17.5, 29.5, 18.8, 30.9, 0, 1.05, DarkOak, t);
            for (int k = 0; k < 2; k++)
            {
                double y0 = 29.58 + k * 0.62;
                Box(17.5, y0, 17.53, y0 + 0.52, 0.12, 0.95, Walnut, t);
                Box(17.47, y0 + 0.22, 17.5, y0 + 0.29, 0.5, 0.55, Brass, t);
            }
            Box(17.48, 29.48, 18.82, 30.92, 1.05, 1.12, WarmOak, t);
            Wedge(17.58, 29.6, 18.35, 30.75, 1.12, 1.14, 1.34, Oak, t);
            Wedge(17.70, 29.78, 18.22, 30.45, 1.12, 1.165, 1.30, Parchment, t);
            Wedge(17.70, 30.08, 18.22, 30.13, 1.12, 1.17, 1.305, Soot.Scaled(1.5f), t);
            DeskLamp(18.60, 30.70, 1.12, "lamp:east");
            for (int k = 0; k < 4; k++)
                Turned(18.60, 29.82, 0.26 - 0.02 * k, 0.19, 0.2 * k, 1.12 + 0.04 * k, 1.16 + 0.04 * k, BookPalette[(k + 2) % BookPalette.Length], t);
            Cup(18.58, 30.22, 1.12, "cup:east");
        }
    }

    // ---------------------------------------------------------------- bookcases

    private void Bookcases()
    {
        var specs = new (string Name, double[] Tops, int Seed, double Sec)[]
        {
            ("W1", new[] { 3.0, 2.55, 3.0, 2.2 }, 101, 1.55),
            ("W2", new[] { 2.9, 2.4, 2.9 }, 102, 1.85),
            ("E1", new[] { 3.0, 3.0, 2.5, 2.85 }, 103, 1.55),
            ("E2", new[] { 2.3, 2.7 }, 104, 1.45),
        };
        foreach (var sp in specs)
        {
            var o = layout.Obstacles.First(x => x.Name == "LibraryShelf" + sp.Name);
            double minX = o.Ring.Min(p => p.x), maxX = o.Ring.Max(p => p.x), minY = o.Ring.Min(p => p.y), maxY = o.Ring.Max(p => p.y);
            bool alongY = maxY - minY >= maxX - minX;
            var r = alongY ? AbsY : AbsX;
            double u0 = alongY ? minY : minX, u1 = alongY ? maxY : maxX, vLo = alongY ? minX : minY, vHi = alongY ? maxX : maxY;
            Case(r, "case:" + sp.Name, u0, u1, vLo, vHi, sp.Tops, true, true, sp.Seed, sp.Sec);
        }
        Ladder(AbsY, 26.1, 3.8, +1, 3.0, "ladder:W1");
        Ladder(AbsY, 34.2, 3.8, +1, 2.9, "ladder:W2");
        Ladder(AbsY, 25.4, 15.7, -1, 3.0, "ladder:E1");

        // low bookcases against the west wall, under the gallery and below the windows
        Case(West, "case:west-south", 0.6, 8.8, 0, 0.29, new[] { 2.9, 2.5, 2.9, 2.5, 2.9 }, false, true, 111, 1.65);
        Case(West, "case:west-north", 12.0, 19.4, 0, 0.29, new[] { 2.9, 2.6, 2.9 }, false, true, 112, 1.85);
        // tall bookcase in the far east corner of the north wall
        Case(North, "case:north-east", 18.0, 19.3, 0, 0.29, new[] { 3.4 }, false, true, 113, 1.3);
        // east wall, south of the door
        Case(East, "case:east", 0.6, 11.2, 0, 0.29, new[] { 3.0, 2.6, 3.0, 2.6, 3.0, 2.6 }, false, true, 114, 1.75);

        // things on top of the cases
        Bust(3.35, 25.2, 3.0, 0.0, "bust:W1");
        Bust(16.9, 36.85, 2.7, Math.PI, "bust:E2");
        Box(16.2, 36.5, 16.6, 36.75, 2.7, 2.78, BookPalette[1], "stack:E2");
        Box(16.25, 36.52, 16.58, 36.72, 2.78, 2.85, BookPalette[3], "stack:E2");
    }

    private void Case(Run r, string tag, double u0, double u1, double vLo, double vHi, double[] tops, bool faceLo, bool faceHi, int seed, double secLen, double zBase = 0)
    {
        var rnd = new Random(seed);
        int n = Math.Max(1, (int)Math.Round((u1 - u0) / secLen));
        double sl = (u1 - u0) / n, vm = (vLo + vHi) / 2;
        double plinth = zBase + 0.16;
        bool both = faceLo && faceHi;
        RBox(r, u0, u1, vLo, vHi, zBase, plinth, DarkOak, tag);
        for (int k = 0; k < n; k++)
        {
            double ua = u0 + k * sl, ub = ua + sl, top = tops[k % tops.Length];
            if (both) RBox(r, ua, ub, vm - 0.03, vm + 0.03, plinth, top - 0.09, Walnut, tag);
            else if (faceHi) RBox(r, ua, ub, vLo, vLo + 0.03, plinth, top - 0.09, Walnut, tag);
            else RBox(r, ua, ub, vHi - 0.03, vHi, plinth, top - 0.09, Walnut, tag);
            RBox(r, ua, ub, vLo, vHi, top - 0.09, top, DarkOak, tag);
            if (faceLo) Shelves(r, tag, ua, ub, vLo, +1, (both ? vm - 0.03 : vHi - 0.03) - vLo, plinth, top - 0.09, rnd, k);
            if (faceHi) Shelves(r, tag, ua, ub, vHi, -1, vHi - (both ? vm + 0.03 : vLo + 0.03), plinth, top - 0.09, rnd, k);
        }
        for (int k = 0; k <= n; k++)
        {
            double ta = k > 0 ? tops[(k - 1) % tops.Length] : 0, tb = k < n ? tops[k % tops.Length] : 0;
            double a = Math.Clamp(u0 + k * sl - 0.025, u0, u1 - 0.05);
            RBox(r, a, a + 0.05, vLo, vHi, plinth, Math.Max(ta, tb), DarkOak, tag);
        }
    }

    private void Shelves(Run r, string tag, double ua, double ub, double faceV, int dir, double depth, double zBase, double zTop, Random rnd, int section)
    {
        double h = zTop - zBase;
        int nT = Math.Max(2, (int)Math.Round(h / 0.42));
        double pitch = h / nT;
        bool sparse = section % 5 == 3; // one bay in five is half empty: gaps in the rows
        double v0 = dir > 0 ? faceV : faceV - depth, v1 = dir > 0 ? faceV + depth : faceV;
        for (int t = 0; t < nT; t++)
        {
            double z = zBase + t * pitch;
            RBox(r, ua + 0.025, ub - 0.025, v0, v1, z, z + 0.028, Oak, tag);
            double zb = z + 0.028;
            if (sparse && t % 3 != 0) continue;
            double u = ua + 0.04 + rnd.NextDouble() * 0.05;
            while (u < ub - 0.08)
            {
                double roll = rnd.NextDouble();
                if (roll < 0.07) { u += 0.08 + rnd.NextDouble() * 0.28; continue; }
                double w = 0.03 + 0.055 * rnd.NextDouble();
                if (u + w > ub - 0.04) break;
                double bh = Math.Min(pitch - 0.06, pitch * (0.55 + 0.33 * rnd.NextDouble()));
                double d = depth * (0.72 + 0.22 * rnd.NextDouble());
                double bv0 = dir > 0 ? faceV + 0.02 : faceV - 0.02 - d;
                var col = BookColour(rnd);
                if (roll > 0.95 && u + w + 0.12 < ub - 0.04)
                    s.Beam(FurnishLayer.Solid, r.P3(u + w / 2, bv0 + d / 2, zb), r.P3(u + w / 2 + 0.10, bv0 + d / 2, zb + bh), w / 2, col, tag);
                else
                    RBox(r, u, u + w, bv0, bv0 + d, zb, zb + bh, col, tag);
                u += w + 0.003;
            }
        }
    }

    private void Ladder(Run r, double u, double faceV, int dir, double height, string tag)
    {
        double baseO = faceV + dir * 0.235, topO = faceV + dir * 0.03;
        foreach (double du in new[] { -0.22, 0.22 })
            s.Beam(FurnishLayer.Solid, r.P3(u + du, baseO, 0.02), r.P3(u + du, topO, height - 0.2), 0.03, WarmOak, tag);
        for (int i = 1; i <= 8; i++)
        {
            double t = i / 9.0, o = baseO + (topO - baseO) * t, z = 0.02 + (height - 0.22) * t;
            s.Beam(FurnishLayer.Solid, r.P3(u - 0.22, o, z), r.P3(u + 0.22, o, z), 0.016, WarmOak, tag);
        }
    }

    // ---------------------------------------------------------------- small traces of what happened here

    private void BookPile(double cx, double cy, int count, int seed, string tag)
    {
        var rnd = new Random(seed);
        for (int k = 0; k < count; k++)
        {
            double yaw = rnd.NextDouble() * Math.PI;
            double dx = (rnd.NextDouble() - 0.5) * 0.04, dy = (rnd.NextDouble() - 0.5) * 0.04;
            Turned(cx + dx, cy + dy, 0.22, 0.15, yaw, k * 0.045, (k + 1) * 0.045 - 0.002, BookColour(rnd), tag);
        }
    }

    private void Web(Vector3d apex, Vector3d a, Vector3d b, double len)
    {
        var rim = C(0.82, 0.84, 0.88, 0.10);
        var core = C(0.82, 0.84, 0.88, 0.45);
        var da = a.Normalized * len; var db = b.Normalized * len;
        const int rays = 5;
        for (int i = 0; i < rays; i++)
        {
            double t0 = i / (double)rays, t1 = (i + 1) / (double)rays;
            var p0 = apex + (da * (1 - t0) + db * t0) * (1 + 0.15 * Math.Sin(t0 * 9));
            var p1 = apex + (da * (1 - t1) + db * t1) * (1 + 0.15 * Math.Sin(t1 * 9));
            var normal = (p0 - apex).Cross(p1 - apex);
            if (normal.Length < 1e-9) continue;
            s.Tri(FurnishLayer.Glass, apex, p0, p1, normal, core, rim, rim, "web");
            s.Tri(FurnishLayer.Glass, apex, p1, p0, -normal, core, rim, rim, "web");
        }
    }

    private void Traces()
    {
        // toppled book piles, each lying within the reach of the thing it fell from
        BookPile(3.92, 24.3, 4, 1, "pile:W1");
        BookPile(3.92, 28.4, 2, 2, "pile:W1");
        BookPile(15.58, 26.5, 5, 3, "pile:E1");
        BookPile(15.58, 23.4, 3, 4, "pile:E1");
        BookPile(7.7, 39.85, 3, 5, "pile:north");
        BookPile(18.2, 39.85, 2, 6, "pile:north");
        // fallen from the shelf of the west case
        BookPile(0.14, 29.3, 3, 7, "pile:west");
        // one pile at the foot of a pillar vanishes with it
        var pillarNe = layout.Obstacles.First(o => o.Name == "LibraryPillarNE");
        s.Bind(pillarNe.Id);
        BookPile(14.1 + 0.60 + 0.12, 36.6, 4, 8, "pile:pillar");
        s.Bind(-1);

        // loose pages: flat, the Godot side lifts them when somebody dodges past
        var rnd = new Random(2024);
        for (int k = 0; k < 18; k++)
        {
            double x = 4.4 + rnd.NextDouble() * 10.8, y = 22.0 + rnd.NextDouble() * 13.5, yaw = rnd.NextDouble() * Math.PI * 2;
            if (InsideLibraryObstacle(x, y)) continue;
            var col = Parchment.Scaled((float)(0.82 + 0.25 * rnd.NextDouble()));
            f.Pages.Add(new FurnishFeatures.Page(new Vector2d(x, y), yaw, 0.21, 0.30, col));
            s.Prism(FurnishLayer.Page, Ring.Turned(x, y, 0.21, 0.30, yaw), 0.0, 0.017, col, "page");
        }

        // trail of wax drops from the south door towards the lurker's hiding place
        var p0 = new Vector2d(9.6, 20.45); var p1 = new Vector2d(9.0, 23.8); var p2 = new Vector2d(4.9, 23.2); var p3 = new Vector2d(5.6, 25.4);
        for (int k = 0; k < 26; k++)
        {
            double t = (k + 0.5) / 26.0, m = 1 - t;
            var p = p0 * (m * m * m) + p1 * (3 * m * m * t) + p2 * (3 * m * t * t) + p3 * (t * t * t);
            double side = (rnd.NextDouble() - 0.5) * 0.18;
            double rad = 0.025 + 0.03 * rnd.NextDouble();
            FlatDisc(FurnishLayer.Floor, p.x + side, p.y + (rnd.NextDouble() - 0.5) * 0.12, rad, 0.014, C(0.93, 0.88, 0.72), "wax", 6, 0.85, rnd.NextDouble());
            if (k % 5 == 4) FlatDisc(FurnishLayer.Floor, p.x + side + 0.09, p.y + 0.06, rad * 0.45, 0.014, C(0.93, 0.88, 0.72), "wax", 5);
        }
        FlatDisc(FurnishLayer.Floor, 5.55, 25.55, 0.11, 0.014, C(0.90, 0.85, 0.68), "wax", 8, 0.8, 0.2);

        // cobwebs high up, where nobody sweeps
        Web(new(0.05, 39.95, 5.0), new(1, 0, -0.55), new(0, -1, -0.55), 1.0);
        Web(new(19.45, 39.95, 5.0), new(-1, 0, -0.5), new(0, -1, -0.6), 0.9);
        Web(new(19.4, 28.5, 4.78), new(-1, 0, -0.4), new(0, 1, -0.7), 0.8);
        Web(new(0.1, 33.0, 4.78), new(1, 0, -0.4), new(0, -1, -0.7), 0.8);
        Web(new(19.4, 24.0, 4.78), new(-1, 0, -0.5), new(0, -1, -0.5), 0.7);
        Web(new(0.1, 24.0, 4.78), new(1, 0, -0.5), new(0, 1, -0.6), 0.7);
    }

    // ---------------------------------------------------------------- light

    private void Light()
    {
        // wall sconce between the mirror and the east niche
        RBox(North, 14.78, 14.92, 0, 0.12, 1.95, 2.03, Brass, "sconce");
        RBox(North, 14.80, 14.90, 0.0, 0.12, 2.03, 2.14, Brass, "sconce");
        RBox(North, 14.81, 14.89, 0.02, 0.10, 2.14, 2.34, Lamp, "sconce", FurnishLayer.Glow);
        RBox(North, 14.79, 14.91, 0.0, 0.12, 2.34, 2.38, Brass, "sconce");

        f.Lamps.Add(new FurnishFeatures.Lamp(23, new Vector3d(1.75, 30.82, 1.75), 3.6, 0.9, "desk-west"));
        f.Lamps.Add(new FurnishFeatures.Lamp(24, new Vector3d(18.60, 30.70, 1.67), 3.6, 0.9, "desk-east"));
        f.Lamps.Add(new FurnishFeatures.Lamp(29, North.P3(14.85, 0.2, 2.25), 3.8, 0.95, "sconce"));
        f.Lamps.Add(new FurnishFeatures.Lamp(-1, f.FireLight, 4.4, 1.5, "fire"));
        f.MoonSource = new Vector3d(9.8, 39.2, 4.0);
        f.DustVolumes.Add((6.0, 13.8, 27.0, 39.3, 0.3, 4.4));
    }
}
