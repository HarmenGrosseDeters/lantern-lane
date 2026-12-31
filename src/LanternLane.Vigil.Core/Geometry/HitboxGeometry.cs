using g3;

namespace LanternLane.Vigil.Core.Geometry;

public sealed record WeaponSmearPolygon(
    Polygon2d Polygon,
    Vector2d[] InnerArc,
    Vector2d[] OuterArc,
    double Alpha);

/// <summary>
/// Exact 2D combat hitbox, weapon smear ribbon (<see cref="BezierCurve2"/>), parry arc clash,
/// and near-miss dodge proximity queries powered by geometry3Sharp.
/// The rendered curved weapon smear polygon IS the exact active strike hitbox!
/// </summary>
public static class HitboxGeometry
{
    /// <summary>
    /// Builds a smooth curved weapon smear ribbon along a <see cref="BezierCurve2"/> arc from
    /// <paramref name="startAngle"/> to <paramref name="endAngle"/> around <paramref name="origin"/>.
    /// </summary>
    public static WeaponSmearPolygon BuildArcSmear(
        Vector2d origin,
        double startAngle,
        double endAngle,
        double innerRadius,
        double outerRadius,
        double alpha,
        int samples = 10)
    {
        double midAngle = 0.5 * (startAngle + endAngle);
        double sweep = Math.Abs(endAngle - startAngle);
        // Quadratic Bezier bulge factor so the curve closely follows the circular blade arc
        double bulge = 1.0 / Math.Max(0.45, Math.Cos(sweep * 0.5));
        bulge = Math.Min(bulge, 1.45);

        Vector2d Pt(double r, double a) => new(origin.x + Math.Cos(a) * r, origin.y + Math.Sin(a) * r);

        var outerBez = new BezierCurve2(2, new[]
        {
            Pt(outerRadius, startAngle),
            Pt(outerRadius * bulge, midAngle),
            Pt(outerRadius, endAngle)
        });

        var innerBez = new BezierCurve2(2, new[]
        {
            Pt(innerRadius, startAngle),
            Pt(innerRadius * bulge, midAngle),
            Pt(innerRadius, endAngle)
        });

        var outerPts = new Vector2d[samples + 1];
        var innerPts = new Vector2d[samples + 1];
        for (int i = 0; i <= samples; i++)
        {
            double u = (double)i / samples;
            outerPts[i] = outerBez.GetPosition(u);
            innerPts[i] = innerBez.GetPosition(u);
        }

        var ring = new Vector2d[(samples + 1) * 2];
        for (int i = 0; i <= samples; i++)
            ring[i] = outerPts[i];
        for (int i = 0; i <= samples; i++)
            ring[samples + 1 + i] = innerPts[samples - i];

        var poly = new Polygon2d(ring);
        if (poly.SignedArea < 0.0) poly.Reverse();
        return new WeaponSmearPolygon(poly, innerPts, outerPts, alpha);
    }

    /// <summary>Builds a forward thrust/lunge spear-polygon hitbox for lunge attacks and ripostes.</summary>
    public static WeaponSmearPolygon BuildThrustSmear(
        Vector2d origin,
        Vector2d dir,
        double startDist,
        double endDist,
        double halfWidth,
        double alpha)
    {
        var d = dir.LengthSquared > 1e-12 ? dir.Normalized : new Vector2d(1, 0);
        var perp = new Vector2d(-d.y, d.x);
        var p0 = origin + d * startDist;
        var pMid = origin + d * (startDist + (endDist - startDist) * 0.65);
        var tip = origin + d * endDist;

        var outer = new[] { p0 + perp * (halfWidth * 0.45), pMid + perp * halfWidth, tip };
        var inner = new[] { p0 - perp * (halfWidth * 0.45), pMid - perp * halfWidth, tip };
        var ring = new[]
        {
            outer[0], outer[1], tip, inner[1], inner[0]
        };
        var poly = new Polygon2d(ring);
        if (poly.SignedArea < 0.0) poly.Reverse();
        return new WeaponSmearPolygon(poly, inner, outer, alpha);
    }

    /// <summary>Exact circle-vs-polygon overlap test using containment + exact segment distance.</summary>
    public static bool CircleIntersectsPolygon(Vector2d center, double radius, Polygon2d poly)
    {
        if (poly.VertexCount < 3) return false;
        if (poly.Contains(center)) return true;
        double rSq = radius * radius;
        int n = poly.VertexCount;
        for (int i = 0; i < n; i++)
        {
            var seg = new Segment2d(poly[i], poly[(i + 1) % n]);
            if (seg.DistanceSquared(center) <= rSq) return true;
        }
        return false;
    }

    /// <summary>Exact minimum distance from a point to a polygon boundary (0 if inside).</summary>
    public static double DistancePointToPolygon(Vector2d p, Polygon2d poly)
    {
        if (poly.VertexCount < 3) return double.PositiveInfinity;
        if (poly.Contains(p)) return 0.0;
        double bestSq = double.PositiveInfinity;
        int n = poly.VertexCount;
        for (int i = 0; i < n; i++)
        {
            var seg = new Segment2d(poly[i], poly[(i + 1) % n]);
            double dSq = seg.DistanceSquared(p);
            if (dSq < bestSq) bestSq = dSq;
        }
        return Math.Sqrt(bestSq);
    }

    /// <summary>Exact polygon-vs-polygon intersection check (containment or exact segment crossing).</summary>
    public static bool PolygonsIntersect(Polygon2d a, Polygon2d b)
    {
        if (a.VertexCount < 3 || b.VertexCount < 3) return false;
        if (!a.Bounds.Intersects(b.Bounds)) return false;
        if (a.Contains(b[0]) || b.Contains(a[0])) return true;

        int na = a.VertexCount, nb = b.VertexCount;
        for (int i = 0; i < na; i++)
        {
            var sa = new Segment2d(a[i], a[(i + 1) % na]);
            for (int j = 0; j < nb; j++)
            {
                var sb = new Segment2d(b[j], b[(j + 1) % nb]);
                var intr = new IntrSegment2Segment2(sa, sb);
                intr.Find();
                if (intr.Quantity > 0) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Checks whether the player's parry stance faces an incoming attacker (generous front hemisphere of 150°
    /// so parries feel crisp and fair in top-down combat).
    /// </summary>
    public static bool IsWithinParryArc(Vector2d playerPos, Vector2d playerAimDir, Vector2d attackerPos, double halfArcDeg = 78.0)
    {
        var toAttacker = attackerPos - playerPos;
        if (toAttacker.LengthSquared < 1e-8) return true;
        toAttacker.Normalize();
        var aim = playerAimDir.LengthSquared > 1e-8 ? playerAimDir.Normalized : new Vector2d(1, 0);
        return aim.Dot(toAttacker) >= Math.Cos(halfArcDeg * Math.PI / 180.0);
    }
}
