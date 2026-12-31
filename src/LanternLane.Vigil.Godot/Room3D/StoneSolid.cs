using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Pillars as closed solids, one per drum, and what a heavy blow leaves of them. The bite is a ragged column whose narrowest outline is
/// the one the rules use. The exact boolean of geometry3Sharp takes it out of each drum, and random planes break the part that was taken
/// out into convex cells, so nothing is lost and every piece is closed. All of this runs off the main thread and touches no node.
/// </summary>
public static class StoneSolid
{
    public static readonly double[] Drums = { 0, 0.34, 0.86, 1.40, 1.94, 2.24 };
    private const double Step = 0.13, Bevel = 0.045, Relief = 0.012;
    /// <summary>Stone stands out this far from the prism that throws the shadow, or it would lie in the shadow itself.</summary>
    private const double Proud = 0.012;

    public sealed record Piece(MeshBin Mesh, Vector3d Centre, Vector3[] Hull, double Volume);
    public sealed record Broken(DMesh3[] Rest, MeshBin RestMesh, List<Piece> Pieces, double Milliseconds);

    private static double Smooth(double a, double b, double x)
    {
        double t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>The drums of an unbroken pillar, or null when its outline has a notch or slit and no plain bevel fits.</summary>
    public static DMesh3[]? Whole(GeneralPolygon2d shape)
    {
        if (shape.Holes.Count > 0) return null;
        var grown = Offset(shape, Proud);
        if (grown.Count != 1) return null;
        var ring = grown[0].Outer;
        int turn = Math.Sign(ring.SignedArea);
        for (int i = 0; i < ring.VertexCount; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount], c = ring[(i + 2) % ring.VertexCount];
            if ((b - a).DotPerp(c - b) * turn < -1e-9) return null;
        }
        if (turn < 0) ring.Reverse();
        return Enumerable.Range(0, Drums.Length - 1).Select(i => Drum(ring, Drums[i], Drums[i + 1] - 0.01, i)).ToArray();
    }

    private static DMesh3 Drum(Polygon2d ring, double z0, double z1, int number)
    {
        var centre = LanternLane.Vigil.Core.Geometry.VigilLevelGeometry.ComputeCentroid(ring);
        double inner = ring.Vertices.Max(v => (v - centre).Length);
        var around = new List<Vector2d>();
        for (int i = 0; i < ring.VertexCount; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount];
            int n = Math.Max(1, (int)Math.Ceiling((b - a).Length / Step));
            for (int k = 0; k < n; k++) around.Add(a + (b - a) * ((double)k / n));
        }
        int m = around.Count, rows = Math.Max(2, (int)Math.Ceiling((z1 - z0) / Step));
        var mesh = new DMesh3();
        for (int r = 0; r <= rows + 2; r++)
        {
            bool rim = r == 0 || r == rows + 2;
            double z = r == 0 ? z0 : r == rows + 2 ? z1 : z0 + Bevel + (z1 - z0 - 2 * Bevel) * (r - 1) / rows;
            foreach (var p in around)
            {
                var o = p - centre;
                double bump = rim ? -Bevel : Relief * (0.5 + 0.5 * StoneMason.Noise(p.x * 3.3 + number * 7, p.y * 3.3, z * 3.3));
                var q = p + o / inner * bump;
                mesh.AppendVertex(new Vector3d(q.x, q.y, z));
            }
        }
        Skin(mesh, m, rows + 2);
        Lid(mesh, m, rows + 2, new Vector3d(centre.x, centre.y, z0), new Vector3d(centre.x, centre.y, z1));
        return mesh;
    }

    private static void Skin(DMesh3 mesh, int m, int rows)
    {
        for (int r = 0; r < rows; r++)
            for (int i = 0; i < m; i++)
            {
                int a = r * m + i, b = r * m + (i + 1) % m;
                mesh.AppendTriangle(a, b, b + m);
                mesh.AppendTriangle(a, b + m, a + m);
            }
    }

    private static void Lid(DMesh3 mesh, int m, int rows, Vector3d low, Vector3d high)
    {
        int lo = mesh.AppendVertex(low), hi = mesh.AppendVertex(high), top = rows * m;
        for (int i = 0; i < m; i++)
        {
            mesh.AppendTriangle(lo, (i + 1) % m, i);
            mesh.AppendTriangle(hi, top + i, top + (i + 1) % m);
        }
    }

    /// <summary>The ragged column of the bite. At no height is it wider than the bite of the rules, and towards the floor a foot is left.</summary>
    private static DMesh3 Column(StoneBreak b)
    {
        const int m = 34, rows = 20;
        const double z0 = -0.2, z1 = 2.6;
        var mesh = new DMesh3();
        for (int r = 0; r <= rows; r++)
        {
            double z = z0 + (z1 - z0) * r / rows;
            for (int i = 0; i < m; i++)
            {
                double a = (i + 0.013) * 2 * Math.PI / m, c = Math.Cos(a), s = Math.Sin(a);
                double rough = 0.65 * StoneMason.Noise(c * 2.4 + b.Seed, s * 2.4, z * 2.6) + 0.35 * StoneMason.Noise(c * 6 + b.Seed, s * 6, z * 7);
                double wide = StoneBreak.Edge(b.Seed, a) - Proud - 0.09 * (0.5 + 0.5 * rough) - 0.16 * (1 - Smooth(0.05, 0.55, z));
                mesh.AppendVertex(new Vector3d(b.Impact.x + wide * c, b.Impact.y + wide * s, z));
            }
        }
        Skin(mesh, m, rows);
        Lid(mesh, m, rows, new Vector3d(b.Impact.x, b.Impact.y, z0), new Vector3d(b.Impact.x, b.Impact.y, z1));
        return mesh;
    }

    /// <summary>Convex Voronoi cells of the sites inside the box.</summary>
    private static IEnumerable<DMesh3> Cells(AxisAlignedBox3d box, IReadOnlyList<Vector3d> sites)
    {
        foreach (var s in sites)
        {
            var faces = Corners(box);
            foreach (var other in sites)
            {
                if (other == s) continue;
                var n = (other - s).Normalized;
                faces = Clip(faces, n, n.Dot((other + s) * 0.5));
            }
            var hull = new ConvexHull3(faces.SelectMany(f => f).ToList());
            if (hull.Compute()) yield return hull.Result;
        }
    }

    private static List<List<Vector3d>> Corners(AxisAlignedBox3d b)
    {
        var c = Enumerable.Range(0, 8).Select(b.Corner).ToArray();
        int[][] sides = { new[] { 0, 1, 2, 3 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 1, 2, 6, 5 }, new[] { 2, 3, 7, 6 }, new[] { 3, 0, 4, 7 } };
        return sides.Select(f => f.Select(i => c[i]).ToList()).ToList();
    }

    private static List<List<Vector3d>> Clip(List<List<Vector3d>> faces, Vector3d n, double d)
    {
        var kept = new List<List<Vector3d>>();
        var cap = new List<Vector3d>();
        foreach (var f in faces)
        {
            var g = new List<Vector3d>();
            for (int i = 0; i < f.Count; i++)
            {
                Vector3d a = f[i], b = f[(i + 1) % f.Count];
                double da = n.Dot(a) - d, db = n.Dot(b) - d;
                if (da <= 0) g.Add(a);
                if (da * db >= 0) continue;
                var p = a + (b - a) * (da / (da - db));
                g.Add(p);
                cap.Add(p);
            }
            if (g.Count > 2) kept.Add(g);
        }
        if (cap.Count < 3) return kept;
        var mid = cap.Aggregate(Vector3d.Zero, (x, y) => x + y) / cap.Count;
        Vector3d u = (cap[0] - mid).Normalized, v = n.Cross(u);
        kept.Add(cap.OrderBy(p => Math.Atan2((p - mid).Dot(v), (p - mid).Dot(u))).ToList());
        return kept;
    }

    private static DMesh3 Boolean(DMesh3 a, DMesh3 b, ExactMeshBoolean.Operations what)
    {
        var op = new ExactMeshBoolean(a, b, what);
        op.Compute();
        if (op.Status != ExactMeshBoolean.BooleanStatus.Success) throw new InvalidOperationException($"{what} of a drum: {op.Status} {op.Error}");
        return op.Result;
    }

    /// <summary>
    /// Breaks the drums. <paramref name="first"/> is the outline of the pillar before anything happened to it: faces on it are old
    /// stone, all others fresh and pale.
    /// </summary>
    public static Broken Break(StoneBreak b, DMesh3[] drums, Polygon2d first, int threads = 0)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var column = b.Bite == null ? null : Column(b);
        int n = drums.Length;
        var left = new DMesh3[n];
        var loose = new DMesh3[n];
        // first the bite out of every drum, then every convex cell for itself: each has its place in a list, so nothing depends on the threads
        var free = new ParallelOptions { MaxDegreeOfParallelism = threads > 0 ? threads : Math.Max(1, System.Environment.ProcessorCount - 1) };
        Parallel.For(0, 2 * n, free, k =>
        {
            int i = k / 2;
            bool stays = k % 2 == 1;
            var part = drums[i].TriangleCount == 0 || (stays && column == null) ? new DMesh3()
                : column == null ? drums[i]
                : Boolean(drums[i], column, stays ? ExactMeshBoolean.Operations.Difference : ExactMeshBoolean.Operations.Intersection);
            (stays ? left : loose)[i] = part;
        });
        var cells = new List<(int Drum, DMesh3 Cell)>();
        for (int i = 0; i < n; i++)
        {
            if (loose[i].TriangleCount == 0) continue;
            var dice = new Random(b.Seed * 13 + i);
            var box = loose[i].CachedBounds;
            int count = Math.Clamp((int)Math.Round(box.Diagonal.x * box.Diagonal.y * 5), 2, 6);
            var sites = Enumerable.Range(0, count).Select(_ => box.Min + new Vector3d(dice.NextDouble(), dice.NextDouble(), dice.NextDouble()) * box.Diagonal).ToList();
            box.Expand(0.05);
            foreach (var cell in Cells(box, sites)) cells.Add((i, cell));
        }
        var pieces = new Piece?[cells.Count];
        Parallel.For(0, cells.Count, free, k =>
        {
            var (i, cell) = cells[k];
            var part = Boolean(loose[i], cell, ExactMeshBoolean.Operations.Intersection);
            if (part.TriangleCount > 0) pieces[k] = Finish(part, i, first, Tone(i));
        });
        var mesh = new MeshBin();
        for (int i = 0; i < drums.Length; i++)
            if (left[i].TriangleCount > 0) Paint(mesh, left[i], Vector3d.Zero, i, first, Tone(i));
        return new Broken(left, mesh, pieces.OfType<Piece>().ToList(), clock.Elapsed.TotalMilliseconds);
    }

    private static readonly Color Stone = new(0.76f, 0.70f, 0.66f);

    /// <summary>Each drum is of slightly different stone.</summary>
    public static Color Tone(int drum)
    {
        float k = 1f + 0.10f * (float)StoneMason.Noise((10 + drum) * 3.7, 0.5, 0.5);
        return new Color(Stone.R * k, Stone.G * k, Stone.B * k);
    }

    private static Piece Finish(DMesh3 part, int drum, Polygon2d first, Color colour)
    {
        double volume = MeshMeasurements.VolumeArea(part, part.TriangleIndices(), part.GetVertex).x;
        var centre = part.Vertices().Aggregate(Vector3d.Zero, (a, v) => a + v) / part.VertexCount;
        var bin = new MeshBin();
        Paint(bin, part, centre, drum, first, colour);
        // what falls keeps the plain hull: humps of a few centimetres change nothing in how it tumbles
        var hull = new ConvexHull3(part.Vertices().ToList());
        var corners = hull.Compute() ? hull.Result.Vertices() : part.Vertices();
        return new Piece(bin, centre, corners.Select(v => MeshBin.ToGodot(v - centre)).ToArray(), volume);
    }

    /// <summary>Old stone keeps its colour and shape, fresh break faces are pale and rough.</summary>
    public static void Paint(MeshBin bin, DMesh3 solid, Vector3d origin, int drum, Polygon2d first, Color colour)
    {
        double z0 = Drums[drum], z1 = Drums[drum + 1] - 0.01;
        double Side(Vector3d p) => Math.Sqrt(first.DistanceSquared(new Vector2d(p.x, p.y)));
        bool Old(int t)
        {
            var mid = solid.GetTriCentroid(t);
            return Math.Abs(mid.z - z0) < 0.004 || Math.Abs(mid.z - z1) < 0.004 || Side(mid) < 0.035;
        }
        var (mesh, fresh) = RoughBreak.Of(solid, t => !Old(t), p => Math.Min(Side(p), Math.Min(p.z - z0, z1 - p.z)));
        var pale = new Color(1.10f, 0.96f, 0.80f);
        foreach (int t in mesh.TriangleIndices())
        {
            Vector3d a = Vector3d.Zero, b = Vector3d.Zero, c = Vector3d.Zero;
            mesh.GetTriVertices(t, ref a, ref b, ref c);
            var mid = (a + b + c) / 3;
            var n = (b - a).Cross(c - a);
            bool old = !fresh.Contains(t);
            float k = 1f + (old ? 0.16f : 0.10f) * (float)StoneMason.Noise(mid.x * 1.9 + drum * 5, mid.y * 1.9, mid.z * 1.9);
            var col = old ? colour : pale;
            bin.Tri(a - origin, b - origin, c - origin, n, new Color(col.R * k, col.G * k, col.B * k));
        }
    }
}
