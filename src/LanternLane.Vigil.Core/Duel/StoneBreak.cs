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

    /// <summary>
    /// A stump with a smaller footprint does not stand, in square metres. A pillar has 2.0; the first blow leaves 1.36 or more and a second one
    /// at most 1.18, so whoever sees a bitten pillar knows that the next heavy blow fells it.
    /// </summary>
    public const double Stands = 1.25;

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
    public bool Same(StoneBreak o) => ObstacleId == o.ObstacleId && ReferenceEquals(Before, o.Before) && Impact == o.Impact;

    /// <summary>The same solid pieces: when everything comes down it does not matter where the blow lands.</summary>
    public bool SameStone(StoneBreak o) => Same(o) || Bite == null && o.Bite == null && ObstacleId == o.ObstacleId && ReferenceEquals(Before, o.Before);

    /// <summary>How far the edge of the bite is from the impact in this direction.</summary>
    public static double Edge(int seed, double angle)
    {
        double s = seed * 0.7;
        return Reach * (1 + 0.10 * Math.Sin(3 * angle + s) + 0.07 * Math.Sin(5 * angle + 2.3 * s) + 0.045 * Math.Sin(11 * angle + 1.7 * s));
    }

    /// <summary>All of it comes down. For the display, which prepares this as soon as a pillar has been bitten once.</summary>
    public static StoneBreak Whole(LevelObstacle o)
    {
        var c = VigilLevelGeometry.ComputeCentroid(o.Polygon.Outer);
        return new StoneBreak { ObstacleId = o.Id, Before = o.Polygon, Seed = SeedOf(o, Vector2d.Zero), Impact = c, Direction = new Vector2d(0, 1), Falls = new[] { o.Polygon } };
    }

    private static int SeedOf(LevelObstacle o, Vector2d from) => (int)Math.Round(o.Polygon.Area * 100) * 31 + (int)Math.Round((Math.Atan2(from.y, from.x) + Math.PI) / (2 * Math.PI) * Places) % Places;

    /// <summary>Stone breaks at one of so many places around it.</summary>
    public const int Places = 16;

    /// <summary>What a blow from there would do. <paramref name="known"/> is given back when it is the same blow.</summary>
    public static StoneBreak Of(LevelObstacle o, Vector2d from, Vector2d dir, StoneBreak? known = null)
    {
        // the pole comes down on the near side of the stone
        var ray = new Segment2d(from, from + dir * GhostAttack.Slam.Reach);
        var ring = o.Polygon.Outer;
        double enters = Crossings(ring, from, dir).Where(t => t > 0 && t <= GhostAttack.Slam.Reach).DefaultIfEmpty(double.MaxValue).Min();
        var at = enters < double.MaxValue ? from + dir * enters : ring.Vertices.MinBy(v => ray.DistanceSquared(v));
        // a ghost that turns or drifts a little still breaks the same piece out, so the display can prepare it while the pole goes up
        var middle = VigilLevelGeometry.ComputeCentroid(ring);
        var place = Place(ring, middle, at);
        if ((place - at).Length < 0.3) at = place;
        static double Round(double v) => Math.Round(v * 100) / 100;
        at = middle + new Vector2d(Round(at.x - middle.x), Round(at.y - middle.y));
        if (known != null && known.ObstacleId == o.Id && ReferenceEquals(known.Before, o.Polygon) && (known.Impact - at).Length < 1e-9) return known;
        var inward = middle - at;
        var b = new StoneBreak { ObstacleId = o.Id, Before = o.Polygon, Seed = SeedOf(o, at - middle), Impact = at, Direction = inward.Length > 1e-6 ? inward.Normalized : new Vector2d(0, 1) };
        b.Compute();
        return b;
    }

    /// <summary>The nearest of the <see cref="Places"/> around the middle, on the outline.</summary>
    private static Vector2d Place(Polygon2d ring, Vector2d middle, Vector2d at)
    {
        double step = 2 * Math.PI / Places, a = Math.Round(Math.Atan2(at.y - middle.y, at.x - middle.x) / step) * step;
        var d = new Vector2d(Math.Cos(a), Math.Sin(a));
        double far = Crossings(ring, middle, d).DefaultIfEmpty(-1).Max();
        return far < 0 ? at : middle + d * far;
    }

    /// <summary>How far along the line the outline crosses it. A corner that lies on the line belongs to one side, so none slips through.</summary>
    private static IEnumerable<double> Crossings(Polygon2d ring, Vector2d from, Vector2d dir)
    {
        for (int i = 0; i < ring.VertexCount; i++)
        {
            Vector2d a = ring[i] - from, b = ring[(i + 1) % ring.VertexCount] - from;
            double sa = dir.DotPerp(a), sb = dir.DotPerp(b);
            if (sa < 0 != sb < 0) yield return (a + (b - a) * (sa / (sa - sb))).Dot(dir);
        }
    }

    /// <summary>The same break somewhere else, for the display, which keeps its solids around the middle of the pillar. It has no shards.</summary>
    public StoneBreak Moved(Vector2d by) => new()
    {
        ObstacleId = ObstacleId, Before = Shift(Before, by), Impact = Impact + by, Direction = Direction, Seed = Seed,
        Bite = Bite == null ? null : Shift(new GeneralPolygon2d(Bite), by).Outer, Stays = Stays == null ? null : Shift(Stays, by)
    };

    public static GeneralPolygon2d Shift(GeneralPolygon2d p, Vector2d by)
    {
        var moved = new GeneralPolygon2d(p);
        moved.Translate(by);
        return moved;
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
