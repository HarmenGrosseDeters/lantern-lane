using Godot;
using g3;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The choir with depth around it: the fighting floor stays flat and keeps the outline of the rules, but its walls open. North are
/// steps to an apse with the altar and the windows, east an aisle that lies lower with a stair to a gallery, west and at the corners the
/// night, and in front of the camera dark piers and chains. Nothing here can be touched and nothing throws a shadow.
/// </summary>
public sealed partial class ChoirPlace
{
    private const double ApseFloor = 0.54, ApseWall = 17.8, AisleFloor = -1.5;
    private static readonly Color Pale = new(0.62f, 0.60f, 0.62f), Dusk = new(0.42f, 0.43f, 0.50f), Iron = new(0.13f, 0.13f, 0.15f), Wood = new(0.40f, 0.26f, 0.16f), Gold = new(0.85f, 0.62f, 0.26f), Wax = new(0.93f, 0.86f, 0.68f);
    private readonly List<(OmniLight3D Light, float Energy, float Pace)> flames = new();
    private int mark = 20000;

    private void BuildDepth()
    {
        MeshBin near = new(), far = new(), light = new();
        Apse(near, light);
        if (sim.Loft == null) Aisle(far, light);
        Night(near);
        SouthRail(near);
        SmallThings(near, light);
        Put(near, stone);
        Put(far, stone);
        Put(light, glow);
        Foreground();
        Distance();
        Haze();
    }

    private static StoneMason.Cut Carved(double area = 0.05, double bevel = 0.03, double relief = 0.012, Func<Vector3d, Vector3d>? place = null) =>
        new() { Bevel = bevel, Relief = relief, Grain = 0.38, MaxArea = area, Tilt = 0, AllSides = true, Place = place };

    private static GeneralPolygon2d Arch(double a, double b, double foot, double spring)
    {
        double w = b - a;
        var p = new List<Vector2d> { new(a, foot), new(b, foot) };
        for (int i = 0; i <= 7; i++) p.Add(new(a + w * Math.Cos(Math.PI / 3 * i / 7), spring + w * 0.85 * Math.Sin(Math.PI / 3 * i / 7)));
        for (int i = 6; i >= 0; i--) p.Add(new(b - w * Math.Cos(Math.PI / 3 * i / 7), spring + w * 0.85 * Math.Sin(Math.PI / 3 * i / 7)));
        return Poly(p.ToArray());
    }

    /// <summary>A wall from a to b seen from the side <paramref name="towards"/>, in courses of stone, with openings given along the wall and upwards.</summary>
    private void Masonry(MeshBin bin, Vector2d a, Vector2d b, Vector2d towards, double z0, double z1, Color colour, double thick, IEnumerable<GeneralPolygon2d>? open = null, double area = 0.07)
    {
        var holes = open?.ToList() ?? new();
        var d = (b - a).Normalized;
        double len = (b - a).Length;
        int layers = Math.Max(1, (int)Math.Round((z1 - z0) / 0.55));
        Vector3d Place(Vector3d p) => new(a.x + d.x * p.x + towards.x * p.z, a.y + d.y * p.x + towards.y * p.z, p.y);
        for (int k = 0; k < layers; k++)
        {
            double low = z0 + (z1 - z0) * k / layers, high = z0 + (z1 - z0) * (k + 1) / layers;
            for (double s = k % 2 == 0 ? 0 : -0.55; s < len;)
            {
                double w = 0.9 + rng.NextDouble() * 0.6, from = Math.Max(0, s), to = Math.Min(len, s + w);
                s += w;
                if (to - from < 0.1) continue;
                foreach (var part in holes.Count == 0 ? new List<GeneralPolygon2d> { Rect(from, low, to, high) } : Minus(new[] { Rect(from, low, to, high) }, holes))
                    foreach (var q in Offset(part, -0.009))
                        if (q.Area > 0.01) StoneMason.Block(bin, q, -thick, 0.02 * (rng.NextDouble() - 0.5), Vary(colour, 0.13), Carved(area, 0.035, 0.022, Place), mark++);
            }
        }
        // a band of carved stone around each opening
        foreach (var h in holes)
            foreach (var f in Minus(Offset(h, 0.13), new[] { h }))
                StoneMason.Block(bin, f, -thick, 0.08, Vary(new Color(colour.R * 1.12f, colour.G * 1.08f, colour.B * 1.02f), 0.05), Carved(0.05, 0.03, 0.006, Place), mark++);
    }

    /// <summary>A round pier with foot and head.</summary>
    private void Pier(MeshBin bin, Vector2d at, double r, double z0, double z1, Color colour)
    {
        StoneMason.Block(bin, Disc(at, r * 1.45, 8, 0.39), z0, z0 + 0.35, colour, Carved(0.06, 0.06), mark++);
        for (double z = z0 + 0.35; z < z1 - 0.3; z += 0.9)
            StoneMason.Block(bin, Disc(at, r, 12), z, Math.Min(z + 0.9, z1 - 0.3) - 0.012, Vary(colour, 0.07), Carved(0.07, 0.02), mark++);
        StoneMason.Block(bin, Disc(at, r * 1.35, 8, 0.39), z1 - 0.3, z1, colour, Carved(0.06, 0.08), mark++);
    }

    /// <summary>Little pillars with a rail on top.</summary>
    private void Balustrade(MeshBin bin, Vector2d a, Vector2d b, double z, double high, Color colour)
    {
        var d = (b - a).Normalized;
        double len = (b - a).Length;
        var n = new Vector2d(-d.y, d.x) * 0.13;
        int count = Math.Max(2, (int)(len / 0.42));
        for (int i = 0; i < count; i++)
        {
            var at = a + d * (len * (i + 0.5) / count);
            StoneMason.Block(bin, Disc(at, 0.075, 6), z + 0.10, z + high - 0.12, Vary(colour, 0.10), Carved(0.08, 0.015), mark++);
        }
        StoneMason.Block(bin, Poly(a - n, b - n, b + n, a + n), z, z + 0.12, colour, Carved(0.08), mark++);
        StoneMason.Block(bin, Poly(a - n * 1.2, b - n * 1.2, b + n * 1.2, a + n * 1.2), z + high - 0.13, z + high, Vary(colour, 0.05), Carved(0.06, 0.035), mark++);
    }

    private void Candle(MeshBin bin, MeshBin light, Vector2d at, double z, double high)
    {
        StoneMason.Block(bin, Disc(at, 0.045, 7), z, z + high, Vary(Wax, 0.06), Carved(1, 0.012, 0), mark++);
        // the flame: a small double cone
        Vector3d low = new(at.x, at.y, z + high + 0.02), top = new(at.x, at.y, z + high + 0.19);
        for (int i = 0; i < 6; i++)
        {
            Vector3d P(int k) => new(at.x + 0.032 * Math.Cos(k * Math.PI / 3), at.y + 0.032 * Math.Sin(k * Math.PI / 3), z + high + 0.07);
            var o = P(i) - low;
            light.Tri(P(i), P(i + 1), top, new(o.x, o.y, 0), new Color(1f, 0.72f, 0.30f), new Color(1f, 0.72f, 0.30f), new Color(1f, 0.36f, 0.08f));
            light.Tri(P(i), P(i + 1), low, new(o.x, o.y, 0), new Color(1f, 0.9f, 0.6f));
        }
    }

    /// <summary>Weak and short, so that no candle fills a shadow in the fighting area.</summary>
    private void Flame(Vector3d at, float energy, float range)
    {
        var l = new OmniLight3D { Position = MeshBin.ToGodot(at), LightColor = new Color(1f, 0.62f, 0.28f), LightEnergy = energy, OmniRange = range, OmniAttenuation = 1.3f, ShadowEnabled = false };
        AddChild(l);
        flames.Add((l, energy, 1 + 0.37f * flames.Count));
    }

    private void Flicker()
    {
        double t = Time.GetTicksMsec() / 1000.0;
        foreach (var (l, e, pace) in flames) l.LightEnergy = e * (float)(1 + 0.10 * StoneMason.Noise(t * 5 * pace, pace * 9, 0) + 0.06 * StoneMason.Noise(t * 13, pace, 3));
    }

    private void Apse(MeshBin bin, MeshBin light)
    {
        // steps along the whole north side, a rail with a gap in the middle, and a chain across the gap
        for (int i = 0; i < 3; i++)
            for (double x = 2.0; x < 15.9; x += 1.55)
                StoneMason.Block(bin, Rect(x + 0.008, north + 0.05 + 0.34 * i, Math.Min(x + 1.55, 16) - 0.008, north + 0.05 + 0.34 * (i + 1) + (i == 2 ? 0 : 0.03)), -0.1, ApseFloor * (i + 1) / 3, Vary(Pale, 0.10), Carved(0.05), mark++);
        for (double y = north + 1.08; y < ApseWall; y += 0.95)
            for (double x = 1.6 + (int)(y * 1.05) % 2 * 0.4; x < 16.4; x += 1.1)
                StoneMason.Block(bin, Rect(x + 0.01, y + 0.01, x + 1.09, y + 0.94), ApseFloor - 0.2, ApseFloor, Vary((int)(x + y) % 2 == 0 ? new Color(0.50f, 0.42f, 0.38f) : new Color(0.34f, 0.34f, 0.40f), 0.10), Carved(0.09, 0.02, 0.006), mark++);
        Balustrade(bin, new(2.5, north + 0.16), new(6.9, north + 0.16), 0, 0.62, Pale);
        Balustrade(bin, new(11.1, north + 0.16), new(15.5, north + 0.16), 0, 0.62, Pale);
        foreach (double x in new[] { 6.95, 11.05 }) StoneMason.Block(bin, Disc(new(x, north + 0.16), 0.19, 8, 0.39), 0, 0.86, Pale, Carved(0.04, 0.05), mark++);
        Chain(bin, new(7.0, north + 0.16, 0.74), new(11.0, north + 0.16, 0.74), 0.32, Iron);

        // the wall with the windows, and walls that lead towards it
        var open = windows.Select(w => Arch(w.Item1, w.Item2, ApseFloor + 0.95, w.Item2 - w.Item1 > 2 ? 3.35 : 2.9)).ToList();
        Masonry(bin, new(0.6, ApseWall), new(17.4, ApseWall), new(0, -1), ApseFloor - 0.1, 6.4, Pale, 0.5, open.Select(o => new GeneralPolygon2d(new Polygon2d(o.Outer.Vertices.Select(v => v - new Vector2d(0.6, 0)).ToArray()))));
        Masonry(bin, new(1.7, ApseWall), new(1.7, north + 0.7), new(1, 0), ApseFloor - 0.1, 6.4, Pale, 0.5, new[] { Arch(1.3, 2.9, ApseFloor + 0.9, 2.5) });
        Masonry(bin, new(16.3, north + 0.7), new(16.3, ApseWall), new(-1, 0), ApseFloor - 0.1, 6.4, Pale, 0.5, new[] { Arch(1.3, 2.9, ApseFloor + 0.9, 2.5) });
        foreach (double x in new[] { 2.1, 7.25, 10.75, 15.9 }) Pier(bin, new(x, ApseWall - 0.3), 0.20, ApseFloor, 6.4, Pale);

        // altar with a cloth, a cross and candles
        StoneMason.Block(bin, Rect(7.0, 15.2, 11.0, 17.2), ApseFloor, ApseFloor + 0.18, Pale, Carved(0.06, 0.04), mark++);
        StoneMason.Block(bin, Rect(7.8, 16.0, 10.2, 16.8), ApseFloor + 0.18, ApseFloor + 1.05, Vary(Pale, 0.04), Carved(0.04, 0.05), mark++);
        StoneMason.Block(bin, Rect(8.2, 15.93, 9.8, 16.82), ApseFloor + 0.45, ApseFloor + 1.10, new Color(0.45f, 0.06f, 0.08f), Carved(0.03, 0.02, 0.012), mark++);
        for (int i = 0; i < 7; i++) if (i != 3) Candle(bin, light, new(7.98 + i * 0.34, 16.45 + 0.09 * (i % 2)), ApseFloor + 1.08, 0.16 + 0.09 * ((i * 5) % 4));
        double cz = ApseFloor + 1.10;
        StoneMason.Block(bin, Rect(8.96, 16.35, 9.04, 16.43), cz, cz + 0.72, Gold, Carved(1, 0.01, 0), mark++);
        StoneMason.Block(bin, Rect(8.80, 16.35, 9.20, 16.43), cz + 0.42, cz + 0.50, Gold, Carved(1, 0.01, 0), mark++);
        Flame(new(9, 15.7, 2.4), 3.2f, 4.8f);
        // tall candle stands on the steps' ends, and clusters on the floor of the apse
        foreach (double x in new[] { 3.3, 5.3, 12.7, 14.7 })
        {
            StoneMason.Block(bin, Disc(new(x, 15.0), 0.20, 8), ApseFloor, ApseFloor + 0.06, Iron, Carved(1, 0.02, 0), mark++);
            StoneMason.Block(bin, Disc(new(x, 15.0), 0.028, 6), ApseFloor, ApseFloor + 1.25, Iron, Carved(1, 0.008, 0), mark++);
            for (int i = 0; i < 3; i++) Candle(bin, light, new(x + 0.16 * (i - 1), 15.0), ApseFloor + 1.22, 0.20 + (i == 1 ? 0.10 : 0));
        }
        Flame(new(4.3, 15.2, 2.3), 2.2f, 3.8f);
        Flame(new(13.7, 15.2, 2.3), 2.2f, 3.8f);
    }

    /// <summary>For the small rooms: a tie beam before the far wall and braces that carry it, so that the picture ends in timber.</summary>
    private void RoofBeams(MeshBin bin)
    {
        double y = north - 0.35, z = 4.35;
        StoneMason.Block(bin, Rect(-0.3, y - 0.16, east + 0.3, y + 0.16), z, z + 0.34, Vary(Wood, 0.05), Carved(0.08, 0.04, 0.012), mark++);
        foreach (double x in new[] { 1.6, east - 1.6 })
        {
            int inward = x < east / 2 ? 1 : -1;
            StoneMason.Block(bin, Rect(x - 0.13, y - 0.12, x + 0.13, y + 0.36), 2.9, z, Vary(Wood, 0.08), Carved(0.08, 0.03, 0.01), mark++);
            StoneMason.Block(bin, Poly(new(x, 3.15), new(x + inward * 1.1, z), new(x + inward * 0.82, z), new(x, 3.5)), -0.08, 0.08, Vary(Wood, 0.08), Carved(0.08, 0.02, 0.01, p => new Vector3d(p.x, y - p.z, p.y)), mark++);
            StoneMason.Block(bin, Rect(x - 0.2, y - 0.2, x + 0.2, y + 0.4), 2.68, 2.92, Pale, Carved(0.05, 0.06), mark++);
        }
    }

    /// <summary>Links between two points, hanging through by <paramref name="slack"/>.</summary>
    private void Chain(MeshBin bin, Vector3d a, Vector3d b, double slack, Color colour)
    {
        double len = (b - a).Length;
        int n = Math.Max(3, (int)(len / 0.13));
        Vector3d At(double t) => a + (b - a) * t - new Vector3d(0, 0, slack * 4 * t * (1 - t));
        for (int i = 0; i < n; i++)
        {
            Vector3d p = At((i + 0.02) / n), q = At((i + 0.98) / n), d = (q - p).Normalized;
            var u = Math.Abs(d.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1);
            var s = d.Cross(u).Normalized;
            if (i % 2 == 0) s = d.Cross(s).Normalized;
            // an open link: two bars and two short ends
            var w = s * 0.045;
            Bar(bin, p + w, q + w, 0.013, colour);
            Bar(bin, p - w, q - w, 0.013, colour);
            Bar(bin, p - w, p + w, 0.013, colour);
            Bar(bin, q - w, q + w, 0.013, colour);
        }
    }

    private static void Bar(MeshBin bin, Vector3d a, Vector3d b, double r, Color colour)
    {
        var d = (b - a).Normalized;
        var u = d.Cross(Math.Abs(d.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1)).Normalized;
        var v = d.Cross(u);
        for (int i = 0; i < 4; i++)
        {
            Vector3d o = (u * Math.Cos(i * Math.PI / 2) + v * Math.Sin(i * Math.PI / 2)) * r, p = (u * Math.Cos((i + 1) * Math.PI / 2) + v * Math.Sin((i + 1) * Math.PI / 2)) * r;
            bin.Tri(a + o, a + p, b + p, o + p, colour);
            bin.Tri(a + o, b + p, b + o, o + p, colour);
        }
    }

    /// <summary>East: three arches, behind them a lower aisle with a stair up to a gallery.</summary>
    private void Aisle(MeshBin bin, MeshBin light)
    {
        var arches = new[] { Arch(0.55, 2.45, 0.5, 2.0), Arch(3.15, 5.05, 0.5, 2.0), Arch(5.75, 7.65, 0.5, 2.0) };
        Masonry(bin, new(east + 0.02, 2.4), new(east + 0.02, 10.6), new(-1, 0), 0, 6.4, Pale, 0.6, arches);
        for (double y = 0; y < 16; y += 1.3)
            for (double x = east + 0.6; x < 25; x += 1.3)
                StoneMason.Block(bin, Rect(x + 0.01, y + 0.01, x + 1.29, y + 1.29), AisleFloor - 0.2, AisleFloor, Vary(Dusk, 0.13), Carved(0.2, 0.03, 0.01), mark++);
        // the far wall with niches
        Masonry(bin, new(25, 0), new(25, 16), new(-1, 0), AisleFloor, 6.2, Dusk, 0.5, Enumerable.Range(0, 5).Select(i => Arch(1.0 + 3 * i, 2.3 + 3 * i, 3.4, 4.6)), 0.16);
        // the stair climbs northwards along it
        for (int i = 0; i < 17; i++)
        {
            double y = 2.2 + 0.46 * i, z = AisleFloor + 0.27 * (i + 1);
            StoneMason.Block(bin, Rect(22.9, y, 24.7, y + 0.48), AisleFloor, z, Vary(Dusk, 0.10), Carved(0.12, 0.03, 0.01), mark++);
            if (i % 2 == 0) StoneMason.Block(bin, Disc(new(23.0, y + 0.2), 0.06, 6), z, z + 0.75, Dusk, Carved(1, 0.01, 0), mark++);
        }
        Bar(bin, new(23.0, 2.4, AisleFloor + 1.05), new(23.0, 9.8, AisleFloor + 5.35), 0.07, Dusk);
        double top = AisleFloor + 0.27 * 17;
        StoneMason.Block(bin, Rect(22.0, 10.02, 24.8, 16), top - 0.3, top, Dusk, Carved(0.2, 0.05), mark++);
        Balustrade(bin, new(22.1, 10.1), new(22.1, 15.9), top, 0.8, Dusk);
        foreach (double y in new[] { 10.4, 13.6 }) Pier(bin, new(22.2, y), 0.26, AisleFloor, top - 0.3, Dusk);
        foreach (double y in new[] { 1.0, 5.2, 9.4 })
        {
            Pier(bin, new(20.9, y), 0.30, AisleFloor, 5.5, Dusk);
            Candle(bin, light, new(20.45, y + 0.1), AisleFloor, 0.35);
            Candle(bin, light, new(20.38, y - 0.12), AisleFloor, 0.22);
        }
        foreach (double y in new[] { 1.65, 4.65, 7.65, 10.65 }) Candle(bin, light, new(24.75, y), 3.4, 0.3);
        Flame(new(23.6, 4.8, 2.2), 2.2f, 5.0f);
        Flame(new(22.6, 10.5, 1.2), 2.0f, 4.6f);
    }

    /// <summary>West and the northern corners: high arches with a rail, and nothing behind them but the valley.</summary>
    private void Night(MeshBin bin)
    {
        Masonry(bin, new(-0.02, 10.6), new(-0.02, 2.4), new(1, 0), 0, 6.4, Pale, 0.6, new[] { Arch(0.4, 2.7, 0.08, 1.9), Arch(3.2, 5.0, 0.8, 2.1), Arch(5.5, 7.8, 0.08, 1.9) });
        Balustrade(bin, new(-0.3, 10.2), new(-0.3, 7.9), 0.08, 0.72, Pale);
        Balustrade(bin, new(-0.3, 5.1), new(-0.3, 2.8), 0.08, 0.72, Pale);
        double r = Math.Sqrt(0.5);
        Masonry(bin, new(2.42, 13.02), new(-0.02, 10.58), new(r, -r), 0, 6.4, Pale, 0.6, new[] { Arch(0.45, 3.0, 0.08, 2.6) });
        Balustrade(bin, new Vector2d(2.0, 12.6) + new Vector2d(-r, r) * 0.35, new Vector2d(0.4, 11.0) + new Vector2d(-r, r) * 0.35, 0.08, 0.72, Pale);
        Masonry(bin, new(18.02, 10.58), new(15.58, 13.02), new(-r, -r), 0, 6.4, Pale, 0.6, new[] { Arch(0.45, 3.0, 0.08, 2.6) });
        Balustrade(bin, new Vector2d(17.6, 11.0) + new Vector2d(r, r) * 0.35, new Vector2d(16.0, 12.6) + new Vector2d(r, r) * 0.35, 0.08, 0.72, Pale);
        // roofs and buttresses of the church, below and outside
        foreach (double y in new[] { 1.0, 6.6, 12.2 }) StoneMason.Block(bin, Rect(-2.4, y - 0.4, -1.5, y + 0.4), -9, 1.6, Vary(Dusk, 0.05), Carved(0.4, 0.1, 0.03), mark++);
        for (int i = 0; i < 12; i++)
            for (int k = 0; k < 9; k++)
            {
                double x = -2.6 - 0.62 * k, z = -2.6 - 0.42 * k, y = i * 1.35 + (k % 2) * 0.6 - 1;
                Vector3d a = new(x, y, z), b = new(x, y + 1.3, z), c = new(x - 0.7, y + 1.3, z - 0.44), d = new(x - 0.7, y, z - 0.44);
                var tile = Vary(new Color(0.24f, 0.27f, 0.36f), 0.25);
                bin.Tri(a, b, c, new(-0.5, 0, 1), tile);
                bin.Tri(a, c, d, new(-0.5, 0, 1), tile);
            }
    }

    /// <summary>The south side is only a low rail, so that nothing stands between the camera and the fight.</summary>
    private void SouthRail(MeshBin bin)
    {
        Vector2d[] line = { new(0, 2.4), new(2.4, 0), new(15.6, 0), new(18, 2.4) };
        for (int i = 0; i < 3; i++)
        {
            Vector2d d = (line[i + 1] - line[i]).Normalized, n = new Vector2d(d.y, -d.x) * 0.3;
            Balustrade(bin, line[i] + n, line[i + 1] + n, -0.02, 0.5, Dusk);
        }
    }

    private Node3D? before;
    private ShaderMaterial? dissolves;
    private const double Nearness = 4.5;

    /// <summary>
    /// Two dark piers with the start of an arch, and chains with lamps that have gone out, close to the camera. They follow it most of
    /// the way, so that they always frame the picture, and drift past a little when it moves. Origin: the spot below the middle of the picture.
    /// </summary>
    private void Foreground()
    {
        var bin = new MeshBin();
        var dark = new Color(0.17f, 0.18f, 0.24f);
        foreach (int side in new[] { -1, 1 })
        {
            Pier(bin, new(side * 3.25, 0), 0.30, 0, 4.4, dark);
            for (int k = 0; k < 9; k++)
            {
                Vector2d P(double t, double r) => new(side * (3.25 + r) * Math.Cos(t), 4.4 + (2.1 + r) * Math.Sin(t));
                double t0 = k * 0.13, t1 = t0 + 0.125;
                StoneMason.Block(bin, Poly(P(t0, -0.2), P(t1, -0.2), P(t1, 0.2), P(t0, 0.2)), -0.25, 0.25, Vary(dark, 0.10), Carved(0.1, 0.03, 0.01, p => new Vector3d(p.x, -p.z, p.y)), mark++);
            }
        }
        foreach (var (x, y, low) in new[] { (-2.05, 0.3, 4.25), (-1.72, 0.9, 4.55), (2.2, 0.6, 4.45) })
        {
            Chain(bin, new(x, y, 6), new(x, y, low), 0, new Color(0.10f, 0.10f, 0.12f));
            StoneMason.Block(bin, Disc(new(x, y), 0.09, 8), low - 0.16, low, new Color(0.16f, 0.14f, 0.12f), Carved(1, 0.03, 0), mark++);
        }
        AddChild(before = new Node3D());
        // the shader opens these where they would hide a figure
        if (sim.Loft == null) { Put(bin, wall, before); return; }
        dissolves = (ShaderMaterial)wall.Duplicate();
        Put(bin, dissolves, before);
    }

    /// <summary>Tells the shapes in front where the camera stands.</summary>
    public void Seen(Vector3 camera)
    {
        if (dissolves != null)
        {
            // inside the stair its own walls frame the picture
            float gone = Mathf.Clamp((camera.X - 15.2f) / 1.6f, 0, 1);
            dissolves.SetShaderParameter("open", gone * 1.2f);
            dissolves.SetShaderParameter("figures", wall.GetShaderParameter("figures"));
            before!.Visible = gone < 1;
        }
        if (before != null) before.Position = new Vector3(9 + (camera.X - 9) * 0.88f, 0, camera.Z - (float)Nearness);
    }

    /// <summary>For pictures from another place: without the dark piers in front.</summary>
    public void Bare() { if (before != null) before.Visible = false; }

    /// <summary>What lies about: flat, or close to the walls where nobody walks.</summary>
    private void SmallThings(MeshBin bin, MeshBin light)
    {
        const double floor = 0.066;
        var ring = sim.Level.OuterBoundary;
        double Free(Vector2d p) => Math.Min(Math.Sqrt(ring.DistanceSquared(p)), sim.Level.Obstacles.Min(o => Math.Sqrt(o.Polygon.Outer.DistanceSquared(p))));
        bool Inside(Vector2d p) => ring.Contains(p) && !whole.Values.Any(o => o.Outer.Contains(p));
        // a worn runner from the steps to the rosette
        foreach (var part in Cells(Rect(8.2, 9.35, 9.8, 12.9), Enumerable.Range(0, 14).Select(i => new Vector2d(8.2 + 1.6 * rng.NextDouble(), 9.3 + 3.6 * rng.NextDouble())).ToList()))
            if (rng.NextDouble() < 0.86) Flat(part, 0.004, Vary(new Color(0.40f, 0.07f, 0.09f), 0.12));
        foreach (double x in new[] { 8.27, 9.67 }) Flat(Rect(x, 9.6, x + 0.06, 12.8), 0.009, new Color(0.70f, 0.50f, 0.20f));
        // leaves the wind has carried in from the west, pages from the desks in the east
        for (int i = 0; i < 230; i++)
        {
            bool leaf = i < 150;
            var p = leaf ? new Vector2d(0.3 + 9 * Math.Pow(rng.NextDouble(), 2.2), 2 + 9.5 * rng.NextDouble()) : new Vector2d(17.6 - 8 * Math.Pow(rng.NextDouble(), 2.0), 0.6 + 11 * rng.NextDouble());
            double a = rng.NextDouble() * 7, s = leaf ? 0.07 + 0.05 * rng.NextDouble() : 0.11;
            if (!Inside(p) || Free(p) < 0.12) continue;
            Vector2d u = new(Math.Cos(a) * s, Math.Sin(a) * s), v = new(-u.y * (leaf ? 0.5 : 0.72), u.x * (leaf ? 0.5 : 0.72));
            double curl = leaf ? 0.03 * rng.NextDouble() : 0.012;
            var c = leaf ? Vary(rng.NextDouble() < 0.5 ? new Color(0.50f, 0.22f, 0.07f) : new Color(0.42f, 0.32f, 0.10f), 0.3) : Vary(new Color(0.74f, 0.68f, 0.54f), 0.12);
            Vector3d A = new(p.x - u.x, p.y - u.y, floor + curl), B = new(p.x + v.x, p.y + v.y, floor + 0.006), C = new(p.x + u.x, p.y + u.y, floor + curl), D = new(p.x - v.x, p.y - v.y, floor + 0.006);
            if (!leaf) (A, B, C, D) = (new(p.x - u.x - v.x, p.y - u.y - v.y, floor + 0.006), new(p.x + u.x - v.x, p.y + u.y - v.y, floor + curl), new(p.x + u.x + v.x, p.y + u.y + v.y, floor + 0.006), new(p.x - u.x + v.x, p.y - u.y + v.y, floor + curl));
            bin.Tri(A, B, C, new(0, 0, 1), c);
            bin.Tri(A, C, D, new(0, 0, 1), c);
        }
        // rubble at the foot of walls and pillars
        for (int i = 0; i < 900; i++)
        {
            var p = new Vector2d(18 * rng.NextDouble(), 13 * rng.NextDouble());
            double s = 0.03 + 0.09 * Math.Pow(rng.NextDouble(), 3);
            if (!Inside(p) || Free(p) is < 0.05 or > 0.30) continue;
            StoneMason.Block(bin, Disc(p, s, 5, rng.NextDouble() * 6), 0, floor + s * (0.6 + 0.7 * rng.NextDouble()), Vary(Pale, 0.2), new StoneMason.Cut { Bevel = s * 0.3, Relief = 0, MaxArea = 1, Tilt = 0.35, AllSides = true }, mark++);
        }
        // candles that have burnt down in the corners; they glow but give no light
        foreach (var c in new[] { new Vector2d(2.75, 12.62), new(15.2, 12.62), new(17.62, 10.2), new(0.38, 7.0), new(17.62, 6.45), sim.Loft == null ? new(17.62, 3.0) : new(17.62, 8.3) })
            for (int i = 0; i < 5; i++)
            {
                var p = c + new Vector2d(0.18 * Math.Cos(i * 1.7), 0.16 * Math.Sin(i * 2.3)) * (i == 0 ? 0 : 1);
                Candle(bin, light, p, floor, 0.07 + 0.05 * ((i * 3) % 5));
            }
        // books stacked against the east wall, and a broken bench against the west wall
        for (int i = 0; i < 9; i++)
        {
            var at = new Vector2d(17.66, 5.35 + (i % 3) * 0.16 + (i / 3) * 0.02 + (i > 5 ? 2.55 : 0));
            double z = floor + 0.065 * (i % 5);
            StoneMason.Block(bin, Rect(at.x - 0.13, at.y - 0.10, at.x + 0.13, at.y + 0.10), z, z + 0.06, Vary(new[] { new Color(0.34f, 0.10f, 0.08f), new Color(0.10f, 0.20f, 0.26f), new Color(0.28f, 0.20f, 0.08f) }[i % 3], 0.2), Carved(1, 0.012, 0), mark++);
        }
        foreach (double y in new[] { 5.7, 7.1 }) StoneMason.Block(bin, Rect(0.08, y, 0.36, y + 0.07), 0, 0.46, Wood, Carved(1, 0.01, 0), mark++);
        StoneMason.Block(bin, Rect(0.05, 5.55, 0.40, 7.3), 0.44, 0.50, Vary(Wood, 0.1), Carved(0.05, 0.015, 0.008), mark++);

        void Flat(GeneralPolygon2d shape, double above, Color c)
        {
            foreach (var q in Offset(shape, -0.006))
            {
                var m = Triangulate(q);
                if (m == null) continue;
                foreach (var t in m.Triangles)
                {
                    Vector2d a = m.Positions[t.a], b = m.Positions[t.b], d = m.Positions[t.c];
                    bin.Tri(new(a.x, a.y, floor + above), new(b.x, b.y, floor + above), new(d.x, d.y, floor + above), new(0, 0, 1), c);
                }
            }
        }
    }

    private void Distance()
    {
        // a band around the room, wide enough for every opening
        const int n = 48;
        const float r = 60, low = -34, high = 30;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < n; i++)
        {
            // from the south west over north to the south east
            void P(int k, bool up)
            {
                float u = (float)k / n, a = Mathf.Pi * (1.25f - 1.5f * u);
                tool.SetUV(new Vector2(u * 0.5f, (up ? high : low) / r));
                tool.AddVertex(new Vector3(9 + r * Mathf.Cos(a), up ? high : low, -6.5f - r * Mathf.Sin(a)));
            }
            P(i, false); P(i, true); P(i + 1, true);
            P(i, false); P(i + 1, true); P(i + 1, false);
        }
        var painted = Stage.Shade("distance");
        if (StrongLight.Runs) painted.SetShaderParameter("weight", 0.4f);
        AddChild(new MeshInstance3D { Mesh = tool.Commit(), MaterialOverride = painted, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private void Haze()
    {
        void Sheet(Vector3d at, float wide, float high, bool lies, Color tint)
        {
            var m = Stage.Shade("mist");
            m.SetShaderParameter("tint", tint);
            AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(wide, high) }, Position = MeshBin.ToGodot(at), RotationDegrees = new Vector3(lies ? -90 : 0, 0, 0), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        var cold = new Color(0.34f, 0.46f, 0.66f, 0.42f);
        for (int i = 0; i < 4; i++) Sheet(new(-7 - i * 2, 6 + i, -1.2 - i * 0.9), 12, 26, true, cold);
        for (int i = 0; i < 3 && sim.Loft == null; i++) Sheet(new(21.6, 8, AisleFloor + 0.25 + 0.3 * i), 6.5f, 17, true, new Color(0.45f, 0.44f, 0.50f, 0.22f));
        Sheet(new(9, 14.2, 1.4), 15, 2.6f, false, new Color(0.60f, 0.52f, 0.46f, 0.13f));
        Sheet(new(9, 6.5, 0.16), 17, 12.4f, true, new Color(0.42f, 0.50f, 0.66f, 0.13f));
        // dust in the light
        AddChild(Picture.Dust(new CpuParticles3D
        {
            Amount = 150, Lifetime = 9, Preprocess = 9, Position = MeshBin.ToGodot(new Vector3d(9, 7.5, 1.9)), EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(8.5f, 1.7f, 6),
            Gravity = new Vector3(0.012f, -0.008f, 0), InitialVelocityMin = 0.02f, InitialVelocityMax = 0.10f, Direction = new Vector3(1, 0.3f, 0.2f), Spread = 90,
            Mesh = new QuadMesh { Size = new Vector2(0.018f, 0.018f) },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1f, 0.84f, 0.62f, 0.42f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));
    }
}
