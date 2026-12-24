using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// A thin wall out of which the blade cuts any shape. It is flat: x runs along the wall, y goes up from the floor. What is left of it and what falls out
/// are exact polygons, so that nothing is lost and a piece fits its hole.
/// </summary>
public sealed class CutWall
{
    /// <summary>Whoever goes through steps over a sill as high as this and has to fit under the lintel.</summary>
    public const double Sill = 0.30, Head = 1.72;
    /// <summary>Along both ends and at the top a frame stays, or the whole wall could be cut away.</summary>
    public const double Frame = 0.15;
    /// <summary>A smaller shape is only a scratch, in square metres.</summary>
    public const double Smallest = 0.10;

    public double Width { get; }
    public double Height { get; }
    public IReadOnlyList<GeneralPolygon2d> Stands { get; private set; }
    /// <summary>Goes up with every hole.</summary>
    public int Version { get; private set; }

    public CutWall(double width, double height)
    {
        (Width, Height) = (width, height);
        Stands = new[] { Box(0, 0, width, height) };
    }

    public static GeneralPolygon2d Box(double x0, double y0, double x1, double y1) =>
        new(new Polygon2d(new Vector2d[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }));

    /// <summary>
    /// Cuts along the drawn line, whose end is joined to its beginning. Also falls what has lost its hold on the frame and the floor. The largest piece comes
    /// first; empty if the line encloses too little stone.
    /// </summary>
    public IReadOnlyList<GeneralPolygon2d> Cut(IReadOnlyList<Vector2d> line)
    {
        var none = Array.Empty<GeneralPolygon2d>();
        if (line.Count < 3 || line.Any(p => !double.IsFinite(p.x + p.y))) return none;
        // a hand crosses its own line: whatever it went round belongs to the shape
        var loop = Clipper2Polygons.BooleanPaths(ClipType.Union, new[] { new Polygon2d(line) }, Array.Empty<Polygon2d>());
        if (!loop.Ok || loop.Polygons.Count == 0) return none;
        var shape = loop.Polygons.Select(p => new GeneralPolygon2d(p.Outer)).ToList();
        var inner = new[] { Box(Frame, -1, Width - Frame, Height - Frame) };
        var kept = Clipper2Polygons.Intersection(shape, inner);
        var falls = kept.Ok ? Clipper2Polygons.Intersection(Stands, kept.Polygons) : kept;
        if (!falls.Ok || falls.Polygons.Sum(p => p.Area) < Smallest) return none;
        var rest = Clipper2Polygons.Difference(Stands, kept.Polygons);
        if (!rest.Ok) return none;
        var held = rest.Polygons.ToLookup(p => { var b = p.Outer.Bounds; return b.Min.x < 1e-6 || b.Max.x > Width - 1e-6 || b.Min.y < 1e-6; });
        Stands = held[true].Where(p => p.Area > 1e-3).ToList();
        Version++;
        return falls.Polygons.Concat(held[false]).Where(p => p.Area > 0.01).OrderByDescending(p => p.Area).ToList();
    }

    /// <summary>
    /// The stretches of the wall that are in the way of somebody who walks: where stone stands between the sill and the head. A hole that is too low, too
    /// high or too narrow changes nothing here.
    /// </summary>
    public IReadOnlyList<Interval1d> Blocked()
    {
        var band = Clipper2Polygons.Intersection(Stands, new[] { Box(-1, Sill, Width + 1, Head) });
        var all = new List<Interval1d>();
        foreach (var b in band.Polygons.Where(p => p.Area > 1e-4).Select(p => p.Outer.Bounds).OrderBy(b => b.Min.x))
        {
            if (all.Count > 0 && b.Min.x <= all[^1].b + 1e-6) all[^1] = new Interval1d(all[^1].a, Math.Max(all[^1].b, b.Max.x));
            else all.Add(new Interval1d(b.Min.x, b.Max.x));
        }
        return all;
    }

    /// <summary>May somebody of this half width go through at x?</summary>
    public bool Passes(double x, double half) => Blocked().All(b => x + half <= b.a || x - half >= b.b);
}

/// <summary>A piece out of the wall, around its own middle: x to the side, y up as it stood in the wall.</summary>
public sealed class WallPiece
{
    public required int Id { get; init; }
    public required GeneralPolygon2d Shape { get; set; }
    public double Area => Shape.Area;
    /// <summary>Where its middle was in the wall, and whether it was cut out from the south (1) or from the north (-1), which turns left and right round.</summary>
    public Vector2d From { get; init; }
    public int Side { get; init; } = 1;
    /// <summary>Goes up when a blow has bitten something off.</summary>
    public int Version { get; set; }
    /// <summary>Where its middle lies, and which way its upper end points.</summary>
    public Vector2d At { get; set; }
    public Vector2d Up { get; set; } = Vector2d.AxisY;
    public bool Carried { get; set; }
    public bool Bridge { get; set; }
    /// <summary>Broken to rubble, or fallen into the gap.</summary>
    public bool Gone { get; set; }

    /// <summary>A shield bears a blow only where it is stone: two fifths of the stretch before the chest have to be there.</summary>
    public const double ChestLow = -0.35, ChestHigh = 0.35;

    /// <summary>The same shape seen from behind.</summary>
    public static GeneralPolygon2d Turned(GeneralPolygon2d s)
    {
        static Polygon2d Mirror(Polygon2d r) => new(r.Vertices.Reverse().Select(v => new Vector2d(-v.x, v.y)));
        var p = new GeneralPolygon2d(Mirror(s.Outer));
        foreach (var h in s.Holes) p.AddHole(Mirror(h), false, false);
        return p;
    }

    /// <summary>Its outline as it lies on the floor.</summary>
    public GeneralPolygon2d OnFloor()
    {
        var side = Up.Perp;
        var p = new GeneralPolygon2d(new Polygon2d(Shape.Outer.Vertices.Select(v => At + side * v.x + Up * v.y)));
        foreach (var h in Shape.Holes) p.AddHole(new Polygon2d(h.Vertices.Select(v => At + side * v.x + Up * v.y)), false, false);
        return p;
    }

    /// <summary>Is there stone in the way of a blow that arrives this far beside the middle, when it is held up in front of the chest?</summary>
    public bool Covers(double beside)
    {
        var chest = CutWall.Box(beside - 0.12, ChestLow, beside + 0.12, ChestHigh);
        var r = Clipper2Polygons.Intersection(new[] { Shape }, new[] { chest });
        return r.Ok && r.Polygons.Sum(p => p.Area) > 0.4 * chest.Area;
    }

    /// <summary>A blow bites a ragged piece out. False when too little is left to hold on to.</summary>
    public bool Bite(double beside, int seed)
    {
        // one blow lands higher, the next one lower
        var at = new Vector2d(beside, 0.45 * Math.Sin(seed * 2.1));
        var hole = new Polygon2d(Enumerable.Range(0, 18).Select(i =>
        {
            double a = 2 * Math.PI * i / 18;
            return at + new Vector2d(Math.Cos(a), Math.Sin(a)) * (0.30 * StoneBreak.Edge(seed, a));
        }));
        var r = Clipper2Polygons.Difference(new[] { Shape }, new[] { new GeneralPolygon2d(hole) });
        Version++;
        var most = r.Ok ? r.Polygons.MaxBy(p => p.Area) : null;
        if (most == null || most.Area < 0.25) return false;
        Shape = most;
        return true;
    }
}
