using g3;
using g3.Clipper2;

namespace LanternLane.Core.Geometry;

/// <summary>
/// Small deterministic 2D polygon helpers built on top of geometry3Sharp primitives.
/// </summary>
public static class GeometryHelpers
{
    public static Polygon2d CreateRectCCW(double minX, double minY, double maxX, double maxY)
    {
        return new Polygon2d(new[]
        {
            new Vector2d(minX, minY),
            new Vector2d(maxX, minY),
            new Vector2d(maxX, maxY),
            new Vector2d(minX, maxY)
        });
    }

    public static Polygon2d CreateRectCW(double minX, double minY, double maxX, double maxY)
    {
        return new Polygon2d(new[]
        {
            new Vector2d(minX, minY),
            new Vector2d(minX, maxY),
            new Vector2d(maxX, maxY),
            new Vector2d(maxX, minY)
        });
    }

    public static GeneralPolygon2d ToGeneral(Polygon2d outer)
    {
        var copy = new Polygon2d(outer);
        if (copy.IsClockwise)
            copy.Reverse();
        return new GeneralPolygon2d(copy);
    }

    public static Polygon2d EnsureCCW(Polygon2d poly)
    {
        var copy = new Polygon2d(poly);
        if (copy.IsClockwise)
            copy.Reverse();
        return copy;
    }

    public static Polygon2d EnsureCW(Polygon2d poly)
    {
        var copy = new Polygon2d(poly);
        if (!copy.IsClockwise)
            copy.Reverse();
        return copy;
    }

    public static double SignedArea(Polygon2d poly) => poly.SignedArea;

    public static double TotalArea(IEnumerable<GeneralPolygon2d> polygons)
    {
        double area = 0;
        foreach (var gp in polygons)
        {
            area += Math.Abs(gp.Outer.SignedArea);
            foreach (var hole in gp.Holes)
                area -= Math.Abs(hole.SignedArea);
        }
        return area;
    }

    public static bool AllFinite(Polygon2d poly)
    {
        for (int i = 0; i < poly.VertexCount; i++)
        {
            Vector2d v = poly[i];
            if (!double.IsFinite(v.x) || !double.IsFinite(v.y))
                return false;
        }
        return true;
    }

    public static bool AllFinite(IEnumerable<GeneralPolygon2d> polygons)
    {
        foreach (var gp in polygons)
        {
            if (!AllFinite(gp.Outer))
                return false;
            foreach (var hole in gp.Holes)
            {
                if (!AllFinite(hole))
                    return false;
            }
        }
        return true;
    }

    public static bool Contains(GeneralPolygon2d gp, Vector2d pt)
    {
        if (!gp.Outer.Contains(pt))
            return false;
        foreach (var hole in gp.Holes)
        {
            if (hole.Contains(pt))
                return false;
        }
        return true;
    }

    public static bool Contains(IReadOnlyList<GeneralPolygon2d> polygons, Vector2d pt)
    {
        for (int i = 0; i < polygons.Count; i++)
        {
            if (Contains(polygons[i], pt))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Extracts all boundary edges of polygons as segments for visibility raycasting.
    /// Skips degenerate zero-length edges.
    /// </summary>
    public static List<(Vector2d A, Vector2d B)> ExtractSegments(IEnumerable<Polygon2d> polygons)
    {
        var segments = new List<(Vector2d A, Vector2d B)>();
        foreach (var poly in polygons)
        {
            int n = poly.VertexCount;
            if (n < 2) continue;
            for (int i = 0; i < n; i++)
            {
                Vector2d a = poly[i];
                Vector2d b = poly[(i + 1) % n];
                if (a.DistanceSquared(b) > 0)
                    segments.Add((a, b));
            }
        }
        return segments;
    }

    /// <summary>
    /// Scales a polygon uniformly around the origin by factor s (use powers of two for exact scaling).
    /// </summary>
    public static Polygon2d Scale(Polygon2d poly, double s)
    {
        var pts = new Vector2d[poly.VertexCount];
        for (int i = 0; i < poly.VertexCount; i++)
            pts[i] = new Vector2d(poly[i].x * s, poly[i].y * s);
        return new Polygon2d(pts);
    }

    public static GeneralPolygon2d Scale(GeneralPolygon2d gp, double s)
    {
        var res = new GeneralPolygon2d(Scale(gp.Outer, s));
        foreach (var hole in gp.Holes)
            res.AddHole(Scale(hole, s), bCheckContainment: false, bCheckOrientation: false);
        return res;
    }

    /// <summary>
    /// Deterministic polygon intersection via Clipper2Polygons using automatic power-of-two framing.
    /// </summary>
    public static Clipper2Result Intersect(
        IEnumerable<GeneralPolygon2d> subject,
        IEnumerable<GeneralPolygon2d> clip,
        Clipper2Options? options = null)
    {
        return Clipper2Polygons.Intersection(subject, clip, options ?? DefaultOptions());
    }

    /// <summary>
    /// Deterministic polygon difference via Clipper2Polygons using automatic power-of-two framing.
    /// </summary>
    public static Clipper2Result Subtract(
        IEnumerable<GeneralPolygon2d> subject,
        IEnumerable<GeneralPolygon2d> clip,
        Clipper2Options? options = null)
    {
        return Clipper2Polygons.Difference(subject, clip, options ?? DefaultOptions());
    }

    /// <summary>
    /// Deterministic polygon union via Clipper2Polygons using automatic power-of-two framing.
    /// </summary>
    public static Clipper2Result Union(
        IEnumerable<GeneralPolygon2d> subject,
        Clipper2Options? options = null)
    {
        return Clipper2Polygons.Union(subject, null, options ?? DefaultOptions());
    }

    public static Clipper2Options DefaultOptions() => new()
    {
        FillRule = FillRule.NonZero,
        PrecisionBits = 36
    };

    public static Vector2d NormalizeOrFallback(Vector2d dir, Vector2d fallback)
    {
        double lenSq = dir.LengthSquared;
        if (lenSq <= 1e-24 || !double.IsFinite(lenSq))
            return fallback;
        double inv = 1.0 / Math.Sqrt(lenSq);
        return new Vector2d(dir.x * inv, dir.y * inv);
    }

    public static Vector2d ClampInsideBounds(Vector2d pt, double minX, double minY, double maxX, double maxY)
    {
        return new Vector2d(
            Math.Clamp(pt.x, minX, maxX),
            Math.Clamp(pt.y, minY, maxY));
    }

    public static bool SegmentIntersectsCircle(Vector2d a, Vector2d b, Vector2d center, double radius)
    {
        Vector2d ab = b - a;
        double lenSq = ab.LengthSquared;
        double t = lenSq > 1e-24 ? Math.Clamp((center - a).Dot(ab) / lenSq, 0.0, 1.0) : 0.0;
        Vector2d closest = a + ab * t;
        return closest.DistanceSquared(center) <= radius * radius;
    }

    public static bool CircleOverlapsRect(Vector2d center, double radius, double minX, double minY, double maxX, double maxY)
    {
        double cx = Math.Clamp(center.x, minX, maxX);
        double cy = Math.Clamp(center.y, minY, maxY);
        double dx = center.x - cx;
        double dy = center.y - cy;
        return (dx * dx + dy * dy) < radius * radius;
    }

    public static Vector2d ResolveCircleOutOfRect(Vector2d center, double radius, double minX, double minY, double maxX, double maxY)
    {
        double cx = Math.Clamp(center.x, minX, maxX);
        double cy = Math.Clamp(center.y, minY, maxY);
        double dx = center.x - cx;
        double dy = center.y - cy;
        double distSq = dx * dx + dy * dy;
        if (distSq >= radius * radius)
            return center;

        if (distSq > 1e-18)
        {
            double dist = Math.Sqrt(distSq);
            double push = radius - dist;
            return new Vector2d(center.x + (dx / dist) * push, center.y + (dy / dist) * push);
        }

        // Center is inside rect: push out along nearest edge.
        double left = center.x - minX;
        double right = maxX - center.x;
        double bottom = center.y - minY;
        double top = maxY - center.y;
        double m = Math.Min(Math.Min(left, right), Math.Min(bottom, top));
        if (m == left) return new Vector2d(minX - radius, center.y);
        if (m == right) return new Vector2d(maxX + radius, center.y);
        if (m == bottom) return new Vector2d(center.x, minY - radius);
        return new Vector2d(center.x, maxY + radius);
    }
}
