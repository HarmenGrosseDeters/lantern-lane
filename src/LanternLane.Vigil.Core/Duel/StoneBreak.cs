using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// What a heavy blow does to a pillar: it bites a ragged piece out where it lands. If too little would be left to stand, everything comes
/// down. The result depends only on the pillar and the blow, so the display can ask for it while the ghost still raises the pole and has
/// the solid pieces ready when the blow lands.
/// </summary>
public sealed class StoneBreak
{
    /// <summary>Radius of the bite in metres before its edge is made ragged.</summary>
    public const double Reach = 0.72;

    /// <summary>A stump with a smaller footprint does not stand, in square metres. A whole pillar has 2.0.</summary>
    public const double Stands = 0.90;

    public required int ObstacleId { get; init; }
    public required GeneralPolygon2d Before { get; init; }
    public required Vector2d Impact { get; init; }
    public required Vector2d Direction { get; init; }
    public required int Seed { get; init; }
    /// <summary>The bitten area, or null when the whole pillar comes down.</summary>
    public Polygon2d? Bite { get; private set; }
    public GeneralPolygon2d? Stays { get; private set; }
    public IReadOnlyList<GeneralPolygon2d> Falls { get; private set; } = Array.Empty<GeneralPolygon2d>();

    /// <summary>What falls, broken into shards that fly away from the impact. Computed once, on whichever thread asks first.</summary>
    public IReadOnlyList<(Polygon2d Ring, Vector2d Velocity)> Shards => shards.Value;
    private readonly Lazy<IReadOnlyList<(Polygon2d, Vector2d)>> shards;

    private StoneBreak() => shards = new(Shatter);

    private IReadOnlyList<(Polygon2d, Vector2d)> Shatter()
    {
        var all = new List<(Polygon2d, Vector2d)>();
        // what is bitten off cannot fly through the stump: it springs back to the side the blow came from
        var free = Stays == null ? Vector2d.Zero : (Impact - VigilLevelGeometry.ComputeCentroid(Stays.Outer)).Normalized;
        for (int k = 0; k < Falls.Count; k++)
        {
            var sites = VigilLevelGeometry.GenerateImpactSites(Falls[k].Outer.Bounds, Impact, Bite == null ? 7 : 4, Seed + k);
            var broken = PolygonFracture2d.Voronoi(Falls[k], sites);
            if (!broken.Ok) { all.Add((new Polygon2d(Falls[k].Outer), free)); continue; }
            var dice = new Random((Seed + k) ^ 0x5A17);
            foreach (var s in broken.Shards)
            {
                if (Math.Abs(s.Polygon.Outer.SignedArea) < 1e-4) continue;
                var away = VigilLevelGeometry.ComputeCentroid(s.Polygon.Outer) - Impact;
                var speed = (away.Length > 1e-4 ? away.Normalized : Direction) * (3.3 * (0.55 + 0.85 * dice.NextDouble()));
                if (Stays != null) speed += free * (1.2 + Math.Max(0, -2 * speed.Dot(free)));
                all.Add((new Polygon2d(s.Polygon.Outer), speed));
            }
        }
        return all;
    }

    /// <summary>The same blow on the same stone.</summary>
    public bool Same(StoneBreak o) => ObstacleId == o.ObstacleId && ReferenceEquals(Before, o.Before) && Impact == o.Impact && Direction == o.Direction;

    /// <summary>How far the edge of the bite is from the impact in this direction.</summary>
    public static double Edge(int seed, double angle)
    {
        double s = seed * 0.7;
        return Reach * (1 + 0.10 * Math.Sin(3 * angle + s) + 0.07 * Math.Sin(5 * angle + 2.3 * s) + 0.045 * Math.Sin(11 * angle + 1.7 * s));
    }

    public static StoneBreak Of(LevelObstacle o, Vector2d from, Vector2d dir)
    {
        // the pole comes down on the near side of the stone; whole centimetres, so that a tiny drift of the ghost is still the same blow
        var ray = new Segment2d(from, from + dir * GhostAttack.Slam.Reach);
        var ring = o.Polygon.Outer;
        double enters = double.MaxValue;
        for (int i = 0; i < ring.VertexCount; i++)
        {
            var hit = new IntrSegment2Segment2(ray, new Segment2d(ring[i], ring[(i + 1) % ring.VertexCount]));
            if (hit.Find() && hit.Quantity > 0) enters = Math.Min(enters, (hit.Point0 - from).Dot(dir));
        }
        var at = enters < double.MaxValue ? from + dir * enters : ring.Vertices.MinBy(v => ray.DistanceSquared(v));
        static double Round(double v) => Math.Round(v * 100) / 100;
        var b = new StoneBreak
        {
            ObstacleId = o.Id, Before = o.Polygon, Seed = o.Id * 31 + (int)(o.Polygon.Area * 100),
            Impact = new Vector2d(Round(at.x), Round(at.y)), Direction = dir
        };
        b.Compute();
        return b;
    }

    private void Compute()
    {
        const int corners = 28;
        var bite = new Polygon2d(Enumerable.Range(0, corners).Select(i =>
        {
            double a = 2 * Math.PI * i / corners;
            return Impact + new Vector2d(Math.Cos(a), Math.Sin(a)) * Edge(Seed, a);
        }));
        var stone = new[] { Before };
        var rest = Clipper2Polygons.Difference(stone, new[] { new GeneralPolygon2d(bite) });
        var stays = rest.Ok ? rest.Polygons.MaxBy(p => p.Area) : null;
        if (stays == null || stays.Area < Stands || stays.Holes.Count > 0)
        {
            Falls = stone;
            return;
        }
        (Bite, Stays) = (bite, stays);
        // what the bite cuts off behind it falls too
        Falls = Clipper2Polygons.Intersection(stone, new[] { new GeneralPolygon2d(bite) }).Polygons.Concat(rest.Polygons.Where(p => !ReferenceEquals(p, stays))).Where(p => p.Area > 0.01).ToList();
    }
}
