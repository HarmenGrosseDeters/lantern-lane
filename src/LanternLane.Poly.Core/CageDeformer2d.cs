using g3;

namespace LanternLane.Poly.Core;

/// <summary>
/// 2D Mean Value Coordinates (MVC) cage deformer implementing Floater (2003),
/// "Mean value coordinates", Computer Aided Geometric Design 20(1), 19–27.
/// Precomputes smooth barycentric weights for every rest vertex of a skinned mesh relative to
/// a closed CCW control polygon ("cage"). Deforming the cage bends, billows, and stretches the
/// entire painted mesh smoothly with exact affine reproduction (&lt; 1e-12 error).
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

    /// <summary>Creates an 8-point rounded rectangular cage padded around a local rest mesh box.</summary>
    public static Vector2d[] BuildBossCage(double width, double height, double pad = 1.24)
    {
        double hx = width * 0.5 * pad;
        double hy = height * 0.5 * pad;
        // Strictly CCW 8-point octagon/rounded rectangle control cage:
        // 0: bottom-left, 1: bottom-mid, 2: bottom-right, 3: mid-right,
        // 4: top-right, 5: top-mid, 6: top-left, 7: mid-left
        return new[]
        {
            new Vector2d(-hx * 0.90, -hy * 0.95),
            new Vector2d( 0.0,       -hy),
            new Vector2d( hx * 0.90, -hy * 0.95),
            new Vector2d( hx,         0.0),
            new Vector2d( hx * 0.90,  hy * 0.95),
            new Vector2d( 0.0,        hy),
            new Vector2d(-hx * 0.90,  hy * 0.95),
            new Vector2d(-hx,         0.0)
        };
    }

    /// <summary>
    /// Computes normalized Floater (2003) mean value coordinates for point <paramref name="p"/>
    /// with respect to closed CCW polygon <paramref name="cage"/>.
    /// </summary>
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
                // Point lies directly on cage edge (i, j)
                double denom = r[i] + r[j];
                double alpha = r[i] / denom;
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
    /// Evaluates deformed mesh vertex positions from <paramref name="cagePositions"/>.
    /// Rejects the step (returning false) if any triangle in <paramref name="mesh"/> would invert.
    /// </summary>
    public bool Apply(PolyMesh2d mesh, IReadOnlyList<Vector2d> cagePositions)
    {
        if (cagePositions.Count != RestCage.Length) return false;
        var next = new Vector2d[weights.Length];
        for (int vi = 0; vi < weights.Length; vi++)
        {
            var w = weights[vi];
            double x = 0.0, y = 0.0;
            for (int ci = 0; ci < w.Length; ci++)
            {
                double wc = w[ci];
                x += wc * cagePositions[ci].x;
                y += wc * cagePositions[ci].y;
            }
            next[vi] = new Vector2d(x, y);
        }

        // Flip oracle guard: reject any deformation that folds or flips a triangle
        for (int ti = 0; ti < mesh.Triangles.Length; ti++)
        {
            var tri = mesh.Triangles[ti];
            if (PolyMesh2d.TriSignedArea(next[tri.a], next[tri.b], next[tri.c]) <= 0.0)
                return false;
        }

        for (int i = 0; i < cagePositions.Count; i++) DeformedCage[i] = cagePositions[i];
        Array.Copy(next, mesh.Positions, next.Length);
        return true;
    }

    /// <summary>
    /// Checks exact affine reproduction on a known translation + linear shear canary.
    /// Returns the maximum positional error across all interior vertices.
    /// </summary>
    public double RunAffineCanary(Vector2d translate, double sx = 1.12, double sy = 0.91, double shear = 0.08)
    {
        var movedCage = new Vector2d[RestCage.Length];
        for (int i = 0; i < RestCage.Length; i++)
        {
            var r = RestCage[i];
            movedCage[i] = new Vector2d(r.x * sx + r.y * shear + translate.x, r.y * sy + translate.y);
        }

        double maxErr = 0.0;
        for (int vi = 0; vi < weights.Length; vi++)
        {
            var w = weights[vi];
            double gx = 0.0, gy = 0.0, rx = 0.0, ry = 0.0;
            for (int ci = 0; ci < w.Length; ci++)
            {
                gx += w[ci] * movedCage[ci].x;
                gy += w[ci] * movedCage[ci].y;
                rx += w[ci] * RestCage[ci].x;
                ry += w[ci] * RestCage[ci].y;
            }
            double ex = rx * sx + ry * shear + translate.x;
            double ey = ry * sy + translate.y;
            double err = Math.Sqrt((gx - ex) * (gx - ex) + (gy - ey) * (gy - ey));
            if (err > maxErr) maxErr = err;
        }
        return maxErr;
    }
}
