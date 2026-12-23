using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Village;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public class VillageLayoutTests
{
    private readonly ITestOutputHelper say;
    private static readonly VillageLayout Lane = VillageLayout.Create();

    public VillageLayoutTests(ITestOutputHelper say) => this.say = say;

    private static double Dist(Vector2d p, Vector2d a, Vector2d b)
    {
        var d = b - a;
        double t = Math.Clamp((p - a).Dot(d) / d.LengthSquared, 0, 1);
        return (p - (a + d * t)).Length;
    }

    /// <summary>The lowest y the floor reaches at this x: where its south edge runs.</summary>
    private static double SouthEdge(Polygon2d outer, double x)
    {
        double low = double.MaxValue;
        for (int i = 0; i < outer.VertexCount; i++)
        {
            Vector2d a = outer[i], b = outer[(i + 1) % outer.VertexCount];
            if (Math.Abs(b.x - a.x) < 1e-9 || x < Math.Min(a.x, b.x) - 1e-9 || x > Math.Max(a.x, b.x) + 1e-9) continue;
            low = Math.Min(low, a.y + (b.y - a.y) * (x - a.x) / (b.x - a.x));
        }
        return low;
    }

    [Fact]
    public void TheLaneIsAboutSeventyByTwentyFiveMetres()
    {
        var all = new List<Vector2d>(Lane.Outer.Vertices);
        foreach (var h in Lane.Houses) foreach (var f in h.Footprints) all.AddRange(f);
        double w = all.Max(p => p.x) - Math.Min(0, all.Min(p => p.x)), d = all.Max(p => p.y) - Math.Min(0, all.Min(p => p.y));
        say.WriteLine($"plot {w:0.0} x {d:0.0} m");
        Assert.InRange(w, 68, 73);
        Assert.InRange(d, 22, 27);
    }

    [Fact]
    public void EveryHouseBlockIsAnObstacleOfTheRules()
    {
        int blocks = Lane.Houses.Sum(h => h.Footprints.Length);
        var feet = Lane.Level.Obstacles.Where(o => o.Name.StartsWith("House ")).ToList();
        Assert.Equal(blocks, feet.Count);
        Assert.All(feet, o => Assert.Equal(ObstacleKind.SolidWall, o.Kind));
        foreach (var h in Lane.Houses)
            for (int i = 0; i < h.Footprints.Length; i++)
            {
                var o = feet.Single(f => f.Name == $"House {h.Name}.{i}");
                Assert.Equal(h.Footprints[i].Length, o.Polygon.Outer.VertexCount);
                for (int k = 0; k < h.Footprints[i].Length; k++)
                    Assert.True((o.Polygon.Outer[k] - h.Footprints[i][k]).Length < 1e-6 || o.Polygon.Outer.Vertices.Any(v => (v - h.Footprints[i][k]).Length < 1e-6));
            }
    }

    [Fact]
    public void EveryHouseIsBuiltAndRefusedPlansAreListed()
    {
        foreach (var h in Lane.Houses)
        {
            Assert.Equal(h.Blocks.Length, h.Built.Length);
            Assert.All(h.Built, b => Assert.NotEmpty(b.Facets));
            Assert.All(h.Built, b => Assert.True(b.Top > 2.5));
        }
        say.WriteLine($"{Lane.Houses.Count} houses, {Lane.Houses.Sum(h => h.Built.Length)} blocks, {Lane.Refusals.Count} refused");
        foreach (var r in Lane.Refusals) say.WriteLine($"refused: {r.House} block {r.Block} -> {r.Used}: {r.Reason}");
        // every block that did not get its full roof is in the list, and nothing else is
        int notFull = Lane.Houses.Sum(h => h.Built.Count(b => b.Roof != HouseRoof.Full || b.Refusal != ""));
        Assert.Equal(notFull, Lane.Refusals.Count);
    }

    [Fact]
    public void SouthOfTheFloorNothingIsHigherThanHalfAMetre()
    {
        Assert.True(VillageLayout.KerbHeight <= 0.5);
        // every kerb stretch lies on the south side: the floor is to its north
        foreach (var (a, b) in Lane.Kerbs)
        {
            var mid = (a + b) / 2;
            Assert.True(mid.y <= 10.0, $"kerb at {mid}");
        }
        // no house reaches south of the floor's south edge at its place
        foreach (var h in Lane.Houses)
            foreach (var f in h.Footprints)
                foreach (var p in f)
                    Assert.True(p.y >= SouthEdge(Lane.Outer, Math.Clamp(p.x, 0.01, 69.59)) - 1e-6, $"{h.Name} corner {p} lies south of the floor");
        // the obstacles on the floor are not south of the kerb either
        foreach (var o in Lane.Level.Obstacles)
            foreach (var p in o.Polygon.Outer.Vertices)
                Assert.True(p.y >= SouthEdge(Lane.Outer, Math.Clamp(p.x, 0.01, 69.59)) - 1e-6);
    }

    [Fact]
    public void TheLaneNarrowsToFourOrFiveMetresBetweenThePlaces()
    {
        Assert.Equal(2, Lane.Narrows.Count);
        foreach (var n in Lane.Narrows)
        {
            double w0 = Dist(n.SouthA, n.NorthA, n.NorthB), w1 = Dist(n.SouthB, n.NorthA, n.NorthB);
            say.WriteLine($"narrow {n.SouthA.x:0.0}..{n.SouthB.x:0.0}: {w0:0.00} m, {w1:0.00} m");
            Assert.InRange(w0, 4.0, 5.0);
            Assert.InRange(w1, 4.0, 5.0);
            Assert.True(n.SouthB.x - n.SouthA.x >= 6.0);
        }
    }

    [Fact]
    public void NoSliverOfFloorIsLeftBehindAHouse()
    {
        // the floor, opened by a ghost's reach: whatever vanishes is too thin to stand in and should not be there
        var outer = new GeneralPolygon2d(Lane.Outer);
        var holes = Lane.Level.Obstacles.Select(o => o.Polygon).ToList();
        var free = Clipper2Polygons.Difference(new[] { outer }, holes);
        Assert.True(free.Ok);
        double area = free.Polygons.Sum(p => Math.Abs(p.Area));
        var shrunk = Clipper2Polygons.Offset(free.Polygons, -0.3, new Clipper2Options { JoinType = JoinType.Miter, MiterLimit = 2.0 });
        var opened = Clipper2Polygons.Offset(shrunk.Polygons, 0.3, new Clipper2Options { JoinType = JoinType.Miter, MiterLimit = 2.0 });
        double kept = opened.Polygons.Sum(p => Math.Abs(p.Area));
        say.WriteLine($"floor {area:0.0} m2 in {free.Polygons.Count} piece(s), after opening {kept:0.0} m2, lost {area - kept:0.00} m2");
        foreach (var piece in free.Polygons) say.WriteLine($"piece {Math.Abs(piece.Area):0.00} m2 at {piece.Bounds}");
        var lostParts = Clipper2Polygons.Difference(free.Polygons, opened.Polygons);
        foreach (var piece in lostParts.Polygons.Where(q => Math.Abs(q.Area) > 0.01)) say.WriteLine($"sliver {Math.Abs(piece.Area):0.00} m2 at {piece.Bounds}");
        Assert.True(area - kept < 0.012 * area, $"{area - kept:0.00} m2 of floor are slivers");
        Assert.Equal(1, free.Polygons.Count(p => Math.Abs(p.Area) > 0.05));
    }

    [Fact]
    public void TheThreePlacesAreOpenAndReachable()
    {
        foreach (var pl in Lane.Places)
        {
            // somewhere in the place a disc of 3.5 m radius is free: a ghost and a hunter can dance there
            double best = 0;
            Vector2d at = pl.Focus;
            for (double x = pl.Bounds.Min.x; x <= pl.Bounds.Max.x; x += 0.5)
                for (double y = pl.Bounds.Min.y; y <= pl.Bounds.Max.y; y += 0.5)
                {
                    var q = new Vector2d(x, y);
                    var spot = Lane.Level.ResolveCircleCollision(q, 3.5);
                    double room = 3.5 - (spot - q).Length;
                    if (room > best) { best = room; at = q; }
                }
            say.WriteLine($"{pl.Name}: widest clear disc around {at}: {best:0.00} m radius");
            Assert.True(best >= 3.45, $"{pl.Name} is not open: best {best:0.00} at {at}");
            Assert.True((Lane.Level.ResolveCircleCollision(pl.Enter, 0.48) - pl.Enter).Length < 0.05, $"{pl.Name}: the way in is not floor");
            var path = Lane.Level.FindNavPath(Lane.Start, pl.Enter);
            Assert.True(path.Ok, $"no way to {pl.Name}");
        }
        Assert.True(Lane.Level.FindNavPath(Lane.Start, Lane.ChapelDoor).Ok);
    }

    [Fact]
    public void ThePathToTheChapelDoorTakesThreeToFiveMinutes()
    {
        var path = Lane.Level.FindNavPath(Lane.Start, Lane.ChapelDoor);
        Assert.True(path.Ok);
        double len = path.Length;
        say.WriteLine($"way to the chapel door: {len:0.0} m");
        Assert.InRange(len, 60, 120);
    }

    [Fact]
    public void TheLaneIsTheSameEveryTime()
    {
        var other = VillageLayout.Create();
        Assert.Equal(Lane.Houses.Count, other.Houses.Count);
        for (int i = 0; i < Lane.Houses.Count; i++)
        {
            Assert.Equal(Lane.Houses[i].Footprints.Length, other.Houses[i].Footprints.Length);
            for (int b = 0; b < Lane.Houses[i].Footprints.Length; b++)
                Assert.Equal(Lane.Houses[i].Footprints[b], other.Houses[i].Footprints[b]);
            Assert.Equal(Lane.Houses[i].Built.Sum(x => x.Facets.Count), other.Houses[i].Built.Sum(x => x.Facets.Count));
        }
        Assert.Equal(Lane.Outer.Vertices.ToArray(), other.Outer.Vertices.ToArray());
    }
}
