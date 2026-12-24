using Godot;
using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The iron bell the verger wears: eight beaten panels, bands with rivets over the seams, a rolled hem, dents. It is laid over the flat
/// polygon of the rules, and the bands are cut with that same polygon, so a stroke goes through panel, band and rivet in one line.
/// </summary>
public static class WardenPlate
{
    private const int Panels = 8;
    private static readonly (double In, double Out)[] Hoops = { (0.325, 0.375), (0.600, 0.655) };
    private static readonly (Vector2d At, double Reach, double Depth)[] Dents =
    {
        (new(0.42, 0.24), 0.13, 0.055), (new(0.55, -0.33), 0.11, 0.050), (new(0.10, 0.58), 0.12, 0.055), (new(-0.16, -0.50), 0.13, 0.050), (new(0.30, -0.12), 0.07, 0.022)
    };
    /// <summary>The bands before any cut.</summary>
    private static readonly List<GeneralPolygon2d> Bands = Hoops.Select(h => Hoop(h.In, h.Out)).Concat(Enumerable.Range(0, Panels).Select(Strap)).ToList();

    private static double Seam(int i) => (i + 0.5) * Math.PI * 2 / Panels;

    private static GeneralPolygon2d Hoop(double inner, double outer)
    {
        const int n = 48;
        Vector2d On(int i, double r) => new Vector2d(Math.Cos(i * Math.PI * 2 / n), Math.Sin(i * Math.PI * 2 / n)) * r;
        var gp = Poly(Enumerable.Range(0, n).Select(i => On(i, outer)).ToArray());
        gp.AddHole(new Polygon2d(Enumerable.Range(0, n).Select(i => On(n - i, inner))));
        return gp;
    }

    private static GeneralPolygon2d Strap(int i)
    {
        Vector2d d = new(Math.Cos(Seam(i)), Math.Sin(Seam(i))), s = d.Perp * 0.024;
        // as many points along it as the bell has bends
        double[] r = { 0.365, 0.42, 0.47, 0.52, 0.565, 0.61, 0.66, 0.71, 0.75 };
        return Poly(r.Select(x => d * x + s).Concat(r.Reverse().Select(x => d * x - s)).ToArray());
    }

    /// <summary>The bell in section: the same heights as <see cref="Warden3D.PlateHeight"/>, without its corners.</summary>
    private static double Section(double r)
    {
        double sum = 0;
        for (int i = -2; i <= 2; i++) sum += Warden3D.PlateHeight(Math.Abs(r + i * 0.022));
        return sum / 5;
    }

    /// <summary>The surface above a point: panels swell between the seams, blows of earlier hunters have left dents.</summary>
    public static double Height(Vector2d p)
    {
        double r = p.Length, flank = Math.Clamp((r - 0.34) / 0.2, 0, 1);
        double h = Section(r);
        if (r > 1e-6) h += 0.050 * flank * (0.5 + 0.5 * Math.Cos(Math.Atan2(p.y, p.x) * Panels) - 0.5);
        foreach (var (at, reach, depth) in Dents) h -= depth * Math.Exp(-(p - at).LengthSquared / (reach * reach) * 2.2);
        return h + 0.006 * StoneMason.Noise(p.x * 13, p.y * 13, 7);
    }

    /// <summary>A point that lies <paramref name="over"/> metres above the surface, measured straight off the iron.</summary>
    private static Vector3d Lift(Vector2d p, double over)
    {
        const double e = 0.01;
        double r = p.Length;
        var up = new Vector3d(0, 0, Height(p));
        if (r < 1e-6) return up + new Vector3d(0, 0, over);
        var d = p / r;
        double slope = (Section(r + e) - Section(Math.Max(0, r - e))) / (2 * e);
        var n = new Vector3d(-slope * d.x, -slope * d.y, 1).Normalized;
        return new Vector3d(p.x, p.y, Height(p)) + n * over;
    }

    // set for the plate being built on this thread: a helper's iron is dull, without tabard
    [ThreadStatic] private static bool plain;
    public static bool Plain => plain;

    private static Color Iron(Vector2d p, double bright)
    {
        double r = p.Length, k = bright * (1 + 0.14 * StoneMason.Noise(p.x * 9, p.y * 9, 4)) * (1.10 - 0.22 * Math.Clamp((r - 0.4) / 0.4, 0, 1));
        if (plain)
        {
            double eaten = Math.Clamp(1.6 * StoneMason.Noise(p.x * 5 + 9, p.y * 5, 2) + 2.4 * (r - 0.66), 0, 0.75);
            return new Color((float)(k * (0.40 + 0.06 * eaten)), (float)(k * (0.42 - 0.12 * eaten)), (float)(k * (0.47 - 0.24 * eaten)), bright > 1 ? 0 : 1);
        }
        // the tabard lies over the breast with its cross; painted on the iron, so a cut goes through both
        if (p.x > 0.16 && Math.Abs(p.y) < 0.23)
        {
            bool gold = Math.Abs(p.y) < 0.045 && p.x > 0.30 && p.x < 0.84 || Math.Abs(p.x - 0.48) < 0.045 && Math.Abs(p.y) < 0.17 || Math.Abs(p.y) > 0.195;
            return gold ? new Color(0.82f, 0.62f, 0.24f, 0) : new Color((float)(0.27 * k), (float)(0.36 * k), (float)(0.54 * k), 0);
        }
        // a little rust low down, where the damp of the floor reaches it
        double rust = Math.Clamp(1.2 * StoneMason.Noise(p.x * 5 + 9, p.y * 5, 2) + 1.6 * (r - 0.72), 0, 0.45);
        return new Color((float)(k * (0.66 + 0.02 * rust)), (float)(k * (0.70 - 0.14 * rust)), (float)(k * (0.79 - 0.30 * rust)), bright > 1 ? 0 : 1);
    }

    public static void Build(MeshBin bin, GeneralPolygon2d armour, GeneralPolygon2d whole, bool dull = false)
    {
        plain = dull;
        Sheet(bin, armour, whole, 0, 0.035, 0.0022, 1);
        foreach (var band in Bands)
            foreach (var part in Clipper2Polygons.Intersection(new[] { band }, new[] { armour }).Polygons)
                if (part.Area > 2e-4) Sheet(bin, part, whole, 0.016, 0.016, 0.0016, 1.35);
        Hem(bin, armour, whole);
        foreach (var (ring, count, off) in new[] { (0.350, 16, 0.5), (0.628, 32, 0.5) })
            for (int i = 0; i < count; i++) Rivet(bin, armour, new Vector2d(Math.Cos((i + off) * Math.PI * 2 / count), Math.Sin((i + off) * Math.PI * 2 / count)) * ring);
        for (int i = 0; i < Panels; i++)
            foreach (double r in new[] { 0.44, 0.53, 0.71 }) Rivet(bin, armour, new Vector2d(Math.Cos(Seam(i)), Math.Sin(Seam(i))) * r);
    }

    /// <summary>Iron of some thickness whose outer face lies above the surface. Edges that are not edges of the uncut bell are fresh and shine.</summary>
    private static void Sheet(MeshBin bin, GeneralPolygon2d gp, GeneralPolygon2d whole, double over, double thick, double maxArea, double bright)
    {
        var m = Triangulate(gp, 26, maxArea);
        if (m == null) return;
        int n = m.VertexCount;
        var top = new Vector3d[n];
        var low = new Vector3d[n];
        for (int i = 0; i < n; i++) (top[i], low[i]) = (Lift(m.Positions[i], over), Lift(m.Positions[i], over - thick));
        bool body = over == 0;
        var inside = new Color(0.10f, 0.16f, 0.26f);
        foreach (var t in m.Triangles)
        {
            var mid = (m.Positions[t.a] + m.Positions[t.b] + m.Positions[t.c]) / 3;
            var o = new Vector3d(mid.x, mid.y, 0.6);
            bin.Tri(top[t.a], top[t.b], top[t.c], o, Iron(mid, bright));
            if (body) bin.Tri(low[t.a], low[t.b], low[t.c], -1 * o, inside);
        }
        foreach (var (i, j) in m.BoundaryEdges)
        {
            Vector2d a = m.Positions[i], b = m.Positions[j], mid = (a + b) / 2;
            bool fresh = body && Math.Sqrt(whole.Outer.DistanceSquared(mid)) > 0.015;
            var col = fresh ? new Color(1.6f, 1.0f, 0.55f) : Iron(mid, bright * 1.35);
            var side = new Vector3d(b.y - a.y, a.x - b.x, 0);
            bin.Tri(top[i], top[j], low[j], side, col);
            bin.Tri(top[i], low[j], low[i], side, col);
        }
    }

    /// <summary>The lower edge is rolled round a wire.</summary>
    private static void Hem(MeshBin bin, GeneralPolygon2d armour, GeneralPolygon2d whole)
    {
        var ring = armour.Outer;
        for (int i = 0; i < ring.VertexCount; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount];
            if ((b - a).Length < 1e-4 || Math.Sqrt(whole.Outer.DistanceSquared((a + b) / 2)) > 0.01) continue;
            int parts = Math.Max(1, (int)Math.Ceiling((b - a).Length / 0.10));
            for (int k = 0; k < parts; k++)
            {
                Vector2d p = a + (b - a) * k / parts, q = a + (b - a) * (k + 1) / parts;
                Hunter3D.Ring(bin, Lift(p, -0.012), Lift(q, -0.012), 0.021, 0.021, Iron((p + q) / 2, 1.5), 6);
            }
        }
    }

    private static void Rivet(MeshBin bin, GeneralPolygon2d armour, Vector2d at)
    {
        if (!armour.Contains(at) || armour.Outer.DistanceSquared(at) < 0.018 * 0.018) return;
        var c = Lift(at, 0.014);
        var n = (Lift(at, 0.10) - c).Normalized;
        var u = n.Cross(Math.Abs(n.z) > 0.8 ? new Vector3d(1, 0, 0) : new Vector3d(0, 0, 1)).Normalized;
        var v = n.Cross(u);
        var col = Iron(at, 1.75);
        const int sides = 6;
        Vector3d On(int i, double r, double h) => c + (u * Math.Cos(i * Math.PI * 2 / sides) + v * Math.Sin(i * Math.PI * 2 / sides)) * r + n * h;
        for (int i = 0; i < sides; i++)
        {
            var o = On(i, 1, 0) + On(i + 1, 1, 0) - c * 2 + n;
            bin.Tri(On(i, 0.017, 0), On(i + 1, 0.017, 0), On(i + 1, 0.011, 0.010), o, col);
            bin.Tri(On(i, 0.017, 0), On(i + 1, 0.011, 0.010), On(i, 0.011, 0.010), o, col);
            bin.Tri(On(i, 0.011, 0.010), On(i + 1, 0.011, 0.010), c + n * 0.013, n, col);
        }
    }
}
