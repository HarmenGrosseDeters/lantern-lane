using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Animation;

/// <summary>
/// Layer 3A organic ghost deformation: Floater (2003) 2D Mean Value Coordinates (MVC) cage deformer
/// with exact flip-oracle protection so ghost bends, windup stretches, and parry recoils never
/// invert a triangle (< 0.05 ms per ghost, 100% deterministic).
/// </summary>
public sealed class CageDeformer2d
{
    public Vector2d[] RestCage { get; }
    public Vector2d[] DeformedCage { get; }
    private readonly double[][] weights;

    public int ControlCount => RestCage.Length;
    public int VertexCount => weights.Length;

    public CageDeformer2d(Vector2d[] restCage, Vector2d[] restVertices)
    {
        RestCage = (Vector2d[])restCage.Clone();
        DeformedCage = (Vector2d[])restCage.Clone();
        weights = new double[restVertices.Length][];
        for (int i = 0; i < restVertices.Length; i++)
            weights[i] = ComputeMeanValueWeights(RestCage, restVertices[i]);
    }

    /// <summary>Builds a padded 8-control-point CCW octagonal cage enclosing <paramref name="bounds"/>.</summary>
    public static Vector2d[] BuildOctagonCage(AxisAlignedBox2d bounds, double pad = 1.28)
    {
        var c = bounds.Center;
        double hx = Math.Max(0.25, bounds.Width * 0.5) * pad;
        double hy = Math.Max(0.25, bounds.Height * 0.5) * pad;
        return new[]
        {
            new Vector2d(c.x - hx * 0.90, c.y - hy * 0.94), // 0 bottom-left
            new Vector2d(c.x,             c.y - hy),        // 1 bottom-mid
            new Vector2d(c.x + hx * 0.90, c.y - hy * 0.94), // 2 bottom-right
            new Vector2d(c.x + hx,        c.y),             // 3 mid-right
            new Vector2d(c.x + hx * 0.90, c.y + hy * 0.94), // 4 top-right
            new Vector2d(c.x,             c.y + hy),        // 5 top-mid
            new Vector2d(c.x - hx * 0.90, c.y + hy * 0.94), // 6 top-left
            new Vector2d(c.x - hx,        c.y)              // 7 mid-left
        };
    }

    public static double[] ComputeMeanValueWeights(IReadOnlyList<Vector2d> cage, Vector2d p)
    {
        int k = cage.Count;
        var w = new double[k];
        var r = new double[k];
        var t = new double[k];
        const double eps = 1e-12;

        for (int i = 0; i < k; i++)
        {
            var s = cage[i] - p;
            r[i] = s.Length;
            if (r[i] < eps)
            {
                w[i] = 1.0;
                return w;
            }
        }

        for (int i = 0; i < k; i++)
        {
            int j = (i + 1) % k;
            var si = cage[i] - p;
            var sj = cage[j] - p;
            double cross = si.x * sj.y - si.y * sj.x;
            double dot = si.x * sj.x + si.y * sj.y;

            if (Math.Abs(cross) < eps && dot < 0.0)
            {
                double alpha = r[i] / (r[i] + r[j]);
                w[i] = 1.0 - alpha;
                w[j] = alpha;
                return w;
            }

            double angle = Math.Atan2(cross, dot);
            t[i] = Math.Tan(0.5 * angle);
        }

        double sum = 0.0;
        for (int i = 0; i < k; i++)
        {
            int prev = (i - 1 + k) % k;
            double wi = (t[prev] + t[i]) / r[i];
            w[i] = wi;
            sum += wi;
        }

        if (Math.Abs(sum) > eps)
        {
            double inv = 1.0 / sum;
            for (int i = 0; i < k; i++) w[i] *= inv;
        }
        return w;
    }

    /// <summary>
    /// Evaluates world-transformed deformed vertices from local <paramref name="localCage"/>,
    /// rotated by <paramref name="facingAngle"/> and translated to <paramref name="worldCenter"/>.
    /// Flip oracle guarantees zero inverted triangles.
    /// </summary>
    public bool ApplyWorld(
        PolygonMesh2d mesh,
        IReadOnlyList<Vector2d> localCage,
        Vector2d worldCenter,
        double facingAngle)
    {
        if (localCage.Count != RestCage.Length) return false;
        var nextLocal = new Vector2d[weights.Length];
        for (int vi = 0; vi < weights.Length; vi++)
        {
            var w = weights[vi];
            double x = 0.0, y = 0.0;
            for (int ci = 0; ci < w.Length; ci++)
            {
                double wc = w[ci];
                x += wc * localCage[ci].x;
                y += wc * localCage[ci].y;
            }
            nextLocal[vi] = new Vector2d(x, y);
        }

        for (int ti = 0; ti < mesh.Triangles.Length; ti++)
        {
            var tri = mesh.Triangles[ti];
            if (PolygonMesh2d.TriSignedArea(nextLocal[tri.a], nextLocal[tri.b], nextLocal[tri.c]) <= 0.0)
                return false;
        }

        double cos = Math.Cos(facingAngle);
        double sin = Math.Sin(facingAngle);
        for (int i = 0; i < localCage.Count; i++)
        {
            var p = localCage[i];
            DeformedCage[i] = new Vector2d(
                worldCenter.x + p.x * cos - p.y * sin,
                worldCenter.y + p.x * sin + p.y * cos);
        }
        for (int vi = 0; vi < nextLocal.Length; vi++)
        {
            var p = nextLocal[vi];
            mesh.Positions[vi] = new Vector2d(
                worldCenter.x + p.x * cos - p.y * sin,
                worldCenter.y + p.x * sin + p.y * cos);
        }
        return true;
    }

    /// <summary>
    /// Computes an animated 8-point local cage pose for a floating ghost (breathing, windup pullback,
    /// strike lunge stretch, stagger recoil, ethereal billow).
    /// </summary>
    public Vector2d[] BuildGhostPoseCage(
        double phase,
        double windupFactor,
        double strikeFactor,
        double staggerFactor,
        double moveSpeed)
    {
        var c = (Vector2d[])RestCage.Clone();
        double breathe = Math.Sin(phase * 3.1) * 0.055;
        double billow = Math.Sin(phase * 4.7) * 0.09;
        double sway = Math.Cos(phase * 2.4) * 0.06;

        // Stretch/squash factors bounded conservatively to preserve strictly positive Jacobian
        double sx = 1.0 + breathe - windupFactor * 0.16 + strikeFactor * 0.24 - staggerFactor * 0.14;
        double sy = 1.0 - breathe * 0.6 + windupFactor * 0.14 - strikeFactor * 0.14 + staggerFactor * 0.12;
        double leanX = -windupFactor * 0.22 + strikeFactor * 0.30 - staggerFactor * 0.24 + Math.Clamp(moveSpeed * 0.03, 0.0, 0.16);

        for (int i = 0; i < c.Length; i++)
        {
            var r = RestCage[i];
            double x = r.x * sx;
            double y = r.y * sy;
            // Upper crown tilts forward/back; trailing hem (y < 0) billows organically
            if (r.y > 0.1)
                x += leanX + sway;
            else if (r.y < -0.1)
                x += billow * (i == 1 ? 1.2 : 0.8) - Math.Clamp(moveSpeed * 0.04, 0.0, 0.18);
            c[i] = new Vector2d(x, y);
        }
        return c;
    }
}

/// <summary>
/// Layer 3B ectoplasmic soft-body deformer: Verlet edge springs + area pressure conservation +
/// anchor attraction toward entity position with exact flip-oracle rollback.
/// </summary>
public sealed class SoftBlobBody2d
{
    public PolygonMesh2d Mesh { get; }
    private readonly Vector2d[] prevPos;
    private readonly (int A, int B, double RestLen)[] springs;
    private readonly double restArea;

    public SoftBlobBody2d(PolygonMesh2d mesh, Vector2d initialWorldPos)
    {
        Mesh = mesh;
        prevPos = new Vector2d[mesh.VertexCount];
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            Mesh.Positions[i] = mesh.RestPositions[i] + initialWorldPos;
            prevPos[i] = Mesh.Positions[i];
        }
        restArea = Math.Abs(mesh.RestSignedArea());

        var edgeSet = new HashSet<(int, int)>();
        var list = new List<(int, int, double)>();
        foreach (var t in mesh.Triangles)
        {
            void Add(int a, int b)
            {
                var k = a < b ? (a, b) : (b, a);
                if (edgeSet.Add(k))
                    list.Add((k.Item1, k.Item2, (mesh.RestPositions[k.Item1] - mesh.RestPositions[k.Item2]).Length));
            }
            Add(t.a, t.b); Add(t.b, t.c); Add(t.c, t.a);
        }
        springs = list.ToArray();
    }

    public void Impulse(Vector2d vel)
    {
        for (int i = 0; i < Mesh.VertexCount; i++)
            prevPos[i] = Mesh.Positions[i] - vel;
    }

    public void Step(double dt, Vector2d worldCenter, double facingAngle, double squash = 0.0)
    {
        var backupPos = (Vector2d[])Mesh.Positions.Clone();
        var backupPrev = (Vector2d[])prevPos.Clone();

        double cos = Math.Cos(facingAngle);
        double sin = Math.Sin(facingAngle);
        double sx = 1.0 + squash * 0.22;
        double sy = 1.0 - squash * 0.16;

        for (int i = 0; i < Mesh.VertexCount; i++)
        {
            var r = Mesh.RestPositions[i];
            var target = new Vector2d(
                worldCenter.x + (r.x * sx) * cos - (r.y * sy) * sin,
                worldCenter.y + (r.x * sx) * sin + (r.y * sy) * cos);

            var p = Mesh.Positions[i];
            var vel = (p - prevPos[i]) * 0.84;
            prevPos[i] = p;
            // Soft spring pull toward rotating rest shape gives organic lag + wobble
            var pull = (target - p) * Math.Min(0.45, dt * 16.0);
            Mesh.Positions[i] = p + vel + pull;
        }

        for (int it = 0; it < 4; it++)
        {
            for (int k = 0; k < springs.Length; k++)
            {
                var (a, b, restLen) = springs[k];
                var d = Mesh.Positions[b] - Mesh.Positions[a];
                double len = d.Length;
                if (len < 1e-9) continue;
                var corr = d * ((len - restLen) / len * 0.40);
                Mesh.Positions[a] += corr;
                Mesh.Positions[b] -= corr;
            }

            double curArea = Math.Abs(Mesh.SignedArea());
            if (restArea > 1e-9 && curArea > 1e-9)
            {
                double err = (restArea - curArea) / restArea;
                double push = Math.Clamp(err * 0.18, -0.025, 0.025);
                for (int i = 0; i < Mesh.BoundaryEdges.Length; i++)
                {
                    var be = Mesh.BoundaryEdges[i];
                    var e = Mesh.Positions[be.B] - Mesh.Positions[be.A];
                    var n = new Vector2d(e.y, -e.x);
                    if (n.LengthSquared > 1e-12) n.Normalize();
                    Mesh.Positions[be.A] += n * push;
                    Mesh.Positions[be.B] += n * push;
                }
            }
        }

        if (Mesh.CountFlippedTriangles() > 0)
        {
            Array.Copy(backupPos, Mesh.Positions, backupPos.Length);
            Array.Copy(backupPrev, prevPos, backupPrev.Length);
        }
    }
}
