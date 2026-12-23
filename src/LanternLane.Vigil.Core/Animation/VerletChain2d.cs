using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Animation;

/// <summary>
/// Layer 2 secondary motion: deterministic Verlet chain for hunter cloaks, lantern chains,
/// iron anchor trap tethers, and ghost trailing tendrils, producing smooth tapered ribbon meshes
/// resampled via geometry3Sharp's <see cref="BezierCurve2"/>.
/// </summary>
public sealed class VerletChain2d
{
    public Vector2d[] Positions { get; }
    public Vector2d[] PrevPositions { get; }
    public double SegmentLength { get; }
    public double Damping { get; set; } = 0.90;
    public int ConstraintIterations { get; set; } = 6;

    public int NodeCount => Positions.Length;
    public Vector2d Tip => Positions[^1];

    public VerletChain2d(Vector2d start, Vector2d initialDir, int nodeCount, double segmentLength)
    {
        if (nodeCount < 2) throw new ArgumentOutOfRangeException(nameof(nodeCount));
        SegmentLength = segmentLength;
        Positions = new Vector2d[nodeCount];
        PrevPositions = new Vector2d[nodeCount];
        var d = initialDir.LengthSquared > 1e-12 ? initialDir.Normalized : new Vector2d(-1, 0);
        for (int i = 0; i < nodeCount; i++)
        {
            Positions[i] = start + d * (i * segmentLength);
            PrevPositions[i] = Positions[i];
        }
    }

    public void Reset(Vector2d start, Vector2d dir)
    {
        var d = dir.LengthSquared > 1e-12 ? dir.Normalized : new Vector2d(-1, 0);
        for (int i = 0; i < Positions.Length; i++)
        {
            Positions[i] = start + d * (i * SegmentLength);
            PrevPositions[i] = Positions[i];
        }
    }

    public void AddImpulse(Vector2d vel)
    {
        for (int i = 1; i < Positions.Length; i++)
            PrevPositions[i] = Positions[i] - vel;
    }

    public void Step(double dt, Vector2d pinStart, Vector2d externalAccel, Vector2d? pinEnd = null)
    {
        double dtSq = dt * dt;
        Positions[0] = pinStart;
        PrevPositions[0] = pinStart;

        int endFree = pinEnd.HasValue ? Positions.Length - 1 : Positions.Length;
        for (int i = 1; i < endFree; i++)
        {
            var cur = Positions[i];
            var vel = (cur - PrevPositions[i]) * Damping;
            PrevPositions[i] = cur;
            Positions[i] = cur + vel + externalAccel * dtSq;
        }

        if (pinEnd.HasValue)
        {
            Positions[^1] = pinEnd.Value;
            PrevPositions[^1] = pinEnd.Value;
        }

        for (int it = 0; it < ConstraintIterations; it++)
        {
            Positions[0] = pinStart;
            if (pinEnd.HasValue) Positions[^1] = pinEnd.Value;

            for (int i = 0; i < Positions.Length - 1; i++)
            {
                var a = Positions[i];
                var b = Positions[i + 1];
                var delta = b - a;
                double dist = delta.Length;
                if (dist < 1e-9) continue;
                double diff = (dist - SegmentLength) / dist;

                bool pinA = i == 0;
                bool pinB = pinEnd.HasValue && i + 1 == Positions.Length - 1;
                if (pinA && pinB) continue;
                if (pinA)
                    Positions[i + 1] -= delta * diff;
                else if (pinB)
                    Positions[i] += delta * diff;
                else
                {
                    var corr = delta * (diff * 0.5);
                    Positions[i] += corr;
                    Positions[i + 1] -= corr;
                }
            }
        }
    }

    /// <summary>
    /// Samples the chain smoothly (using <see cref="BezierCurve2"/> when 3+ nodes) and generates a
    /// tapered CCW triangle strip ribbon ready for Godot polygon rendering.
    /// </summary>
    public PolygonMesh2d BuildRibbonMesh(double widthStart, double widthEnd, int subdivisions = 10)
    {
        Vector2d[] spine;
        if (Positions.Length >= 3)
        {
            var bez = new BezierCurve2(Positions.Length - 1, Positions);
            spine = new Vector2d[subdivisions + 1];
            for (int i = 0; i <= subdivisions; i++)
                spine[i] = bez.GetPosition((double)i / subdivisions);
        }
        else
        {
            spine = new Vector2d[subdivisions + 1];
            for (int i = 0; i <= subdivisions; i++)
            {
                double u = (double)i / subdivisions;
                spine[i] = Positions[0] * (1.0 - u) + Positions[^1] * u;
            }
        }

        int n = spine.Length;
        // 3 verts per cross-section: left edge (dist=0), center spine (dist=1), right edge (dist=0)
        var verts = new Vector2d[n * 3];
        var edgeDist = new double[n * 3];
        for (int i = 0; i < n; i++)
        {
            double u = (double)i / Math.Max(1, n - 1);
            Vector2d tangent;
            if (i == 0) tangent = spine[1] - spine[0];
            else if (i == n - 1) tangent = spine[n - 1] - spine[n - 2];
            else tangent = spine[i + 1] - spine[i - 1];
            if (tangent.LengthSquared < 1e-12) tangent = new Vector2d(1, 0);
            else tangent.Normalize();

            var perp = new Vector2d(-tangent.y, tangent.x);
            double halfW = 0.5 * (widthStart * (1.0 - u) + widthEnd * u);

            int idx = i * 3;
            verts[idx] = spine[i] + perp * halfW;
            verts[idx + 1] = spine[i];
            verts[idx + 2] = spine[i] - perp * halfW;
            edgeDist[idx] = 0.0;
            edgeDist[idx + 1] = Math.Max(0.15, 1.0 - u * 0.4);
            edgeDist[idx + 2] = 0.0;
        }

        var tris = new Index3i[(n - 1) * 4];
        int ti = 0;
        for (int i = 0; i < n - 1; i++)
        {
            int a = i * 3;
            int b = (i + 1) * 3;
            // Left half quad
            tris[ti++] = EnsureCcw(verts, a, a + 1, b + 1);
            tris[ti++] = EnsureCcw(verts, a, b + 1, b);
            // Right half quad
            tris[ti++] = EnsureCcw(verts, a + 1, a + 2, b + 2);
            tris[ti++] = EnsureCcw(verts, a + 1, b + 2, b + 1);
        }

        // Closed CCW perimeter: right edge forward (0..n-1), left edge backward (n-1..0)
        var outline = new Vector2d[n * 2];
        for (int i = 0; i < n; i++)
            outline[i] = verts[i * 3 + 2];
        for (int i = 0; i < n; i++)
            outline[n + i] = verts[(n - 1 - i) * 3];

        return new PolygonMesh2d
        {
            RestPositions = (Vector2d[])verts.Clone(),
            Positions = verts,
            Triangles = tris,
            EdgeDistance = edgeDist,
            OuterContour = outline
        };
    }

    private static Index3i EnsureCcw(Vector2d[] v, int a, int b, int c) =>
        PolygonMesh2d.TriSignedArea(v[a], v[b], v[c]) >= 0.0
            ? new Index3i(a, b, c)
            : new Index3i(a, c, b);
}
