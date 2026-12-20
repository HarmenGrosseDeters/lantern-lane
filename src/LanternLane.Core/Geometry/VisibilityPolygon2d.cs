using g3;
using g3.Clipper2;

namespace LanternLane.Core.Geometry;

/// <summary>
/// Deterministic 2D visibility polygon builder using geometry3Sharp primitives.
/// Produces a CCW Polygon2d of all points visible from an origin up to maxRange,
/// with optional hiding-spot cutout via Clipper2Polygons.Difference.
/// </summary>
public static class VisibilityPolygon2d
{
    private const double RayPerturb = 1e-7;
    private const double DedupRelEps = 1e-9;

    /// <summary>
    /// Computes the visibility polygon from <paramref name="origin"/> bounded by a square of half-size
    /// <paramref name="maxRange"/> and occluded by all edges of <paramref name="occluders"/>.
    /// </summary>
    public static Polygon2d Compute(
        Vector2d origin,
        IReadOnlyList<Polygon2d> occluders,
        double maxRange)
    {
        if (maxRange <= 0 || !double.IsFinite(maxRange) || !double.IsFinite(origin.x) || !double.IsFinite(origin.y))
            return new Polygon2d();

        var segments = GeometryHelpers.ExtractSegments(occluders);

        // Bounding square around origin so open rays always terminate cleanly and scale-invariantly.
        Polygon2d bounds = GeometryHelpers.CreateRectCCW(
            origin.x - maxRange, origin.y - maxRange,
            origin.x + maxRange, origin.y + maxRange);
        for (int i = 0; i < 4; i++)
            segments.Add((bounds[i], bounds[(i + 1) % 4]));

        // Also include 45-degree boundary corners? The square corners are already included below.
        // Build unique ray directions aimed at every segment endpoint (within bounds + small margin),
        // plus slight +/- perpendicular perturbations so rays peek past corners.
        double boxLimit = maxRange * 1.0001;
        var rays = new List<(double Angle, Vector2d Dir)>(segments.Count * 6);
        var seenEndpoints = new List<Vector2d>(segments.Count * 2);

        void AddEndpoint(Vector2d pt)
        {
            Vector2d d = pt - origin;
            double lenSq = d.LengthSquared;
            if (lenSq <= (maxRange * 1e-12) * (maxRange * 1e-12))
                return;
            if (Math.Abs(d.x) > boxLimit * 2.0 || Math.Abs(d.y) > boxLimit * 2.0)
                return;

            double invLen = 1.0 / Math.Sqrt(lenSq);
            Vector2d u = new(d.x * invLen, d.y * invLen);
            Vector2d perp = new(-u.y, u.x);

            AddRay(u);
            AddRay(GeometryHelpers.NormalizeOrFallback(u - perp * RayPerturb, u));
            AddRay(GeometryHelpers.NormalizeOrFallback(u + perp * RayPerturb, u));
        }

        void AddRay(Vector2d dir)
        {
            double angle = Math.Atan2(dir.y, dir.x);
            rays.Add((angle, dir));
        }

        double endpointTolSq = (maxRange * 1e-10) * (maxRange * 1e-10);
        for (int i = 0; i < segments.Count; i++)
        {
            Vector2d a = segments[i].A;
            Vector2d b = segments[i].B;
            if (TryMarkSeen(seenEndpoints, a, endpointTolSq))
                AddEndpoint(a);
            if (TryMarkSeen(seenEndpoints, b, endpointTolSq))
                AddEndpoint(b);
        }

        // Deterministic sort by angle (tie-break by direction components).
        rays.Sort((l, r) =>
        {
            int c = l.Angle.CompareTo(r.Angle);
            if (c != 0) return c;
            c = l.Dir.x.CompareTo(r.Dir.x);
            return c != 0 ? c : l.Dir.y.CompareTo(r.Dir.y);
        });

        var hits = new List<Vector2d>(rays.Count);
        double maxDist = maxRange * 1.4142135623730951 + maxRange * 1e-6; // diagonal of bounding square
        double prevAngle = double.NaN;

        for (int i = 0; i < rays.Count; i++)
        {
            // Skip nearly identical consecutive rays to keep polygons compact and clean.
            if (!double.IsNaN(prevAngle) && Math.Abs(rays[i].Angle - prevAngle) < 1e-11)
                continue;
            prevAngle = rays[i].Angle;

            Vector2d dir = rays[i].Dir;
            double bestT = maxDist;
            for (int s = 0; s < segments.Count; s++)
            {
                if (RaySegmentIntersect(origin, dir, segments[s].A, segments[s].B, out double t) && t < bestT)
                    bestT = t;
            }

            hits.Add(new Vector2d(origin.x + dir.x * bestT, origin.y + dir.y * bestT));
        }

        if (hits.Count < 3)
            return new Polygon2d();

        // Remove near-duplicate consecutive points.
        double dedupSq = (maxRange * DedupRelEps) * (maxRange * DedupRelEps);
        var cleaned = new List<Vector2d>(hits.Count);
        for (int i = 0; i < hits.Count; i++)
        {
            Vector2d p = hits[i];
            if (cleaned.Count == 0 || cleaned[^1].DistanceSquared(p) > dedupSq)
                cleaned.Add(p);
        }
        if (cleaned.Count > 1 && cleaned[^1].DistanceSquared(cleaned[0]) <= dedupSq)
            cleaned.RemoveAt(cleaned.Count - 1);

        if (cleaned.Count < 3)
            return new Polygon2d();

        var poly = new Polygon2d(cleaned);
        if (poly.IsClockwise)
            poly.Reverse();
        return poly;
    }

    /// <summary>
    /// Computes the ghost's visibility polygon and cuts out all active hiding spots via Clipper2Polygons.Difference,
    /// so players inside hiding spots are outside the sight shape even in direct line of sight.
    /// </summary>
    public static List<GeneralPolygon2d> ComputeWithHidingCutouts(
        Vector2d origin,
        IReadOnlyList<Polygon2d> occluders,
        IReadOnlyList<Polygon2d> hidingSpots,
        double maxRange,
        Clipper2Options? options = null)
    {
        Polygon2d raw = Compute(origin, occluders, maxRange);
        if (raw.VertexCount < 3)
            return new List<GeneralPolygon2d>();

        var subject = new[] { GeometryHelpers.ToGeneral(raw) };
        if (hidingSpots.Count == 0)
            return new List<GeneralPolygon2d>(subject);

        var clip = new List<GeneralPolygon2d>(hidingSpots.Count);
        for (int i = 0; i < hidingSpots.Count; i++)
        {
            if (hidingSpots[i].VertexCount >= 3)
                clip.Add(GeometryHelpers.ToGeneral(hidingSpots[i]));
        }

        if (clip.Count == 0)
            return new List<GeneralPolygon2d>(subject);

        Clipper2Result diff = GeometryHelpers.Subtract(subject, clip, options);
        return diff.Ok ? diff.Polygons : new List<GeneralPolygon2d>(subject);
    }

    /// <summary>
    /// Computes a directional ghost visibility polygon: intersects the occluded sight shape with the union of
    /// a forward-facing cone (<paramref name="fovHalfAngleRad"/>) and a close proximity aura (<paramref name="proximityRadius"/>),
    /// then cuts out all hiding spots via Clipper2Polygons.Difference so players can sneak behind the ghost!
    /// </summary>
    public static List<GeneralPolygon2d> ComputeDirectionalWithHidingCutouts(
        Vector2d origin,
        Vector2d forward,
        IReadOnlyList<Polygon2d> occluders,
        IReadOnlyList<Polygon2d> hidingSpots,
        double maxRange,
        double fovHalfAngleRad,
        double proximityRadius,
        Clipper2Options? options = null)
    {
        Polygon2d raw = Compute(origin, occluders, maxRange);
        if (raw.VertexCount < 3)
            return new List<GeneralPolygon2d>();

        Vector2d fwd = GeometryHelpers.NormalizeOrFallback(forward, Vector2d.AxisX);
        var maskParts = new List<GeneralPolygon2d>(2);

        if (fovHalfAngleRad > 0 && fovHalfAngleRad < Math.PI - 1e-4)
        {
            const int sectorSteps = 20;
            double sectorRadius = maxRange * 1.45;
            double baseAngle = Math.Atan2(fwd.y, fwd.x);
            var pts = new List<Vector2d>(sectorSteps + 2) { origin };
            for (int i = 0; i <= sectorSteps; i++)
            {
                double a = baseAngle - fovHalfAngleRad + (2.0 * fovHalfAngleRad * i) / sectorSteps;
                pts.Add(new Vector2d(origin.x + Math.Cos(a) * sectorRadius, origin.y + Math.Sin(a) * sectorRadius));
            }
            maskParts.Add(GeometryHelpers.ToGeneral(new Polygon2d(pts)));
        }

        if (proximityRadius > 0)
        {
            const int circleSteps = 16;
            var pts = new List<Vector2d>(circleSteps);
            for (int i = 0; i < circleSteps; i++)
            {
                double a = (2.0 * Math.PI * i) / circleSteps;
                pts.Add(new Vector2d(origin.x + Math.Cos(a) * proximityRadius, origin.y + Math.Sin(a) * proximityRadius));
            }
            maskParts.Add(GeometryHelpers.ToGeneral(new Polygon2d(pts)));
        }

        List<GeneralPolygon2d> subject;
        if (maskParts.Count > 0)
        {
            Clipper2Result clipped = GeometryHelpers.Intersect(new[] { GeometryHelpers.ToGeneral(raw) }, maskParts, options);
            subject = clipped.Ok && clipped.Polygons.Count > 0 ? clipped.Polygons : new List<GeneralPolygon2d>();
        }
        else
        {
            subject = new List<GeneralPolygon2d> { GeometryHelpers.ToGeneral(raw) };
        }

        if (subject.Count == 0 || hidingSpots.Count == 0)
            return subject;

        var clip = new List<GeneralPolygon2d>(hidingSpots.Count);
        for (int i = 0; i < hidingSpots.Count; i++)
        {
            if (hidingSpots[i].VertexCount >= 3)
                clip.Add(GeometryHelpers.ToGeneral(hidingSpots[i]));
        }

        if (clip.Count == 0)
            return subject;

        Clipper2Result diff = GeometryHelpers.Subtract(subject, clip, options);
        return diff.Ok ? diff.Polygons : subject;
    }

    private static bool TryMarkSeen(List<Vector2d> seen, Vector2d pt, double tolSq)
    {
        for (int i = 0; i < seen.Count; i++)
        {
            if (seen[i].DistanceSquared(pt) <= tolSq)
                return false;
        }
        seen.Add(pt);
        return true;
    }

    /// <summary>
    /// Exact ray (origin + t * dir, t >= 0) vs closed segment (a, b) intersection.
    /// </summary>
    private static bool RaySegmentIntersect(Vector2d origin, Vector2d dir, Vector2d a, Vector2d b, out double t)
    {
        t = double.PositiveInfinity;
        Vector2d ab = b - a;
        double denom = dir.x * ab.y - dir.y * ab.x;
        if (Math.Abs(denom) < 1e-14)
            return false;

        Vector2d ao = a - origin;
        double u = (ao.x * dir.y - ao.y * dir.x) / denom;
        if (u < -1e-11 || u > 1.0 + 1e-11)
            return false;

        double hitT = (ao.x * ab.y - ao.y * ab.x) / denom;
        if (hitT < -1e-11)
            return false;

        t = hitT < 0 ? 0 : hitT;
        return true;
    }
}
