using g3;

namespace LanternLane.Platformer.Core.Geometry;

/// <summary>
/// Wraps geometry3Sharp's BezierCurve2 (capes, grapple ropes, chandelier chains)
/// and ConvexHull2 (boss shield hulls &amp; debris collision envelopes).
/// </summary>
public static class CurveHelpers
{
    public static Vector2d[] SampleQuadraticBezier(Vector2d p0, Vector2d p1, Vector2d p2, int samples = 8)
    {
        var curve = new BezierCurve2(2, new[] { p0, p1, p2 });
        var pts = new Vector2d[samples + 1];
        for (int i = 0; i <= samples; i++)
        {
            double t = (double)i / samples;
            pts[i] = curve.SampleT(t);
        }
        return pts;
    }

    public static Vector2d[] ComputeConvexHull(IReadOnlyList<Vector2d> points)
    {
        if (points.Count < 3)
            return points.ToArray();

        var hull = new ConvexHull2(points.ToList(), 1e-6, QueryNumberType.QT_DOUBLE);
        if (hull.Dimension < 2 || hull.NumSimplices < 3)
            return Array.Empty<Vector2d>();

        Polygon2d poly = hull.GetHullPolygon();
        var verts = new Vector2d[poly.VertexCount];
        for (int i = 0; i < poly.VertexCount; i++)
            verts[i] = poly[i];
        return verts;
    }
}
