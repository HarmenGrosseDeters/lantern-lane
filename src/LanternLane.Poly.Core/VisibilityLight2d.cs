using g3;

namespace LanternLane.Poly.Core;

public sealed record VisibilityFanResult(
    Vector2d Origin,
    double Radius,
    Vector2d[] Ring,
    double Area);

/// <summary>
/// Real-time 2D visibility polygon builder for dynamic lantern lighting and cast shadows.
/// Clips angular rays against carved ectoplasm walls, intact glass panes, and arena obstacles so
/// carving a gap literally lets golden light spill through!
/// </summary>
public static class VisibilityLight2d
{
    public static VisibilityFanResult Compute(
        Vector2d origin,
        double radius,
        IReadOnlyList<(Vector2d A, Vector2d B)> occluders,
        int baseSamples = 48)
    {
        var angles = new List<double>(baseSamples + occluders.Count * 6);
        double step = (Math.PI * 2.0) / baseSamples;
        for (int i = 0; i < baseSamples; i++)
            angles.Add(i * step);

        double maxR2 = radius * radius * 1.44;
        const double epsAngle = 2.5e-4;
        for (int i = 0; i < occluders.Count; i++)
        {
            var (a, b) = occluders[i];
            if ((a - origin).LengthSquared <= maxR2)
            {
                double ang = NormalizeAngle(Math.Atan2(a.y - origin.y, a.x - origin.x));
                angles.Add(NormalizeAngle(ang - epsAngle));
                angles.Add(ang);
                angles.Add(NormalizeAngle(ang + epsAngle));
            }
            if ((b - origin).LengthSquared <= maxR2)
            {
                double ang = NormalizeAngle(Math.Atan2(b.y - origin.y, b.x - origin.x));
                angles.Add(NormalizeAngle(ang - epsAngle));
                angles.Add(ang);
                angles.Add(NormalizeAngle(ang + epsAngle));
            }
        }

        angles.Sort();
        var unique = new List<double>(angles.Count);
        for (int i = 0; i < angles.Count; i++)
        {
            if (unique.Count == 0 || angles[i] - unique[unique.Count - 1] > 1e-5)
                unique.Add(angles[i]);
        }

        var ring = new Vector2d[unique.Count];
        for (int i = 0; i < unique.Count; i++)
        {
            double ang = unique[i];
            double dx = Math.Cos(ang);
            double dy = Math.Sin(ang);
            double bestT = radius;

            for (int si = 0; si < occluders.Count; si++)
            {
                var (a, b) = occluders[si];
                double sx = b.x - a.x;
                double sy = b.y - a.y;
                double denom = dx * sy - dy * sx;
                if (Math.Abs(denom) < 1e-11) continue;

                double qpx = a.x - origin.x;
                double qpy = a.y - origin.y;
                double t = (qpx * sy - qpy * sx) / denom;
                if (t <= 1e-5 || t >= bestT) continue;
                double u = (qpx * dy - qpy * dx) / denom;
                if (u >= -1e-6 && u <= 1.0 + 1e-6)
                    bestT = t;
            }
            ring[i] = new Vector2d(origin.x + dx * bestT, origin.y + dy * bestT);
        }

        double area = 0.0;
        for (int i = 0; i < ring.Length; i++)
        {
            var a = ring[i] - origin;
            var b = ring[(i + 1) % ring.Length] - origin;
            area += 0.5 * (a.x * b.y - a.y * b.x);
        }
        return new VisibilityFanResult(origin, radius, ring, Math.Abs(area));
    }

    public static void CollectSegments(PolyMesh2d mesh, List<(Vector2d A, Vector2d B)> dst)
    {
        for (int i = 0; i < mesh.BoundaryEdges.Length; i++)
        {
            var e = mesh.BoundaryEdges[i];
            dst.Add((mesh.Positions[e.A], mesh.Positions[e.B]));
        }
    }

    private static double NormalizeAngle(double a)
    {
        double twopi = Math.PI * 2.0;
        a %= twopi;
        if (a < 0.0) a += twopi;
        return a;
    }
}
