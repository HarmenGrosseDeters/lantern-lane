using g3;
using LanternLane.Platformer.Core.Simulation;

namespace LanternLane.Platformer.Core.Geometry;

public sealed record ShatterResult(
    ConstrainedMesh2 Mesh,
    List<GlassShard> Shards,
    double ExpectedArea,
    InvariantCheckResult Check);

/// <summary>
/// Real-time stained-glass window shatter powered by geometry3Sharp's ConstrainedDelaunayMesh2.
/// Places deterministic impact-biased interior vertices and verifies the resulting triangulation is watertight.
/// </summary>
public static class GlassShatterer
{
    // Fixed deterministic unit pattern offsets for crisp radial glass shards (binary-exact multiples of 1/16 where possible).
    private static readonly (double Dx, double Dy)[] InnerRing =
    {
        (0.25, 0.0), (0.125, 0.25), (-0.125, 0.25),
        (-0.25, 0.0), (-0.125, -0.25), (0.125, -0.25)
    };

    private static readonly (double Ux, double Uy)[] OuterSamples =
    {
        (0.1875, 0.1875), (0.8125, 0.1875), (0.8125, 0.8125), (0.1875, 0.8125),
        (0.5, 0.125), (0.5, 0.875), (0.125, 0.5), (0.875, 0.5)
    };

    public static ShatterResult ShatterPane(Rect2d pane, Vector2d impactWorld, double worldScale = 1.0, int seed = 14)
    {
        double w = pane.Width;
        double h = pane.Height;
        double expectedArea = w * h;

        // Clamp impact strictly inside the pane interior so we never collide with boundary edges.
        double ix = Math.Clamp(impactWorld.x, pane.MinX + w * 0.25, pane.MaxX - w * 0.25);
        double iy = Math.Clamp(impactWorld.y, pane.MinY + h * 0.25, pane.MaxY - h * 0.25);

        var input = new ConstrainedMesh2Input();
        // Outer CCW boundary (indices 0..3)
        input.Points.Add(new Vector2d(pane.MinX, pane.MinY));
        input.Points.Add(new Vector2d(pane.MaxX, pane.MinY));
        input.Points.Add(new Vector2d(pane.MaxX, pane.MaxY));
        input.Points.Add(new Vector2d(pane.MinX, pane.MaxY));
        input.Rings.Add(new Mesh2Ring(new[] { 0, 1, 2, 3 }, hole: false));

        // Add impact vertex & deterministic interior fracture vertices with minimum spacing guard.
        double minDistSq = (Math.Min(w, h) * 0.09) * (Math.Min(w, h) * 0.09);
        var added = new List<Vector2d>(16);

        void TryAddInterior(double px, double py)
        {
            if (px <= pane.MinX + w * 0.08 || px >= pane.MaxX - w * 0.08) return;
            if (py <= pane.MinY + h * 0.08 || py >= pane.MaxY - h * 0.08) return;
            for (int i = 0; i < added.Count; i++)
            {
                double dx = added[i].x - px;
                double dy = added[i].y - py;
                if (dx * dx + dy * dy < minDistSq) return;
            }
            added.Add(new Vector2d(px, py));
            input.Points.Add(new Vector2d(px, py));
        }

        TryAddInterior(ix, iy);
        for (int i = 0; i < InnerRing.Length; i++)
            TryAddInterior(ix + InnerRing[i].Dx * w, iy + InnerRing[i].Dy * h);
        for (int i = 0; i < OuterSamples.Length; i++)
            TryAddInterior(pane.MinX + OuterSamples[i].Ux * w, pane.MinY + OuterSamples[i].Uy * h);

        var cdt = new ConstrainedDelaunayMesh2 { ResolveCrossings = true };
        ConstrainedTriangulation2Result res = cdt.Compute(input);
        if (res.Status == Triangulation2Status.Failed || res.Mesh == null)
        {
            throw new InvalidOperationException(
                $"GlassShatterer CDT failed: {res.FailureKind} {res.FailureDetail}");
        }

        InvariantCheckResult check = PlatformerGeometryChecks.CheckWatertightShatter(res.Mesh, expectedArea, worldScale);

        var shards = new List<GlassShard>(res.Mesh.TriangleCount);
        var rng = new Random(seed);
        for (int t = 0; t < res.Mesh.TriangleCount; t++)
        {
            Index3i tri = res.Mesh.Triangles[t];
            Vector2d a = res.Mesh.Vertices[tri.a];
            Vector2d b = res.Mesh.Vertices[tri.b];
            Vector2d c = res.Mesh.Vertices[tri.c];
            double cx = (a.x + b.x + c.x) / 3.0;
            double cy = (a.y + b.y + c.y) / 3.0;
            double area = 0.5 * ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));

            double dx = cx - ix;
            double dy = cy - iy;
            double d = Math.Sqrt(dx * dx + dy * dy);
            double nx = d > 1e-9 * worldScale ? dx / d : 1.0;
            double ny = d > 1e-9 * worldScale ? dy / d : 0.0;
            double speed = (2.2 + (t % 5) * 0.625) * worldScale;
            double spinDir = (t % 2 == 0) ? 1.0 : -1.0;
            double spinMag = 1.5 + rng.Next(0, 4) * 0.75;

            shards.Add(new GlassShard
            {
                Id = t,
                Position = new Vector2d(cx, cy),
                Velocity = new Vector2d(nx * speed, ny * speed + 1.5 * worldScale),
                Angle = 0.0,
                AngularVelocity = spinDir * spinMag,
                LocalVerts = new[]
                {
                    new Vector2d(a.x - cx, a.y - cy),
                    new Vector2d(b.x - cx, b.y - cy),
                    new Vector2d(c.x - cx, c.y - cy)
                },
                Area = area
            });
        }

        return new ShatterResult(res.Mesh, shards, expectedArea, check);
    }
}
