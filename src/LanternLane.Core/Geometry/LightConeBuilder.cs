using g3;
using g3.Clipper2;

namespace LanternLane.Core.Geometry;

public sealed record MirrorSegment(string Id, Vector2d A, Vector2d B, Vector2d Normal)
{
    public Vector2d Center => (A + B) * 0.5;
}

public sealed record ReflectedLightResult(
    List<GeneralPolygon2d> Primary,
    List<GeneralPolygon2d> Reflected);

/// <summary>
/// Builds flashlight and UV light cones clipped against walls and tall furniture
/// using Clipper2Polygons booleans, with optional mirror polygon reflection around corners.
/// </summary>
public static class LightConeBuilder
{
    public const int DefaultArcSegments = 24;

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

    /// <summary>
    /// Computes the primary clipped cone and reflects beams off any mirror facing the light origin
    /// (polygon reflection around the mirror normal, clipped via Clipper2Polygons).
    /// </summary>
    public static ReflectedLightResult ComputeConeWithReflections(
        Vector2d origin,
        Vector2d direction,
        double range,
        double halfAngleRadians,
        IReadOnlyList<Polygon2d> occluders,
        IReadOnlyList<MirrorSegment> mirrors,
        bool enabled = true,
        double bounceRangeFactor = 0.72,
        Clipper2Options? options = null)
    {
        List<GeneralPolygon2d> primary = ComputeClippedCone(
            origin, direction, range, halfAngleRadians, occluders, enabled, DefaultArcSegments, options);
        var reflected = new List<GeneralPolygon2d>();

        if (!enabled || primary.Count == 0 || mirrors.Count == 0)
            return new ReflectedLightResult(primary, reflected);

        Clipper2Options opts = options ?? GeometryHelpers.DefaultOptions();
        var occluderGenerals = occluders
            .Where(o => o.VertexCount >= 3)
            .Select(GeometryHelpers.ToGeneral)
            .ToList();

        for (int m = 0; m < mirrors.Count; m++)
        {
            MirrorSegment mir = mirrors[m];
            Vector2d n = GeometryHelpers.NormalizeOrFallback(mir.Normal, Vector2d.AxisX);

            // Light must hit the front (reflective) side of the mirror.
            Vector2d toOrigin = origin - mir.Center;
            double sideDist = toOrigin.Dot(n);
            if (sideDist <= 0.05)
                continue;

            // Sample lit contact span along the mirror segment.
            const int samples = 8;
            bool anyHit = false;
            Vector2d hitMin = mir.B;
            Vector2d hitMax = mir.A;
            double minT = 1.0, maxT = 0.0;
            for (int s = 0; s <= samples; s++)
            {
                double t = (double)s / samples;
                Vector2d pt = mir.A + (mir.B - mir.A) * t + n * 0.05;
                if (IsPointLit(primary, pt))
                {
                    anyHit = true;
                    if (t < minT) { minT = t; hitMin = mir.A + (mir.B - mir.A) * t; }
                    if (t > maxT) { maxT = t; hitMax = mir.A + (mir.B - mir.A) * t; }
                }
            }

            if (!anyHit) continue;
            if (maxT - minT < 0.08)
            {
                // Ensure a minimum crisp reflected wedge width if a narrow edge catches the beam.
                double mid = (minT + maxT) * 0.5;
                hitMin = mir.A + (mir.B - mir.A) * Math.Clamp(mid - 0.12, 0.0, 1.0);
                hitMax = mir.A + (mir.B - mir.A) * Math.Clamp(mid + 0.12, 0.0, 1.0);
            }

            // Virtual mirrored origin behind the mirror plane: O' = O - 2 * ((O - P) . n) * n.
            Vector2d reflOrigin = origin - n * (2.0 * sideDist);
            double bounceRange = range * bounceRangeFactor;
            Vector2d dirA = GeometryHelpers.NormalizeOrFallback(hitMin - reflOrigin, n);
            Vector2d dirB = GeometryHelpers.NormalizeOrFallback(hitMax - reflOrigin, n);
            Vector2d farA = hitMin + dirA * bounceRange;
            Vector2d farB = hitMax + dirB * bounceRange;

            // Build the reflected trapezoid wedge starting right on the front face of the mirror.
            var wedge = new Polygon2d(new[]
            {
                hitMin + n * 0.02,
                hitMax + n * 0.02,
                farB,
                farA
            });
            if (wedge.IsClockwise)
                wedge.Reverse();

            // Clip reflected beam using visibility from the mirror midpoint so walls behind the bend still cast shadows.
            Vector2d visOrigin = (hitMin + hitMax) * 0.5 + n * 0.06;
            Polygon2d vis = VisibilityPolygon2d.Compute(visOrigin, occluders, bounceRange * 1.25);
            if (vis.VertexCount < 3)
                continue;

            Clipper2Result litBounce = GeometryHelpers.Intersect(
                new[] { GeometryHelpers.ToGeneral(wedge) },
                new[] { GeometryHelpers.ToGeneral(vis) },
                opts);
            if (!litBounce.Ok || litBounce.Polygons.Count == 0)
                continue;

            if (occluderGenerals.Count > 0)
            {
                Clipper2Result clipped = GeometryHelpers.Subtract(litBounce.Polygons, occluderGenerals, opts);
                if (clipped.Ok && clipped.Polygons.Count > 0)
                    reflected.AddRange(clipped.Polygons);
                else
                    reflected.AddRange(litBounce.Polygons);
            }
            else
            {
                reflected.AddRange(litBounce.Polygons);
            }
        }

        return new ReflectedLightResult(primary, reflected);
    }

    public static bool IsPointLit(IReadOnlyList<GeneralPolygon2d> lightPolygons, Vector2d pt)
    {
        return GeometryHelpers.Contains(lightPolygons, pt);
    }
}
