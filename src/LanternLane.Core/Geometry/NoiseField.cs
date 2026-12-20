using g3;

namespace LanternLane.Core.Geometry;

/// <summary>
/// Builds wall-damped noise polygons for sneaking, running, and the Music Box lure.
/// Each wall segment crossed reduces the effective reach by WallDampingFactor.
/// </summary>
public static class NoiseField
{
    public const double SneakRadius = 1.6;
    public const double WalkRadius = 3.2;
    public const double RunRadius = 6.2;
    public const double MusicBoxRadius = 9.0;
    public const double DefaultWallDamping = 0.58;

    public static Polygon2d BuildNoisePolygon(
        Vector2d origin,
        double baseRadius,
        IReadOnlyList<Polygon2d> wallOccluders,
        int rayCount = 48,
        double wallDamping = DefaultWallDamping)
    {
        if (baseRadius <= 0 || rayCount < 8)
            return new Polygon2d();

        var segments = GeometryHelpers.ExtractSegments(wallOccluders);
        var verts = new Vector2d[rayCount];

        for (int i = 0; i < rayCount; i++)
        {
            double ang = (2.0 * Math.PI * i) / rayCount;
            var dir = new Vector2d(Math.Cos(ang), Math.Sin(ang));

            // Collect all wall hit distances along this ray up to baseRadius.
            var hits = new List<double>();
            for (int s = 0; s < segments.Count; s++)
            {
                if (RaySegmentHit(origin, dir, segments[s].A, segments[s].B, out double t) && t > 1e-6 && t <= baseRadius)
                    hits.Add(t);
            }
            hits.Sort();

            // Count distinct walls (enter/exit faces of one thin wall share a pair within ~0.55m).
            double remainingEnergy = baseRadius;
            double prevT = 0.0;
            double reach = baseRadius;
            double lastWallEntry = -10.0;

            for (int h = 0; h < hits.Count; h++)
            {
                double t = hits[h];
                double distStep = t - prevT;
                if (distStep >= remainingEnergy)
                {
                    reach = prevT + remainingEnergy;
                    remainingEnergy = 0;
                    break;
                }

                remainingEnergy -= distStep;
                prevT = t;

                if (t - lastWallEntry > 0.52)
                {
                    remainingEnergy *= wallDamping;
                    lastWallEntry = t;
                }
            }

            if (remainingEnergy > 0)
                reach = prevT + remainingEnergy;

            reach = Math.Clamp(reach, 0.2, baseRadius);
            verts[i] = new Vector2d(origin.x + dir.x * reach, origin.y + dir.y * reach);
        }

        var poly = new Polygon2d(verts);
        if (poly.IsClockwise)
            poly.Reverse();
        return poly;
    }

    public static bool IsHeard(Polygon2d noisePolygon, Vector2d listenerPos)
    {
        return noisePolygon.VertexCount >= 3 && noisePolygon.Contains(listenerPos);
    }

    private static bool RaySegmentHit(Vector2d origin, Vector2d dir, Vector2d a, Vector2d b, out double t)
    {
        t = double.PositiveInfinity;
        Vector2d ab = b - a;
        double denom = dir.x * ab.y - dir.y * ab.x;
        if (Math.Abs(denom) < 1e-14)
            return false;
        Vector2d ao = a - origin;
        double u = (ao.x * dir.y - ao.y * dir.x) / denom;
        if (u < 0 || u > 1)
            return false;
        double hitT = (ao.x * ab.y - ao.y * ab.x) / denom;
        if (hitT < 0)
            return false;
        t = hitT;
        return true;
    }
}
