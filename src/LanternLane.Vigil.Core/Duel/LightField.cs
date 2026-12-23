using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// Where the lantern reaches and where the pillars keep it off. The dark is the room without the visibility polygon and without the
/// pillars; the borders between light and dark are the walls that an armoured ghost cannot cross.
/// </summary>
public sealed class LightField
{
    public required Vector2d Eye { get; init; }
    public required bool Open { get; init; }
    public Polygon2d? Seen { get; init; }
    /// <summary>What lies within <see cref="Seen"/> but on another level, out of the light.</summary>
    public GeneralPolygon2d? Beyond { get; init; }

    private IReadOnlyList<GeneralPolygon2d>? dark;
    private IReadOnlyList<Segment2d>? borders;
    private readonly Func<Vector2d, bool>? isLitOverride;
    private readonly Func<IReadOnlyList<GeneralPolygon2d>>? darkProvider;
    private readonly Func<IReadOnlyList<Segment2d>>? bordersProvider;
    private readonly Func<Vector2d, (Vector2d Point, double Distance)?>? nearestBorderOverride;

    public IReadOnlyList<GeneralPolygon2d> Dark
    {
        get => dark ??= darkProvider?.Invoke() ?? Array.Empty<GeneralPolygon2d>();
        init => dark = value;
    }

    public IReadOnlyList<Segment2d> Borders
    {
        get => borders ??= bordersProvider?.Invoke() ?? Array.Empty<Segment2d>();
        init => borders = value;
    }

    public LightField() { }

    private LightField(
        Func<Vector2d, bool>? isLitOverride,
        Func<IReadOnlyList<GeneralPolygon2d>>? darkProvider,
        Func<IReadOnlyList<Segment2d>>? bordersProvider,
        Func<Vector2d, (Vector2d Point, double Distance)?>? nearestBorderOverride)
    {
        this.isLitOverride = isLitOverride;
        this.darkProvider = darkProvider;
        this.bordersProvider = bordersProvider;
        this.nearestBorderOverride = nearestBorderOverride;
    }

    /// <summary>Creates a light field backed by an external multi-light or local-window solver.</summary>
    public static LightField External(
        Vector2d eye,
        bool open,
        Polygon2d? seen,
        Func<Vector2d, bool> isLit,
        Func<IReadOnlyList<GeneralPolygon2d>> dark,
        Func<IReadOnlyList<Segment2d>> borders,
        Func<Vector2d, (Vector2d Point, double Distance)?>? nearestBorder = null) =>
        new(isLit, dark, borders, nearestBorder) { Eye = eye, Open = open, Seen = seen };

    /// <summary>Slivers of shadow smaller than this cannot hold or hide anyone.</summary>
    private const double SmallestShadow = 0.12;

    public static LightField Compute(VigilLevelGeometry level, Vector2d eye, bool open, GeneralPolygon2d? beyond = null)
    {
        if (!open) return new LightField { Eye = eye, Open = false };
        var vis = level.VisibilitySolver.Compute(eye);
        if (!vis.Ok || vis.Polygon.VertexCount < 3) return new LightField { Eye = eye, Open = true };

        var solid = level.Obstacles.Where(o => o.Active).Select(o => o.Polygon).Append(new GeneralPolygon2d(vis.Polygon)).ToList();
        var dark = Clipper2Polygons.Difference(new[] { new GeneralPolygon2d(level.OuterBoundary) }, solid).Polygons
            .Where(p => p.Area > SmallestShadow).ToList();
        if (beyond != null)
        {
            // inside the room, and not where stone stands
            var stone = level.Obstacles.Where(o => o.Active).Select(o => o.Polygon).ToList();
            var there = Clipper2Polygons.Intersection(new[] { beyond }, new[] { new GeneralPolygon2d(level.OuterBoundary) }).Polygons;
            if (stone.Count > 0 && there.Count > 0) there = Clipper2Polygons.Difference(there, stone).Polygons;
            dark = Clipper2Polygons.Union(dark, there).Polygons.Where(p => p.Area > SmallestShadow).ToList();
        }

        var borders = new List<Segment2d>();
        foreach (var gp in dark)
            foreach (var ring in gp.Holes.Prepend(gp.Outer))
                for (int i = 0; i < ring.VertexCount; i++)
                {
                    Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount];
                    if ((b - a).Length < 1e-3) continue;
                    // light and dark only meet along a ray from the lantern; the other sides are stone
                    var d = (b - a).Normalized;
                    var r = ((a + b) * 0.5 - eye);
                    bool ray = r.Length > 1e-6 && Math.Abs(d.DotPerp(r.Normalized)) < 0.02;
                    // a shadow that comes from a step in the floor ends across the rays as well
                    if ((ray || beyond != null && OnRing(beyond.Outer, (a + b) * 0.5)) && !OnStone(level, (a + b) * 0.5)) borders.Add(new Segment2d(a, b));
                }
        return new LightField { Eye = eye, Open = true, Seen = vis.Polygon, Dark = dark, Beyond = beyond, Borders = borders };
    }

    private static bool OnRing(Polygon2d ring, Vector2d p) => ring.DistanceSquared(p) < 1e-8;

    private static bool OnStone(VigilLevelGeometry level, Vector2d p) =>
        level.OuterBoundary.DistanceSquared(p) < 1e-4 || level.Obstacles.Any(o => o.Active && o.Polygon.Outer.DistanceSquared(p) < 1e-4);

    /// <summary>With the shutter closed everything is dark, but nothing has a border.</summary>
    public bool IsDark(Vector2d p) => isLitOverride != null ? !isLitOverride(p) : !Open || Dark.Any(d => d.Contains(p));

    public bool IsLit(Vector2d p) => isLitOverride != null ? isLitOverride(p) : Open && !IsDark(p);

    /// <summary>The lit ground within this distance.</summary>
    public IReadOnlyList<GeneralPolygon2d> LitWithin(Vector2d at, double reach) =>
        LitPart(new Polygon2d(Enumerable.Range(0, 48).Select(i => at + new Vector2d(Math.Cos(i * Math.PI / 24), Math.Sin(i * Math.PI / 24)) * reach)));

    /// <summary>What the lantern reaches of this shape.</summary>
    public IReadOnlyList<GeneralPolygon2d> LitPart(Polygon2d shape)
    {
        if (Seen == null) return Array.Empty<GeneralPolygon2d>();
        var lit = Clipper2Polygons.Intersection(new[] { new GeneralPolygon2d(Seen) }, new[] { new GeneralPolygon2d(shape) }).Polygons;
        return Beyond == null || lit.Count == 0 ? lit : Clipper2Polygons.Difference(lit, new[] { Beyond }).Polygons;
    }

    /// <summary>The closest point on a border between light and dark, or null if there is none.</summary>
    public (Vector2d Point, double Distance)? NearestBorder(Vector2d p)
    {
        if (nearestBorderOverride != null) return nearestBorderOverride(p);
        double best = double.MaxValue;
        Vector2d at = default;
        foreach (var s in Borders)
        {
            var q = s.NearestPoint(p);
            double d = (q - p).Length;
            if (d < best) { best = d; at = q; }
        }
        return best < double.MaxValue ? (at, best) : null;
    }
}
