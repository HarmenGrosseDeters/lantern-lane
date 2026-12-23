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

    private readonly VigilLevelGeometry? level;
    private IReadOnlyList<GeneralPolygon2d>? dark;
    private IReadOnlyList<Segment2d>? borders;

    public IReadOnlyList<GeneralPolygon2d> Dark
    {
        get { EnsureDark(); return dark!; }
        init => dark = value;
    }

    public IReadOnlyList<Segment2d> Borders
    {
        get { EnsureDark(); return borders!; }
        init => borders = value;
    }

    /// <summary>Slivers of shadow smaller than this cannot hold or hide anyone.</summary>
    private const double SmallestShadow = 0.12;

    public static LightField Compute(VigilLevelGeometry level, Vector2d eye, bool open)
    {
        if (!open) return new LightField { Eye = eye, Open = false, dark = Array.Empty<GeneralPolygon2d>(), borders = Array.Empty<Segment2d>() };
        var vis = level.VisibilitySolver.Compute(eye);
        if (!vis.Ok || vis.Polygon.VertexCount < 3)
            return new LightField { Eye = eye, Open = true, dark = Array.Empty<GeneralPolygon2d>(), borders = Array.Empty<Segment2d>() };

        return new LightField(level) { Eye = eye, Open = true, Seen = vis.Polygon };
    }

    public LightField() { }

    private LightField(VigilLevelGeometry level) => this.level = level;

    private void EnsureDark()
    {
        if (dark != null && borders != null) return;
        if (!Open || Seen == null || level == null)
        {
            dark = Array.Empty<GeneralPolygon2d>();
            borders = Array.Empty<Segment2d>();
            return;
        }

        var solid = level.Obstacles.Where(o => o.Active).Select(o => o.Polygon).Append(new GeneralPolygon2d(Seen)).ToList();
        var darkList = Clipper2Polygons.Difference(new[] { new GeneralPolygon2d(level.OuterBoundary) }, solid).Polygons
            .Where(p => p.Area > SmallestShadow).ToList();

        var borderList = new List<Segment2d>();
        foreach (var gp in darkList)
            foreach (var ring in gp.Holes.Prepend(gp.Outer))
                for (int i = 0; i < ring.VertexCount; i++)
                {
                    Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount];
                    if ((b - a).Length < 1e-3) continue;
                    // light and dark only meet along a ray from the lantern; the other sides are stone
                    var d = (b - a).Normalized;
                    var r = ((a + b) * 0.5 - Eye);
                    if (r.Length > 1e-6 && Math.Abs(d.DotPerp(r.Normalized)) < 0.02 && !OnStone(level, (a + b) * 0.5)) borderList.Add(new Segment2d(a, b));
                }

        dark = darkList;
        borders = borderList;
    }

    private static bool OnStone(VigilLevelGeometry level, Vector2d p) =>
        level.OuterBoundary.DistanceSquared(p) < 1e-4 || level.Obstacles.Any(o => o.Active && o.Polygon.Outer.DistanceSquared(p) < 1e-4);

    /// <summary>With the shutter closed everything is dark, but nothing has a border.</summary>
    public bool IsDark(Vector2d p) => !Open || Dark.Any(d => d.Contains(p));

    public bool IsLit(Vector2d p) => Open && (dark != null ? !IsDark(p) : Seen != null && Seen.Contains(p));

    /// <summary>The lit ground within this distance.</summary>
    public IReadOnlyList<GeneralPolygon2d> LitWithin(Vector2d at, double reach)
    {
        if (Seen == null) return Array.Empty<GeneralPolygon2d>();
        var circle = new Polygon2d(Enumerable.Range(0, 48).Select(i => at + new Vector2d(Math.Cos(i * Math.PI / 24), Math.Sin(i * Math.PI / 24)) * reach));
        return Clipper2Polygons.Intersection(new[] { new GeneralPolygon2d(Seen) }, new[] { new GeneralPolygon2d(circle) }).Polygons;
    }

    /// <summary>The closest point on a border between light and dark, or null if there is none.</summary>
    public (Vector2d Point, double Distance)? NearestBorder(Vector2d p)
    {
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
