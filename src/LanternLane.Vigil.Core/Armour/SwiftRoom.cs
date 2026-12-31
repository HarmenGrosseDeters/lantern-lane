using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Core.Armour;

/// <summary>The floor of the fight: an outline and pillars. Nobody walks through either, and no blade goes through a pillar.</summary>
public sealed class SwiftRoom(Polygon2d outer, IReadOnlyList<Polygon2d> pillars)
{
    public Polygon2d Outer => outer;
    public IReadOnlyList<Polygon2d> Pillars => pillars;

    /// <summary>The villa's entrance hall.</summary>
    public static SwiftRoom Hall()
    {
        var hall = EntranceHall.Room();
        return new SwiftRoom(hall.Outer, hall.Pillars.Select(p => p.Polygon.Outer).ToList());
    }

    /// <summary>The nearest place to this one where somebody of this radius can stand.</summary>
    public Vector2d Keep(Vector2d p, double radius)
    {
        for (int round = 0; round < 3; round++)
        {
            foreach (var pillar in pillars) p = Off(pillar, p, radius, inside: false);
            p = Off(outer, p, radius, inside: true);
        }
        return p;
    }

    private static Vector2d Off(Polygon2d ring, Vector2d p, double radius, bool inside)
    {
        bool stands = ring.Contains(p) == inside;
        // every edge that is too near pushes, so that two walls hold in a corner
        foreach (var edge in ring.SegmentItr())
        {
            var on = edge.NearestPoint(p);
            var away = p - on;
            double far = away.Length;
            if (!stands || far >= radius) continue;
            p = on + (far > 1e-9 ? away / far : edge.Direction.Perp) * radius;
        }
        if (stands) return p;
        // on the wrong side: straight back over the nearest edge
        var nearest = ring.SegmentItr().Select(e => e.NearestPoint(p)).MinBy(q => q.DistanceSquared(p));
        var back = nearest - p;
        return nearest + (back.Length > 1e-9 ? back.Normalized : new Vector2d(0, 1)) * radius;
    }

    /// <summary>How far along the way from a to b the first pillar stands, 0 to 1; null if none does.</summary>
    public double? Stone(Vector2d a, Vector2d b, double wider = 0)
    {
        double? first = null;
        var way = b - a;
        foreach (var pillar in pillars)
        {
            if (wider > 0)
            {
                // rounded by that much: walked in small steps, for the camera and for looking around
                for (double t = 0; t <= 1; t += 0.02)
                    if (pillar.Contains(a + way * t) || Math.Sqrt(pillar.DistanceSquared(a + way * t)) < wider) { if (first is not { } f || t < f) first = t; break; }
                continue;
            }
            if (pillar.Contains(a)) return 0;
            foreach (var edge in pillar.SegmentItr())
            {
                var hit = new IntrSegment2Segment2(new Segment2d(a, b), edge);
                if (!hit.Find()) continue;
                double t = (hit.Point0 - a).Dot(way) / Math.Max(1e-12, way.LengthSquared);
                if (first is not { } f || t < f) first = t;
            }
        }
        return first;
    }

    /// <summary>The next place to walk to on the way to a goal: straight, or past the pillar that stands between.</summary>
    public Vector2d Towards(Vector2d from, Vector2d goal, double radius)
    {
        foreach (var pillar in pillars)
        {
            if (new SwiftRoom(outer, new[] { pillar }).Stone(from, goal, Math.Min(radius, 0.2)) == null) continue;
            var middle = pillar.Bounds.Center;
            var side = (goal - from).Normalized.Perp;
            double wide = pillar.Bounds.MaxDim / 2 + radius + 0.35;
            Vector2d a = middle + side * wide, b = middle - side * wide;
            return from.Distance(a) + a.Distance(goal) < from.Distance(b) + b.Distance(goal) ? a : b;
        }
        return goal;
    }
}
