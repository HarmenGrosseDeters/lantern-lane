using g3;

namespace LanternLane.Vigil.Core.Geometry;

/// <summary>
/// Makes the flat faces along which a stone broke look like broken stone. The faces are split into small triangles, and each corner is moved by an amount
/// that depends only on where it lies: two pieces that lay against each other get the same hollows and humps, one the hollow and the other the hump. The old
/// surface of the stone keeps its shape. Only for what is seen; further cuts are made in the flat pieces.
/// </summary>
public static class RoughBreak
{
    /// <summary>No edge of a break face is longer than this, in metres.</summary>
    public const double Finest = 0.085;
    /// <summary>A corner moves at most this far.</summary>
    public const double Deepest = 0.045;

    /// <param name="piece">A closed solid. It is not changed.</param>
    /// <param name="fresh">Is this triangle part of a break face?</param>
    /// <param name="inside">How far a point is from the old surface. A corner moves at most half as far, so nothing breaks through.</param>
    public static (DMesh3 Mesh, HashSet<int> Fresh) Of(DMesh3 piece, Func<int, bool> fresh, Func<Vector3d, double> inside)
    {
        var mesh = new DMesh3(piece);
        var broken = mesh.TriangleIndices().Where(fresh).ToHashSet();
        if (broken.Count == 0) return (mesh, broken);

        Split(mesh, broken);

        foreach (int v in mesh.VertexIndices().ToList())
        {
            if (!mesh.VtxTrianglesItr(v).All(broken.Contains)) continue;
            var p = mesh.GetVertex(v);
            double far = Math.Min(Deepest, 0.5 * Math.Max(0, inside(p)));
            mesh.SetVertex(v, p + Shift(p) * far);
        }
        return (mesh, broken);
    }

    /// <summary>
    /// Halves the edges of the break faces, the longest one first, until none is too long. The triangles are evened out after every step: a fan of thin ones
    /// would otherwise only become a denser fan.
    /// </summary>
    private static void Split(DMesh3 mesh, HashSet<int> broken)
    {
        var open = new PriorityQueue<(int Edge, double Long), (double, int)>();
        void Look(int e)
        {
            var t = mesh.GetEdgeT(e);
            if (!broken.Contains(t.a) && !broken.Contains(t.b)) return;
            var v = mesh.GetEdgeV(e);
            double l = (mesh.GetVertex(v.a) - mesh.GetVertex(v.b)).Length;
            if (l > Finest) open.Enqueue((e, l), (-l, e)); // ties are decided by number
        }
        Even(mesh, broken, mesh.EdgeIndices().ToList());
        foreach (int e in mesh.EdgeIndices().ToList()) Look(e);
        while (open.TryDequeue(out var next, out _))
        {
            var v = mesh.GetEdgeV(next.Edge);
            if ((mesh.GetVertex(v.a) - mesh.GetVertex(v.b)).Length != next.Long) continue; // split since
            var t = mesh.GetEdgeT(next.Edge);
            if (mesh.SplitEdge(next.Edge, out var split) != MeshResult.Ok) continue;
            if (broken.Contains(t.a)) broken.Add(split.eNewT2);
            if (t.b != DMesh3.InvalidID && broken.Contains(t.b)) broken.Add(split.eNewT3);
            var around = mesh.VtxTrianglesItr(split.vNew).SelectMany(k => { var sides = mesh.GetTriEdges(k); return new[] { sides.a, sides.b, sides.c }; }).Distinct().ToList();
            foreach (int e in around.Concat(Even(mesh, broken, around)).ToList()) Look(e);
        }
    }

    /// <summary>Turns edges within a flat break face until no triangle there is thinner than it must be: a thin one that is bent shows as a scratch.</summary>
    /// <returns>The edges that were turned.</returns>
    private static List<int> Even(DMesh3 mesh, HashSet<int> broken, IEnumerable<int> among)
    {
        var turned = new List<int>();
        var look = new Queue<int>(among);
        // every turn makes the smallest angles larger, so this ends; the limit is only there for rounding
        while (turned.Count < 20 * mesh.EdgeCount && look.TryDequeue(out int e))
        {
            var t = mesh.GetEdgeT(e);
            if (!broken.Contains(t.a) || !broken.Contains(t.b)) continue;
            var ends = mesh.GetEdgeV(e);
            var tips = mesh.GetEdgeOpposingV(e);
            Vector3d a = mesh.GetVertex(ends.a), b = mesh.GetVertex(ends.b), c = mesh.GetVertex(tips.a), d = mesh.GetVertex(tips.b);
            Vector3d n = (a - c).Cross(b - c), m = (b - d).Cross(a - d);
            if (n.Length < 1e-12 || m.Length < 1e-12 || n.Normalized.Dot(m.Normalized) < 0.99999) continue;
            if ((a - c).Normalized.AngleD((b - c).Normalized) + (a - d).Normalized.AngleD((b - d).Normalized) <= 180.001) continue;
            // the two new triangles must look the same way as the old ones
            if ((d - c).Cross(b - c).Dot(n) <= 0 || (a - c).Cross(d - c).Dot(n) <= 0) continue;
            if (mesh.FlipEdge(e, out _) != MeshResult.Ok) continue;
            turned.Add(e);
            foreach (int next in new[] { t.a, t.b })
            {
                var sides = mesh.GetTriEdges(next);
                for (int k = 0; k < 3; k++) if (sides[k] != e) look.Enqueue(sides[k]);
            }
        }
        return turned;
    }

    /// <summary>Where a corner at this place moves, at most 1 long: broad humps with a finer grain on them.</summary>
    public static Vector3d Shift(Vector3d p)
    {
        var s = new Vector3d(One(p, 0), One(p, 37.2), One(p, 81.7));
        return s.Length > 1 ? s.Normalized : s;
        static double One(Vector3d p, double off) => 1.1 * Noise(p * 5.1 + off * Vector3d.One) + 0.7 * Noise(p * 12.7 + (off + 11.3) * Vector3d.One);
    }

    private static double Noise(Vector3d p)
    {
        int x = (int)Math.Floor(p.x), y = (int)Math.Floor(p.y), z = (int)Math.Floor(p.z);
        double u = Fade(p.x - x), v = Fade(p.y - y), w = Fade(p.z - z), sum = 0;
        for (int i = 0; i < 8; i++)
        {
            int a = i & 1, b = (i >> 1) & 1, c = i >> 2;
            sum += Chance(x + a, y + b, z + c) * (a == 1 ? u : 1 - u) * (b == 1 ? v : 1 - v) * (c == 1 ? w : 1 - w);
        }
        return sum;
        static double Fade(double t) => t * t * (3 - 2 * t);
        static double Chance(int a, int b, int c)
        {
            uint h = unchecked((uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2246822519u);
            h = unchecked((h ^ (h >> 13)) * 1274126177u);
            return ((h ^ (h >> 16)) & 0xffff) / 32767.5 - 1.0;
        }
    }
}
