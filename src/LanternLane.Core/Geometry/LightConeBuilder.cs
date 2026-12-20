using g3;
using g3.Clipper2;

namespace LanternLane.Core.Geometry;

/// <summary>
/// Builds flashlight (and future UV/reflected) light cones clipped against walls and tall furniture
/// using Clipper2Polygons booleans.
/// </summary>
public static class LightConeBuilder
{
    public const int DefaultArcSegments = 24;

    /// <summary>
    /// Builds the raw unobstructed flashlight sector polygon centered at <paramref name="origin"/>.
    /// </summary>
    public static Polygon2d BuildRawCone(
        Vector2d origin,
        Vector2d direction,
        double range,
        double halfAngleRadians,
        int arcSegments = DefaultArcSegments)
    {
        if (range <= 0 || halfAngleRadians <= 0 || arcSegments < 2)
            return new Polygon2d();

        Vector2d fwd = GeometryHelpers.NormalizeOrFallback(direction, Vector2d.AxisX);
        double baseAngle = Math.Atan2(fwd.y, fwd.x);
        double clampedHalf = Math.Min(halfAngleRadians, Math.PI * 0.999);

        var verts = new List<Vector2d>(arcSegments + 2) { origin };
        for (int i = 0; i <= arcSegments; i++)
        {
            double frac = (double)i / arcSegments;
            double ang = baseAngle - clampedHalf + (2.0 * clampedHalf) * frac;
            verts.Add(new Vector2d(
                origin.x + Math.Cos(ang) * range,
                origin.y + Math.Sin(ang) * range));
        }

        var poly = new Polygon2d(verts);
        if (poly.IsClockwise)
            poly.Reverse();
        return poly;
    }

    /// <summary>
    /// Computes the clipped light cone: intersects the raw sector with the origin visibility polygon
    /// (so walls cast true shadows behind them) and subtracts opaque occluder interiors via Clipper2Polygons.
    /// </summary>
    public static List<GeneralPolygon2d> ComputeClippedCone(
        Vector2d origin,
        Vector2d direction,
        double range,
        double halfAngleRadians,
        IReadOnlyList<Polygon2d> occluders,
        bool enabled = true,
        int arcSegments = DefaultArcSegments,
        Clipper2Options? options = null)
    {
        if (!enabled || range <= 0 || halfAngleRadians <= 0)
            return new List<GeneralPolygon2d>();

        Polygon2d rawCone = BuildRawCone(origin, direction, range, halfAngleRadians, arcSegments);
        if (rawCone.VertexCount < 3)
            return new List<GeneralPolygon2d>();

        // Visibility from the light source ensures true hard shadows behind walls and tall furniture.
        Polygon2d vis = VisibilityPolygon2d.Compute(origin, occluders, range * 1.15);
        if (vis.VertexCount < 3)
            return new List<GeneralPolygon2d>();

        Clipper2Options opts = options ?? GeometryHelpers.DefaultOptions();
        Clipper2Result lit = GeometryHelpers.Intersect(
            new[] { GeometryHelpers.ToGeneral(rawCone) },
            new[] { GeometryHelpers.ToGeneral(vis) },
            opts);

        if (!lit.Ok || lit.Polygons.Count == 0)
            return new List<GeneralPolygon2d>();

        if (occluders.Count == 0)
            return lit.Polygons;

        var occluderGenerals = new List<GeneralPolygon2d>(occluders.Count);
        for (int i = 0; i < occluders.Count; i++)
        {
            if (occluders[i].VertexCount >= 3)
                occluderGenerals.Add(GeometryHelpers.ToGeneral(occluders[i]));
        }

        if (occluderGenerals.Count == 0)
            return lit.Polygons;

        Clipper2Result clipped = GeometryHelpers.Subtract(lit.Polygons, occluderGenerals, opts);
        return clipped.Ok ? clipped.Polygons : lit.Polygons;
    }

    public static bool IsPointLit(IReadOnlyList<GeneralPolygon2d> lightPolygons, Vector2d pt)
    {
        return GeometryHelpers.Contains(lightPolygons, pt);
    }
}
