using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Makes solid stones out of the polygons the rules use: bevelled edges from a mitred inset, and top and side faces of even
/// triangles (<see cref="QualityMesh2"/>) that carry a relief, so that the lantern has something to graze.
/// </summary>
public static class StoneMason
{
    /// <summary>Smooth noise in -1..1 with a feature size of one unit; the same everywhere on every machine.</summary>
    public static double Noise(double x, double y, double z)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
        double u = Fade(x - xi), v = Fade(y - yi), w = Fade(z - zi);
        double r = 0;
        for (int i = 0; i < 8; i++)
        {
            int dx = i & 1, dy = (i >> 1) & 1, dz = i >> 2;
            r += Hash(xi + dx, yi + dy, zi + dz) * (dx == 1 ? u : 1 - u) * (dy == 1 ? v : 1 - v) * (dz == 1 ? w : 1 - w);
        }
        return r;
        static double Fade(double t) => t * t * (3 - 2 * t);
        static double Hash(int a, int b, int c)
        {
            uint h = unchecked((uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2147483647u);
            h = unchecked((h ^ (h >> 13)) * 1274126177u);
            return ((h ^ (h >> 16)) & 0xffff) / 32767.5 - 1.0;
        }
    }

    public sealed class Cut
    {
        public double Bevel = 0.06;
        public double Relief = 0.03;
        public double Grain = 0.35;
        public double MaxArea = 0.05;
        public double Tilt = 0.02;
        public double Wear = 0.0;
        /// <summary>Faces that look away from the camera are left out.</summary>
        public bool AllSides;
        public Func<Vector3d, Vector3d>? Place;
        public Color? SideColour;
        /// <summary>Own colour for the side above the edge a to b, for example a fresh cut.</summary>
        public Func<Vector2d, Vector2d, Color?>? Side;
    }

    public static void Block(MeshBin bin, GeneralPolygon2d gp, double h0, double h1, Color col, Cut cut, int seed)
    {
        var place = cut.Place ?? (p => p);
        var origin = place(Vector3d.Zero);
        Vector3d Dir(Vector3d d) => place(d) - origin;
        double s = seed * 7.31;
        double tx = Noise(s, 0.5, 0.5) * cut.Tilt, ty = Noise(0.5, s, 0.5) * cut.Tilt;
        var centre = Centre(gp);
        double Plane(Vector2d p) => h1 + (p.x - centre.x) * tx + (p.y - centre.y) * ty;
        double Bump(double x, double y, double z) =>
            0.65 * Noise(x / cut.Grain + s, y / cut.Grain, z / cut.Grain) + 0.35 * Noise(x * 2.3 / cut.Grain, y * 2.3 / cut.Grain + s, z * 2.3 / cut.Grain);
        Color Shade(Vector2d p, double z)
        {
            float k = 1f + 0.16f * (float)Noise(p.x * 1.9 + s, p.y * 1.9, z * 1.9);
            return new Color(col.R * k, col.G * k, col.B * k);
        }

        var up = Dir(new Vector3d(0, 0, 1));
        var bevel = Bevel(gp, cut.Bevel);
        double rim = bevel == null ? h1 : h1 - cut.Bevel;
        if (bevel != null)
        {
            var ring = bevel.Value.Ring;
            double Z(Vector2d p) => gp.Outer.DistanceSquared(p) > cut.Bevel * cut.Bevel * 0.25 ? Plane(p) : rim;
            foreach (var t in ring.Triangles)
            {
                Vector2d a = ring.Positions[t.a], b = ring.Positions[t.b], c = ring.Positions[t.c];
                bin.Tri(place(new(a.x, a.y, Z(a))), place(new(b.x, b.y, Z(b))), place(new(c.x, c.y, Z(c))), up, Shade(a, h1));
            }
        }
        foreach (var top in bevel?.Inner ?? new List<GeneralPolygon2d> { gp })
        {
            var m = Triangulate(top, 27, cut.MaxArea);
            if (m == null) continue;
            var edge = Border(m);
            double Z(int i)
            {
                var p = m.Positions[i];
                if (bevel == null || edge[i]) return bevel == null ? h1 : Plane(p);
                double near = Math.Exp(-Math.Sqrt(top.Outer.DistanceSquared(p)) / 0.10);
                return Plane(p) + cut.Relief * Bump(p.x, p.y, 0) - cut.Wear * near;
            }
            foreach (var t in m.Triangles)
            {
                Vector2d a = m.Positions[t.a], b = m.Positions[t.b], c = m.Positions[t.c];
                bin.Tri(place(new(a.x, a.y, Z(t.a))), place(new(b.x, b.y, Z(t.b))), place(new(c.x, c.y, Z(t.c))), up, Shade((a + b + c) / 3, h1));
            }
        }

        if (rim - h0 < 0.015) return;
        var outer = gp.Outer;
        for (int e = 0; e < outer.VertexCount; e++)
        {
            Vector2d a = outer[e], b = outer[(e + 1) % outer.VertexCount];
            double len = (b - a).Length;
            if (len < 1e-4) continue;
            var d = (b - a) / len;
            var n = new Vector2d(d.y, -d.x);
            if (!cut.AllSides && n.y > 0.35) continue;
            var face = Triangulate(Rect(0, h0, len, rim), 27, cut.MaxArea * 1.3);
            if (face == null) continue;
            var edge = Border(face);
            Vector3d P(int i)
            {
                var q = face.Positions[i];
                var p = a + d * q.x;
                if (!edge[i]) p += n * (cut.Relief * Bump(p.x, p.y, q.y));
                return place(new Vector3d(p.x, p.y, q.y));
            }
            var outward = Dir(new Vector3d(n.x, n.y, 0));
            var side = cut.Side?.Invoke(a, b) ?? cut.SideColour;
            foreach (var t in face.Triangles)
            {
                var q = (face.Positions[t.a] + face.Positions[t.b] + face.Positions[t.c]) / 3;
                bin.Tri(P(t.a), P(t.b), P(t.c), outward, side ?? Shade(a + d * q.x, q.y));
            }
        }
    }

    /// <summary>The body that throws the shadow: exactly the polygon the rules use, straight up past the lantern.</summary>
    public static void ShadowCaster(MeshBin bin, GeneralPolygon2d gp, double h)
    {
        var white = Colors.White;
        var m = Triangulate(gp);
        if (m == null) return;
        foreach (var t in m.Triangles)
        {
            Vector2d a = m.Positions[t.a], b = m.Positions[t.b], c = m.Positions[t.c];
            bin.Tri(new(a.x, a.y, h), new(b.x, b.y, h), new(c.x, c.y, h), new(0, 0, 1), white);
            bin.Tri(new(a.x, a.y, -0.3), new(b.x, b.y, -0.3), new(c.x, c.y, -0.3), new(0, 0, -1), white);
        }
        foreach (var ring in gp.Holes.Prepend(gp.Outer))
            for (int i = 0; i < ring.VertexCount; i++)
            {
                Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount];
                var n = new Vector3d(b.y - a.y, a.x - b.x, 0);
                bin.Tri(new(a.x, a.y, -0.3), new(b.x, b.y, -0.3), new(b.x, b.y, h), n, white);
                bin.Tri(new(a.x, a.y, -0.3), new(b.x, b.y, h), new(a.x, a.y, h), n, white);
            }
    }

    public static bool[] Border(PolygonMesh2d m)
    {
        var on = new bool[m.VertexCount];
        foreach (var (a, b) in m.BoundaryEdges) on[a] = on[b] = true;
        return on;
    }
}
