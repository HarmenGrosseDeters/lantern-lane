using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The organ loft east of the choir: worn steps with a runner between two walls, an arch over the upper step, and the organ on the far
/// wall. Stairs, floor and the wall towards the choir stand where the rules have them and throw their shadows; all the rest is dressing
/// that nobody can touch.
/// </summary>
public sealed partial class ChoirPlace
{
    private const int Steps = 10;
    private static readonly Color Oak = new(0.36f, 0.22f, 0.13f), Tin = new(0.70f, 0.68f, 0.62f), Runner = new(0.44f, 0.07f, 0.09f), Warm = new(0.66f, 0.58f, 0.52f);

    /// <summary>How high the figures stand: the edge of the steps, not the slope the rules count with.</summary>
    public static double Underfoot(Loft? loft, Vector2d p)
    {
        double h = loft?.Height(p) ?? 0;
        return h <= 0 ? 0 : Math.Min(loft!.High, h + 0.7 * Math.Min(h, loft.High / Steps));
    }

    private void BuildLoft(Loft loft)
    {
        MeshBin solid = new(), near = new(), light = new();
        double left = loft.Floor.Bounds.Min.x, right = loft.Floor.Bounds.Max.x, foot = loft.Stairs.Bounds.Min.y, lip = loft.Floor.Bounds.Min.y, back = loft.Floor.Bounds.Max.y, high = loft.High;
        double middle = (left + right) / 2;
        Climb(solid, near, light, left, right, foot, lip, high);
        // the floor of the loft: squares of two stones, laid askew
        for (int i = -8; i < 9; i++)
            for (int k = -8; k < 9; k++)
            {
                Vector2d c = new(middle + (i + k) * 0.39, (lip + back) / 2 + (i - k) * 0.39);
                foreach (var part in Clip(Poly(c + new Vector2d(-0.39, 0), c + new Vector2d(0, -0.39), c + new Vector2d(0.39, 0), c + new Vector2d(0, 0.39)), new[] { Rect(left, lip + 0.30, right, back) }))
                    foreach (var q in Offset(part, -0.009))
                        if (q.Area > 0.01) StoneMason.Block(solid, q, high - 0.12, high + 0.004 * rng.NextDouble(), Vary((i & 1) == 0 ? new Color(0.62f, 0.50f, 0.40f) : new Color(0.33f, 0.32f, 0.38f), 0.10), Carved(0.05, 0.014, 0.005), mark++);
            }
        Put(solid, stone);
        solid = new MeshBin();
        // the wall towards the choir: a way in, and two openings over the parapet. Seen from both sides
        double from = 2.4, to = back;
        var open = new[] { Arch(0.12, 2.42, 0, 2.25), Arch(3.05, 5.15, Loft.Parapet + high, 3.95), Arch(5.95, 8.05, Loft.Parapet + high, 3.95) };
        var screen = new MeshBin();
        Masonry(screen, new(18.02, from), new(18.02, to), new(-1, 0), 0, Tall, Pale, 0.56, open);
        Masonry(screen, new(left - 0.02, from), new(left - 0.02, to), new(1, 0), 0, Tall, Warm, 0.05, open, 0.05);
        Mortar(screen, new(18.02, from), new(18.02, to), new(-1, 0), 0, Tall, open);
        Mortar(screen, new(left - 0.02, from), new(left - 0.02, to), new(1, 0), 0, Tall, open);
        // it opens for a figure behind it, like everything that stands before the camera
        Put(screen, wall);
        Pier(near, new(18.31, from - 0.12), 0.30, 0, Tall, Pale);
        Pier(near, new(right + 0.26, from - 0.12), 0.30, 0, Tall, Pale);
        // sills on the parapet
        foreach (var o in open.Skip(1))
            StoneMason.Block(near, Rect(17.92, from + o.Outer.Bounds.Min.x - 0.1, left + 0.10, from + o.Outer.Bounds.Max.x + 0.1), Loft.Parapet + high - 0.10, Loft.Parapet + high + 0.03, Vary(Pale, 0.05), Carved(0.04, 0.04, 0.008), mark++);
        // the outer wall with niches, and the wall behind the organ
        var niches = new[] { Arch(0.75, 1.55, 1.15, 1.95), Arch(3.55, 4.45, 2.55, 3.35), Arch(6.35, 7.35, 2.75, 3.7) };
        Masonry(near, new(right + 0.02, back), new(right + 0.02, from), new(-1, 0), 0, Tall, Warm, 0.45, niches.Select(n => Flip(n, back - from)), 0.05);
        Mortar(near, new(right + 0.02, back), new(right + 0.02, from), new(-1, 0), 0, Tall, niches.Select(n => Flip(n, back - from)));
        Masonry(near, new(right + 0.42, back), new(right + 0.42, from), new(-1, 0), 0.8, 4.8, Dusk, 0.2, null, 0.3);
        Masonry(near, new(left - 0.6, back + 1.35), new(right + 0.5, back + 1.35), new(0, -1), 0, Tall + 0.6, Warm, 0.4, null, 0.08);
        foreach (double y in new[] { from + 1.15, from + 4.0, from + 6.85 })
        {
            double z = y < foot ? 1.15 : y < lip + 1 ? 2.55 : 2.75;
            for (int i = 0; i < 4; i++) Candle(near, light, new(right + 0.16 + 0.05 * (i % 2), y - 0.24 + 0.16 * i), z, 0.12 + 0.07 * ((i * 3) % 4));
        }
        Ribs(near, left, right, lip, 3.7);
        Ribs(near, left, right, back + 0.1, 3.9);
        Organ(near, light, left, right, back, high);
        Banner(near, right - 0.02, -1, lip - 1.6, 4.75, 2.35);
        // two more hang over the parapet into the choir
        foreach (double y in new[] { from + 4.1, from + 7.0 }) Banner(near, 17.94, -1, y, Loft.Parapet + high - 0.02, 1.05);
        Roofs(near, right + 0.6);
        // the open south end, like the rest of the choir's front
        Balustrade(near, new(18.1, from - 0.3), new(right + 0.3, from - 0.3), -0.02, 0.5, Dusk);
        Put(near, stone);
        Put(light, glow);
        Flame(new(right - 0.35, foot - 0.9, 1.7), 1.0f, 2.6f);
        Flame(new(right - 0.35, lip - 1.0, 3.1), 1.1f, 2.8f);
        Flame(new(middle, back + 0.1, high + 1.5), 2.6f, 4.2f);
        // so that the choir sees from afar that there is something up there
        Flame(new(left + 0.55, lip + 1.5, high + 2.0), 1.5f, 2.6f);

        // what throws shadows: the wall as the rules have it, the stairs and the floor
        var caster = new MeshBin();
        void Solid(double x0, double y0, double x1, double y1, double z0, double z1)
        {
            Vector3d P(int i) => new((i & 1) == 0 ? x0 : x1, (i & 2) == 0 ? y0 : y1, (i & 4) == 0 ? z0 : z1);
            var c = (P(0) + P(7)) / 2;
            foreach (var (a, b, d, e) in new[] { (0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5) })
            {
                var o = (P(a) + P(d)) / 2 - c;
                caster.Tri(P(a), P(b), P(d), o, Pale);
                caster.Tri(P(a), P(d), P(e), o, Pale);
            }
        }
        // a little inside the stones that are seen, or their faces would lie in their own shadow
        Solid(18.10, foot, left - 0.10, back + 0.3, 0, Loft.Parapet + high);
        Solid(left, lip, right, back + 0.3, 0.1, high - 0.02);
        for (int i = 0; i < Steps - 1; i++) Solid(left, foot + (lip - foot) * i / Steps, right, lip, 0.02, high * (i + 1) / Steps - 0.02);
        var node = caster.Node(stone, castsShadow: true);
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        AddChild(node);
    }

    /// <summary>What shows between the stones of a wall: without it the joints open into the night.</summary>
    private static void Mortar(MeshBin bin, Vector2d a, Vector2d b, Vector2d towards, double z0, double z1, IEnumerable<GeneralPolygon2d> open)
    {
        var d = (b - a).Normalized;
        foreach (var part in Minus(new[] { Rect(0, z0, (b - a).Length, z1) }, open))
            if (Triangulate(part) is { } m)
                foreach (var t in m.Triangles)
                {
                    Vector3d P(int i) => new(a.x + d.x * m.Positions[i].x - towards.x * 0.035, a.y + d.y * m.Positions[i].x - towards.y * 0.035, m.Positions[i].y);
                    bin.Tri(P(t.a), P(t.b), P(t.c), new(towards.x, towards.y, 0), new Color(0.30f, 0.28f, 0.28f));
                }
    }

    /// <summary>East of the loft and below it: buttresses, and the slates of the lower roofs down to the churchyard wall.</summary>
    private void Roofs(MeshBin bin, double x)
    {
        foreach (double y in new[] { 5.0, 10.0 })
        {
            StoneMason.Block(bin, Rect(x - 0.1, y - 0.4, x + 0.9, y + 0.4), -9, 2.6, Vary(Dusk, 0.05), Carved(0.4, 0.08, 0.03), mark++);
            StoneMason.Block(bin, Rect(x - 0.1, y - 0.32, x + 0.5, y + 0.32), 2.6, 4.4, Vary(Dusk, 0.05), Carved(0.4, 0.08, 0.03), mark++);
        }
        for (int k = 0; k < 13; k++)
            for (double y = -9 + (k % 2) * 0.35; y < 17; y += 0.72)
            {
                double x0 = x + 0.5 * k, z0 = -1.4 - 0.36 * k + 0.03 * rng.NextDouble();
                var slate = Vary(new Color(0.46f, 0.52f, 0.68f), 0.28);
                Vector3d a = new(x0, y, z0), b = new(x0, y + 0.70, z0), c = new(x0 + 0.56, y + 0.70, z0 - 0.38), e = new(x0 + 0.56, y, z0 - 0.38), o = new(0.5, 0, 1);
                bin.Tri(a, b, c, o, slate);
                bin.Tri(a, c, e, o, slate);
                bin.Tri(c, e, e - new Vector3d(0, 0, 0.05), new(1, 0, 0), new Color(0.10f, 0.11f, 0.15f));
            }
    }

    private static GeneralPolygon2d Flip(GeneralPolygon2d shape, double length)
    {
        var ring = new Polygon2d(shape.Outer.Vertices.Select(v => new Vector2d(length - v.x, v.y)).Reverse());
        return new GeneralPolygon2d(ring);
    }

    /// <summary>Steps of three stones each, hollowed in the middle by many feet, with a runner held by brass rods and candles along the walls.</summary>
    private void Climb(MeshBin solid, MeshBin near, MeshBin light, double left, double right, double foot, double lip, double high)
    {
        double deep = (lip - foot) / Steps, rise = high / Steps, middle = (left + right) / 2;
        for (int i = 0; i < Steps; i++)
        {
            double y0 = foot + deep * i, y1 = y0 + deep + (i == Steps - 1 ? 0.30 : 0.05), top = rise * (i + 1);
            double a = left + 0.75 + 0.5 * rng.NextDouble(), b = right - 0.75 - 0.5 * rng.NextDouble();
            foreach (var (x0, x1) in new[] { (left, a), (a, b), (b, right) })
                foreach (var q in Offset(Rect(x0, y0 - 0.025, x1, y1), -0.006))
                    StoneMason.Block(solid, q, top - rise - 0.05, top, Vary(Warm, 0.10), new StoneMason.Cut
                    {
                        Bevel = 0.028, Relief = 0.010, Grain = 0.3, MaxArea = 0.012, Tilt = 0, AllSides = true,
                        // trodden down in the middle, most at the front edge
                        Place = p => p.z < top - 0.06 ? p : new Vector3d(p.x, p.y, p.z - 0.030 * Math.Exp(-Math.Pow((p.x - middle) / 0.55, 2)) * Math.Clamp(1.2 - (p.y - y0) / deep, 0, 1))
                    }, mark++);
            // the runner lies on the tread and hangs down the riser
            const double half = 0.62;
            double lies = top + 0.012 - 0.022, before = y0 - 0.034;
            for (int k = 0; k < 9; k++)
            {
                double u0 = middle - half + 2 * half * k / 9, u1 = middle - half + 2 * half * (k + 1) / 9;
                bool edge = k is 0 or 8;
                var c = edge ? Vary(new Color(0.66f, 0.46f, 0.18f), 0.08) : Vary(Runner, 0.10);
                double w0 = 0.006 * Math.Sin(u0 * 9 + i), w1 = 0.006 * Math.Sin(u1 * 9 + i);
                near.Tri(new(u0, before, lies + w0), new(u1, before, lies + w1), new(u1, y1 - 0.055, lies + 0.02), new(0, 0, 1), c);
                near.Tri(new(u0, before, lies + w0), new(u1, y1 - 0.055, lies + 0.02), new(u0, y1 - 0.055, lies + 0.02), new(0, 0, 1), c);
                near.Tri(new(u0, before, lies + w0), new(u1, before, lies + w1), new(u1, before - 0.004, top - rise + 0.01), new(0, -1, 0), c);
                near.Tri(new(u0, before, lies + w0), new(u1, before - 0.004, top - rise + 0.01), new(u0, before - 0.004, top - rise + 0.01), new(0, -1, 0), c);
            }
            Bar(near, new(middle - half - 0.07, before - 0.012, top - rise + 0.028), new(middle + half + 0.07, before - 0.012, top - rise + 0.028), 0.013, Gold);
            // candles burnt down to different heights, in puddles of wax
            foreach (int side in new[] { -1, 1 })
                for (int k = 0; k < (i + (side > 0 ? 1 : 0)) % 3 + 1; k++)
                {
                    var at = new Vector2d((side < 0 ? left + 0.13 : right - 0.13) - side * 0.11 * k * (0.6 + 0.4 * rng.NextDouble()), y0 + deep * (0.30 + 0.45 * rng.NextDouble()));
                    StoneMason.Block(near, Disc(at, 0.075 + 0.03 * rng.NextDouble(), 9, rng.NextDouble()), top - 0.01, top + 0.012, Vary(Wax, 0.05), Carved(1, 0.008, 0), mark++);
                    Candle(near, light, at, top, 0.05 + 0.17 * rng.NextDouble());
                }
        }
        // the upper end of the runner on the loft
        for (int k = 0; k < 9; k++)
        {
            double u0 = middle - 0.62 + 1.24 * k / 9, u1 = middle - 0.62 + 1.24 * (k + 1) / 9;
            foreach (var q in new[] { Rect(u0, lip + 0.18, u1, lip + 2.6) })
                StoneMason.Block(near, q, high - 0.02, high + 0.014, k is 0 or 8 ? new Color(0.66f, 0.46f, 0.18f) : Vary(Runner, 0.08), Carved(0.05, 0.002, 0.004), mark++);
        }
        // two newels at the foot, each with a carved ball, against the walls
        foreach (double x in new[] { left + 0.12, right - 0.12 })
        {
            StoneMason.Block(near, Disc(new(x, foot - 0.12), 0.15, 8, 0.39), 0, 0.72, Pale, Carved(0.02, 0.03), mark++);
            StoneMason.Block(near, Disc(new(x, foot - 0.12), 0.19, 8, 0.39), 0.72, 0.82, Vary(Pale, 0.05), Carved(0.02, 0.03), mark++);
            for (int k = 0; k < 5; k++)
            {
                double z = 0.82 + 0.05 * k, r = 0.14 * Math.Sin(Math.PI * (k + 0.75) / 5.5);
                StoneMason.Block(near, Disc(new(x, foot - 0.12), r, 10), z, z + 0.05, Pale, Carved(1, 0.012, 0), mark++);
            }
        }
        Bar(near, new(right - 0.10, foot - 0.12, 0.95), new(right - 0.10, lip - 0.1, high + 0.92), 0.035, Oak);
        for (int i = 0; i < 4; i++)
        {
            double u = (i + 0.5) / 4, y = foot + (lip - foot) * u, z = 0.95 + (high - 0.03) * u;
            Bar(near, new(right + 0.02, y, z - 0.10), new(right - 0.10, y, z - 0.01), 0.014, Iron);
        }
    }

    /// <summary>A pointed arch across the stairs, on slender piers against both walls.</summary>
    private void Ribs(MeshBin bin, double left, double right, double y, double spring)
    {
        double mid = (left + right) / 2, reach = right - left;
        foreach (int side in new[] { -1, 1 })
        {
            double x = side < 0 ? left + 0.03 : right - 0.03;
            for (double z = 1.4; z < spring - 0.2; z += 0.75) StoneMason.Block(bin, Disc(new(x, y), 0.13, 10), z, Math.Min(z + 0.75, spring - 0.2) - 0.012, Vary(Pale, 0.08), Carved(0.03, 0.02), mark++);
            StoneMason.Block(bin, Disc(new(x, y), 0.21, 8, 0.39), spring - 0.2, spring, Pale, Carved(0.02, 0.05), mark++);
            // each half is a piece of a circle around the foot of the other
            const int n = 7;
            double from = side < 0 ? right : left;
            for (int k = 0; k < n; k++)
            {
                Vector2d P(double t, double r) => new(from + side * (reach + r) * Math.Cos(t), spring + (reach + r) * 0.80 * Math.Sin(t));
                double t0 = Math.PI / 3 * k / n, t1 = Math.PI / 3 * (k + 1) / n - 0.008;
                StoneMason.Block(bin, Poly(P(t0, -0.20), P(t1, -0.20), P(t1, 0.10), P(t0, 0.10)), -0.16, 0.16, Vary(Pale, 0.10), Carved(0.02, 0.035, 0.01, p => new Vector3d(p.x, y - p.z, p.y)), mark++);
            }
        }
        double top = spring + reach * 0.80 * Math.Sin(Math.PI / 3);
        StoneMason.Block(bin, Poly(new(mid - 0.15, top - 0.34), new(mid + 0.15, top - 0.34), new(mid + 0.22, top + 0.12), new(mid - 0.22, top + 0.12)), -0.21, 0.21, Vary(Pale, 0.04), Carved(0.02, 0.05, 0.02, p => new Vector3d(p.x, y - p.z, p.y)), mark++);
    }

    /// <summary>An oak case with three towers of pipes, the keys and a bench of candles before it. It stands just behind the end of the floor.</summary>
    private void Organ(MeshBin bin, MeshBin light, double left, double right, double back, double high)
    {
        double y = back + 0.55, mid = (left + right) / 2;
        Vector3d Face(Vector3d p) => new(p.x, y - p.z, p.y);
        void Board(GeneralPolygon2d g, double z0, double z1, double shade = 1) => StoneMason.Block(bin, g, z0, z1, Vary(new Color(Oak.R * (float)shade, Oak.G * (float)shade, Oak.B * (float)shade), 0.12), Carved(0.02, 0.02, 0.006, Face), mark++);
        // the lower case with panels
        Board(Rect(left + 0.10, high, right - 0.10, high + 1.12), -0.4, 0.02, 0.8);
        for (int i = 0; i < 6; i++)
        {
            double x0 = left + 0.16 + i * (right - left - 0.32) / 6, x1 = x0 + (right - left - 0.32) / 6 - 0.05;
            if (i is 2 or 3) continue;
            Board(Rect(x0, high + 0.12, x1, high + 1.0), 0.02, 0.06);
            foreach (var h in Offset(Rect(x0, high + 0.12, x1, high + 1.0), -0.08)) Board(h, 0.055, 0.085, 1.25);
        }
        // two rows of keys under a lamp shelf
        for (int row = 0; row < 2; row++)
        {
            Board(Rect(mid - 0.46, high + 0.62 + 0.10 * row, mid + 0.46, high + 0.66 + 0.10 * row), 0.02, 0.34 - 0.12 * row, 1.1);
            for (int k = 0; k < 24; k++)
            {
                double x = mid - 0.42 + k * 0.035;
                StoneMason.Block(bin, Rect(x, high + 0.66 + 0.10 * row, x + 0.031, high + 0.68 + 0.10 * row), 0.10, 0.33 - 0.12 * row, k % 7 is 1 or 3 or 5 ? new Color(0.09f, 0.08f, 0.08f) : new Color(0.86f, 0.80f, 0.68f), Carved(1, 0.004, 0, Face), mark++);
            }
        }
        Board(Rect(mid - 0.52, high + 1.04, mid + 0.52, high + 1.12), 0.02, 0.24, 1.2);
        // a book of notes stands open
        foreach (int s in new[] { -1, 1 })
            StoneMason.Block(bin, Poly(new(mid + (s < 0 ? -0.20 : 0.005), high + 0.84), new(mid + (s < 0 ? -0.005 : 0.20), high + 0.84), new(mid + (s < 0 ? -0.005 : 0.20), high + 1.10), new(mid + (s < 0 ? -0.20 : 0.005), high + 1.10)), 0.10, 0.115, new Color(0.84f, 0.77f, 0.62f), Carved(1, 0.003, 0.002, Face), mark++);
        // pipes: three round towers and two flat fields between them
        double shelf = high + 1.12;
        Board(Rect(left + 0.06, shelf, right - 0.06, shelf + 0.10), -0.4, 0.12, 1.15);
        void Pipe(double x, double fwd, double r, double tall)
        {
            var c = Vary(Tin, 0.10);
            const int n = 10;
            Vector3d Q(int i, double rr, double z) => new(x + rr * Math.Cos(i * Math.PI * 2 / n), y - fwd - rr * Math.Sin(i * Math.PI * 2 / n), z);
            double z0 = shelf + 0.10, zn = z0 + 0.28 + r, z1 = z0 + tall;
            for (int i = 0; i < n; i++)
            {
                var o = Q(i, 1, 0) - Q(i, 0, 0);
                void Belt(double ra, double za, double rb, double zb, Color k) { bin.Tri(Q(i, ra, za), Q(i + 1, ra, za), Q(i + 1, rb, zb), o, k); bin.Tri(Q(i, ra, za), Q(i + 1, rb, zb), Q(i, rb, zb), o, k); }
                Belt(r * 0.30, z0, r, zn, c);
                Belt(r, zn, r, z1, c);
                Belt(r * 1.08, z1 - 0.05, r * 1.08, z1, Gold);
                bin.Tri(Q(i, r, z1), Q(i + 1, r, z1), new(x, y - fwd, z1 - 0.02), new(0, 0, 1), new Color(0.06f, 0.05f, 0.05f));
            }
            // the mouth: a dark slit under a gilded lip
            double w = r * 0.62, f = fwd + r * 0.99;
            bin.Tri(new(x - w, y - f - 0.004, zn + 0.02), new(x + w, y - f - 0.004, zn + 0.02), new(x + w, y - f - 0.004, zn + 0.06), new(0, -1, 0), new Color(0.03f, 0.02f, 0.02f));
            bin.Tri(new(x - w, y - f - 0.004, zn + 0.02), new(x + w, y - f - 0.004, zn + 0.06), new(x - w, y - f - 0.004, zn + 0.06), new(0, -1, 0), new Color(0.03f, 0.02f, 0.02f));
            bin.Tri(new(x - w, y - f - 0.006, zn + 0.06), new(x + w, y - f - 0.006, zn + 0.06), new(x, y - f - 0.004, zn + 0.06 + r * 2.4), new(0, -1, 0), Gold);
        }
        foreach (var (cx, tall, r) in new[] { (left + 0.44, 1.75, 0.075), (mid, 2.35, 0.095), (right - 0.44, 1.75, 0.075) })
        {
            for (int i = -2; i <= 2; i++) Pipe(cx + i * r * 2.0, 0.16 * Math.Cos(i * 0.62) - 0.04, r, tall - 0.16 * Math.Abs(i));
            // a crown over each tower
            double z = shelf + 0.10 + tall + 0.16, half = r * 5.6;
            Board(Rect(cx - half, z, cx + half, z + 0.09), -0.3, 0.24, 1.25);
            for (int i = 0; i < 5; i++)
            {
                double x = cx - half + (i + 0.5) * half * 2 / 5, up = 0.12 + 0.10 * (2 - Math.Abs(i - 2));
                StoneMason.Block(bin, Poly(new(x - half / 5.6, z + 0.09), new(x + half / 5.6, z + 0.09), new(x + 0.02, z + 0.09 + up), new(x - 0.02, z + 0.09 + up)), 0.10, 0.18, Vary(Gold, 0.10), Carved(0.02, 0.012, 0.004, Face), mark++);
            }
            foreach (int s in new[] { -1, 1 }) Board(Rect(cx + s * half - 0.035, shelf + 0.10, cx + s * half + 0.035, z), -0.25, 0.16);
        }
        foreach (int s in new[] { -1, 1 })
            for (int i = 0; i < 7; i++)
            {
                double x = mid + s * (0.60 + i * 0.052);
                if (Math.Abs(x - (mid + s * (right - left) / 2)) > 0.88) Pipe(x, 0, 0.025, 1.45 - 0.09 * i);
            }
        foreach (double x in new[] { mid - 0.44, mid + 0.44, left + 0.30, right - 0.30 }) Candle(bin, light, new(x, y - 0.16), high + 1.12, 0.14 + 0.05 * rng.NextDouble());
    }

    /// <summary>An old cloth with a gold border and a gold bell on it, hung on the outer wall over the stairs.</summary>
    private void Banner(MeshBin bin, double x, int faces, double y, double top, double low)
    {
        const double half = 0.42;
        const int nu = 12, nv = 22;
        Vector3d P(int i, int k)
        {
            double u = (double)i / nu, v = (double)k / nv, end = Math.Abs(u - 0.5) * 0.7 + 0.04 * Math.Sin(i * 2.3);
            double z = top - (top - low - end + 0.25) * v;
            return new Vector3d(x + faces * (0.07 + 0.035 * v * (1 + Math.Sin(u * 15 + v * 2))), y + half * (2 * u - 1), z);
        }
        for (int k = 0; k < nv; k++)
            for (int i = 0; i < nu; i++)
            {
                double u = (i + 0.5) / nu * 2 - 1, v = (k + 0.5) / nv;
                bool border = Math.Abs(u) > 0.83 || k == 0 || k == nv - 1;
                double bv = (v - 0.45) / 0.2;
                bool bell = Math.Abs(bv) < 1 && Math.Abs(u) < 0.22 + 0.26 * Math.Pow((bv + 1) / 2, 2.2) || Math.Abs(bv - 1.15) < 0.15 && Math.Abs(u) < 0.12;
                var c = Vary(border || bell ? new Color(0.72f, 0.52f, 0.20f) : new Color(0.12f, 0.15f, 0.30f), 0.12);
                bin.Tri(P(i, k), P(i + 1, k), P(i + 1, k + 1), new(faces, 0, 0), c);
                bin.Tri(P(i, k), P(i + 1, k + 1), P(i, k + 1), new(faces, 0, 0), c);
            }
        Bar(bin, new(x + faces * 0.07, y - half - 0.12, top + 0.02), new(x + faces * 0.07, y + half + 0.12, top + 0.02), 0.022, Oak);
    }
}
