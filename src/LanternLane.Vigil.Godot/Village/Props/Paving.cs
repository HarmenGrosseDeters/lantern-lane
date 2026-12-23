using Godot;
using g3;
using g3.Clipper2;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Village.Props;

/// <summary>
/// Floor kit for the village: worn cobble rows with wheel ruts, slab rings around wells and shrines,
/// a shallow stone gutter, puddles, mossy wall verges and trodden earth where stones are missing.
/// Every facet is at most <see cref="MaxFacet"/> (0.30 m) and nothing rises more than <see cref="MaxRise"/> (2 cm),
/// so it is for the eye only and the rules keep a flat floor.
/// </summary>
public static class Paving
{
    public const double MaxFacet = 0.30;
    public const double MaxRise = 0.02;

    /// <summary>A ring of slabs around a centre (the well): inner and outer radius.</summary>
    public sealed record Ring(Vector2d Centre, double Inner, double Outer);

    /// <summary>A shallow puddle sheet (z &lt;= 1 cm) sitting in a worn hollow or wheel rut.</summary>
    public sealed record PuddleDef(Vector2d Centre, double Rx, double Ry, double Yaw);

    public sealed class Laid
    {
        public List<MeshBin> Strips { get; } = new();
        public MeshBin Puddles { get; } = new();
        public int Cobbles { get; set; }
        public int Slabs { get; set; }
        public int PuddleCount { get; set; }
        public double LongestEdge { get; set; }
        public double HighestPoint { get; set; }
        public int Triangles => Strips.Sum(s => s.TriangleCount) + Puddles.TriangleCount;
    }

    private static readonly Color Earth = new(0.24f, 0.22f, 0.21f);
    private static readonly Color Moss = new(0.18f, 0.27f, 0.17f);
    private static readonly Color Cobble = new(0.46f, 0.46f, 0.49f);
    private static readonly Color Slab = new(0.50f, 0.50f, 0.52f);
    private static readonly Color Gutter = new(0.39f, 0.40f, 0.43f);
    private static readonly Color PuddleCol = new(0.24f, 0.29f, 0.38f);

    /// <summary>Distance to the nearest curved wheel rut through the lane (two tracks 1.35 m apart).</summary>
    private static double RutDistance(Vector2d p)
    {
        // gentle S-curve passing south of the well, through both narrows, and across the yard and churchyard
        double centerY = 4.6 + 0.95 * Math.Sin(p.x * 0.11 - 0.5) + 0.35 * Math.Cos(p.x * 0.23);
        double d0 = Math.Abs(p.y - (centerY - 0.68));
        double d1 = Math.Abs(p.y - (centerY + 0.68));
        return Math.Min(d0, d1);
    }

    /// <summary>Lays the floor over the free area (the floor of the rules minus its obstacles).</summary>
    public static Laid Lay(
        IReadOnlyList<GeneralPolygon2d> floor,
        IReadOnlyList<Ring> rings,
        IReadOnlyList<PuddleDef>? puddles = null,
        double strip = 8.0,
        int seed = 11)
    {
        var laid = new Laid();
        var box = floor.Aggregate(AxisAlignedBox2d.Empty, (b, p) => { b.Contain(p.Bounds); return b; });
        int n = Math.Max(1, (int)Math.Ceiling(box.Width / strip));
        var bins = Enumerable.Range(0, n).Select(_ => new MeshBin()).ToArray();
        int StripOf(double x) => Math.Clamp((int)((x - box.Min.x) / strip), 0, n - 1);

        // inner inset bands: moss hugs within 0.45 m of walls/obstacles, gutter runs 0.30..0.65 m from north/west edges
        var wallInset = Offset(floor, -0.45);
        var gutterInner = Offset(floor, -0.68);
        bool NearWall(Vector2d p) => !wallInset.Any(g => g.Contains(p));
        bool InGutterBand(Vector2d p) => p.y > 11.5 && NearWall(p) && p.x < 21.0;

        // the earth beneath: small facets <= 0.30 m, colour blended smoothly with wall moss and damp ruts
        for (int i = 0; i < n; i++)
        {
            var band = Rect(box.Min.x + i * strip, box.Min.y - 1, box.Min.x + (i + 1) * strip, box.Max.y + 1);
            foreach (var piece in Clipper2Clip(band, floor))
            {
                var m = Triangulate(Densify(piece, 0.27), 28, 0.036);
                if (m == null) continue;
                foreach (var t in m.Triangles)
                    EarthTri(laid, bins[i], m.Positions[t.a], m.Positions[t.b], m.Positions[t.c], NearWall);
            }
        }

        // stones may only stand where their whole footprint is floor, a little in from every edge
        var inner = Offset(floor, -0.05);
        bool Inside(Vector2d p) => inner.Any(g => g.Contains(p));

        var rng = new RandomNumberGenerator { Seed = (ulong)seed };

        // slabs: rings around a centre (the well), each slab an annular piece about 0.27 m long and 0.25 m deep
        foreach (var r in rings)
        {
            int k = 0;
            for (double r0 = r.Inner; r0 < r.Outer - 0.12; r0 += 0.27, k++)
            {
                double r1 = Math.Min(r0 + 0.25, r.Outer);
                int count = Math.Max(6, (int)Math.Ceiling(2 * Math.PI * r1 / 0.28));
                double shift = rng.Randf();
                for (int s = 0; s < count; s++)
                {
                    double a0 = 2 * Math.PI * (s + shift) / count, a1 = 2 * Math.PI * (s + 1 + shift) / count;
                    const double gap = 0.012;
                    Vector2d P(double rad, double ang) => r.Centre + new Vector2d(Math.Cos(ang), Math.Sin(ang)) * rad;
                    double g0 = gap / r0, g1 = gap / r1;
                    var quad = new[] { P(r0 + gap, a0 + g0), P(r0 + gap, a1 - g0), P(r1 - gap, a1 - g1), P(r1 - gap, a0 + g1) };
                    if (!quad.All(Inside)) continue;
                    double rise = 0.008 + 0.009 * rng.Randf();
                    float tone = 0.86f + 0.24f * rng.Randf() + (k == 0 ? 0.05f : 0f);
                    Stone(laid, bins[StripOf(quad[0].x)], quad, rise, 0.022, new Color(Slab.R * tone, Slab.G * tone, Slab.B * tone));
                    laid.Slabs++;
                }
            }
        }

        // puddles: glossy dark rainwater sheets (< 1 cm) clipped strictly to the floor
        if (puddles != null)
        {
            foreach (var pd in puddles)
            {
                var pts = new Vector2d[12];
                double cs = Math.Cos(pd.Yaw), sn = Math.Sin(pd.Yaw);
                for (int i = 0; i < 12; i++)
                {
                    double a = 2 * Math.PI * i / 12;
                    double wobble = 0.88 + 0.22 * StoneMason.Noise(Math.Cos(a) * 2.1 + pd.Centre.x, Math.Sin(a) * 2.1 + pd.Centre.y, 3.1);
                    double lx = Math.Cos(a) * pd.Rx * wobble, ly = Math.Sin(a) * pd.Ry * wobble;
                    pts[i] = pd.Centre + new Vector2d(lx * cs - ly * sn, lx * sn + ly * cs);
                }
                foreach (var clipped in Clipper2Clip(Poly(pts), inner))
                {
                    var m = Triangulate(Densify(clipped, 0.26), 25, 0.036);
                    if (m == null) continue;
                    foreach (var t in m.Triangles)
                        PuddleTri(laid, laid.Puddles, m.Positions[t.a], m.Positions[t.b], m.Positions[t.c]);
                    laid.PuddleCount++;
                }
            }
        }

        bool InPuddle(Vector2d p)
        {
            if (puddles == null) return false;
            foreach (var pd in puddles)
            {
                var d = p - pd.Centre;
                double cs = Math.Cos(-pd.Yaw), sn = Math.Sin(-pd.Yaw);
                double lx = (d.x * cs - d.y * sn) / (pd.Rx * 0.92);
                double ly = (d.x * sn + d.y * cs) / (pd.Ry * 0.92);
                if (lx * lx + ly * ly < 1.0) return true;
            }
            return false;
        }

        // cobbles: worn rows along x with wheel ruts, north stone gutter, wall moss tint and earth patches
        for (double y = box.Min.y + 0.02; y < box.Max.y; y += 0.25)
        {
            double rowH = 0.23 + 0.03 * Math.Sin(y * 3.7);
            double x = box.Min.x - rng.Randf() * 0.3;
            while (x < box.Max.x)
            {
                double len = 0.18 + 0.11 * rng.Randf();
                double x0 = x, x1 = x + len;
                x = x1;
                double bend0 = 0.09 * StoneMason.Noise(x0 * 0.21, y * 0.21, 2.2), bend1 = 0.09 * StoneMason.Noise(x1 * 0.21, y * 0.21, 2.2);
                const double joint = 0.016;
                Vector2d J(double cx, double cy) => new(cx + 0.014 * (rng.Randf() - 0.5) * 2, cy + 0.011 * (rng.Randf() - 0.5) * 2);
                var q = new[]
                {
                    J(x0 + joint, y + joint + bend0), J(x1 - joint, y + joint + bend1),
                    J(x1 - joint, y + rowH - joint + bend1), J(x0 + joint, y + rowH - joint + bend0)
                };
                var mid = (q[0] + q[2]) / 2;
                if (rings.Any(r => (mid - r.Centre).Length < r.Outer + 0.12)) continue;
                if (InPuddle(mid)) continue;

                double rut = RutDistance(mid);
                bool inRut = rut < 0.24;
                double missing = StoneMason.Noise(mid.x * 0.55, mid.y * 0.55, 7.7) + 0.25 * StoneMason.Noise(mid.x * 2.3, mid.y * 2.3, 1.3);
                if (inRut) missing += 0.22; // wheel ruts wear stones loose so earth peeks through
                if (missing > 0.50) continue;
                if (!q.All(Inside)) continue;

                bool gutter = InGutterBand(mid);
                bool mossy = NearWall(mid) && !gutter && StoneMason.Noise(mid.x * 1.4, mid.y * 1.4, 9.2) > -0.15;
                double rise = inRut ? 0.0035 + 0.004 * rng.Randf()
                    : gutter ? 0.005 + 0.004 * rng.Randf()
                    : 0.009 + 0.010 * rng.Randf();

                float tone = (0.82f + 0.30f * rng.Randf()) * (0.92f + 0.12f * (float)StoneMason.Noise(mid.x * 0.15, mid.y * 0.6, 3.3));
                var baseCol = gutter ? Gutter : Cobble;
                if (inRut) tone *= 0.78f;
                var col = new Color(baseCol.R * tone, baseCol.G * tone, baseCol.B * tone * 1.01f);
                if (mossy)
                    col = new Color(Mathf.Lerp(col.R, Moss.R, 0.55f), Mathf.Lerp(col.G, Moss.G, 0.55f), Mathf.Lerp(col.B, Moss.B, 0.55f));

                Stone(laid, bins[StripOf(mid.x)], q, rise, 0.026, col);
                laid.Cobbles++;
            }
        }
        laid.Strips.AddRange(bins.Where(b => b.TriangleCount > 0));
        return laid;
    }

    private static IEnumerable<GeneralPolygon2d> Clipper2Clip(GeneralPolygon2d band, IReadOnlyList<GeneralPolygon2d> floor) => Clip(band, floor);

    /// <summary>The same polygon with every edge split into pieces no longer than <paramref name="step"/>.</summary>
    public static GeneralPolygon2d Densify(GeneralPolygon2d gp, double step)
    {
        Polygon2d Ring(Polygon2d r)
        {
            var pts = new List<Vector2d>();
            for (int i = 0; i < r.VertexCount; i++)
            {
                Vector2d a = r[i], b = r[(i + 1) % r.VertexCount];
                int n = Math.Max(1, (int)Math.Ceiling((b - a).Length / step));
                for (int k = 0; k < n; k++) pts.Add(a + (b - a) * ((double)k / n));
            }
            return new Polygon2d(pts);
        }
        var g = new GeneralPolygon2d(Ring(gp.Outer));
        foreach (var h in gp.Holes) g.AddHole(Ring(h), false, false);
        return g;
    }

    private static void PuddleTri(Laid laid, MeshBin bin, Vector2d a, Vector2d b, Vector2d c)
    {
        double ab = (b - a).Length, bc = (c - b).Length, ca = (a - c).Length;
        double longest = Math.Max(ab, Math.Max(bc, ca));
        if (longest > MaxFacet)
        {
            if (longest == ab) { var m = (a + b) / 2; PuddleTri(laid, bin, a, m, c); PuddleTri(laid, bin, m, b, c); }
            else if (longest == bc) { var m = (b + c) / 2; PuddleTri(laid, bin, a, b, m); PuddleTri(laid, bin, a, m, c); }
            else { var m = (c + a) / 2; PuddleTri(laid, bin, a, b, m); PuddleTri(laid, bin, m, b, c); }
            return;
        }
        Edge(laid, a, b, c);
        bin.Tri(new(a.x, a.y, 0.008), new(b.x, b.y, 0.008), new(c.x, c.y, 0.008), new(0, 0, 1), PuddleCol);
    }

    /// <summary>One earth triangle, split across its longest edge until every edge is at most <see cref="MaxFacet"/>.</summary>
    private static void EarthTri(Laid laid, MeshBin bin, Vector2d a, Vector2d b, Vector2d c, Func<Vector2d, bool> nearWall)
    {
        double ab = (b - a).Length, bc = (c - b).Length, ca = (a - c).Length;
        double longest = Math.Max(ab, Math.Max(bc, ca));
        if (longest > MaxFacet)
        {
            if (longest == ab) { var m = (a + b) / 2; EarthTri(laid, bin, a, m, c, nearWall); EarthTri(laid, bin, m, b, c, nearWall); }
            else if (longest == bc) { var m = (b + c) / 2; EarthTri(laid, bin, a, b, m, nearWall); EarthTri(laid, bin, a, m, c, nearWall); }
            else { var m = (c + a) / 2; EarthTri(laid, bin, a, b, m, nearWall); EarthTri(laid, bin, m, b, c, nearWall); }
            return;
        }
        Edge(laid, a, b, c);
        bin.Tri(new(a.x, a.y, 0), new(b.x, b.y, 0), new(c.x, c.y, 0), new(0, 0, 1), EarthAt(a, nearWall), EarthAt(b, nearWall), EarthAt(c, nearWall));
    }

    private static Color EarthAt(Vector2d p, Func<Vector2d, bool> nearWall)
    {
        float k = 0.85f + 0.25f * (float)StoneMason.Noise(p.x * 0.9, p.y * 0.9, 5.5);
        if (RutDistance(p) < 0.26) k *= 0.72f;
        var col = new Color(Earth.R * k, Earth.G * k * 0.98f, Earth.B * k * 0.96f);
        if (nearWall(p))
        {
            float m = 0.45f + 0.35f * (float)Math.Max(0, StoneMason.Noise(p.x * 1.3, p.y * 1.3, 6.1));
            col = new Color(Mathf.Lerp(col.R, Moss.R, m), Mathf.Lerp(col.G, Moss.G, m), Mathf.Lerp(col.B, Moss.B, m));
        }
        return col;
    }

    private static void Edge(Laid laid, params Vector2d[] p)
    {
        for (int i = 0; i < p.Length; i++) laid.LongestEdge = Math.Max(laid.LongestEdge, (p[i] - p[(i + 1) % p.Length]).Length);
    }

    /// <summary>One stone: a flat top at <paramref name="rise"/>, set in by <paramref name="bevel"/>, and four sloping sides down to the earth.</summary>
    private static void Stone(Laid laid, MeshBin bin, Vector2d[] q, double rise, double bevel, Color col)
    {
        double area = 0;
        for (int i = 0; i < q.Length; i++) area += q[i].x * q[(i + 1) % q.Length].y - q[(i + 1) % q.Length].x * q[i].y;
        if (area < 0) q = q.Reverse().ToArray();
        var mid = q.Aggregate(Vector2d.Zero, (a, b) => a + b) / q.Length;
        var top = q.Select(p => p + (mid - p).Normalized * bevel).ToArray();
        var side = new Color(col.R * 0.62f, col.G * 0.62f, col.B * 0.64f);
        Vector3d T(int i) => new(top[i].x, top[i].y, rise);
        Vector3d B(int i) => new(q[i].x, q[i].y, 0.0);
        bin.Tri(T(0), T(1), T(2), new(0, 0, 1), col);
        bin.Tri(T(0), T(2), T(3), new(0, 0, 1), col);
        for (int i = 0; i < 4; i++)
        {
            int j = (i + 1) % 4;
            var e = q[j] - q[i];
            var o = new Vector3d(e.y, -e.x, 0).Normalized + new Vector3d(0, 0, 0.6);
            bin.Tri(B(i), B(j), T(j), o, side, side, col);
            bin.Tri(B(i), T(j), T(i), o, side, col, col);
        }
        Edge(laid, q);
        laid.HighestPoint = Math.Max(laid.HighestPoint, rise);
    }
}
