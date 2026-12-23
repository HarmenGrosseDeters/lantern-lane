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

    [Fact]
    public void TheHousesAreLowSoWholeRoofsAreInThePicture()
    {
        // the flat camera sees nothing above about 5.2 m: near the floor eaves are 2.2 to 2.6 m and ridges at most 4.8 m.
        // Only the chapel tower (walls above 6 m in the library plan) may run out of the picture.
        int towers = 0;
        foreach (var h in Lane.Houses)
            for (int i = 0; i < h.Blocks.Length; i++)
            {
                var b = h.Blocks[i];
                double ridge = VillageLayout.Ridge(h.Built[i]);
                say.WriteLine($"{h.Name}.{i}: eaves {b.WallHeight:0.00} m, ridge {ridge:0.00} m, slope {b.Slope:0.00}, roof {h.Built[i].Roof}");
                if (b.WallHeight > 6) { towers++; Assert.Equal("chapel", h.Name); continue; }
                Assert.InRange(b.WallHeight, 2.2, 2.6);
                Assert.True(ridge <= 4.8 + 1e-9, $"{h.Name}.{i}: ridge {ridge:0.00} m");
                Assert.True(ridge > b.WallHeight + 0.5, $"{h.Name}.{i}: the roof is flat ({ridge:0.00} m)");
            }
        Assert.True(towers <= 1);
    }

    [Fact]
    public void LowHousesKeepTheFootprintsAndShadowsOfTheRules()
    {
        // lowering eaves and ridges must not change the rules: every obstacle is the library outline turned and moved, and stays 6.4 m high
        foreach (var h in Lane.Houses)
        {
            var plan = VillageLayout.Plans.First(p => p.Name == h.Plan).Blocks;
            Assert.Equal(plan.Length, h.Blocks.Length);
            for (int i = 0; i < plan.Length; i++)
            {
                Assert.Equal(plan[i].Outline, h.Blocks[i].Outline);
                double a = h.Turn * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
                var o = Lane.Level.Obstacles.Single(q => q.Name == $"House {h.Name}.{i}");
                Assert.Equal(VillageLayout.RuleHeight, o.ExtrudeHeight);
                Assert.Equal(6.4, o.ExtrudeHeight);
                foreach (var p in plan[i].Outline)
                {
                    var w = new Vector2d(p.x * c - p.y * s + h.At.x, p.x * s + p.y * c + h.At.y);
                    Assert.Contains(o.Polygon.Outer.Vertices, v => (v - w).Length < 1e-6);
                }
            }
        }
    }

    [Fact]
    public void AnAlleyLeavesTheWellBetweenTwoHousesAndGoesDownTheSlope()
    {
        Assert.Equal(2, Lane.Alleys.Count);
        var (a, b) = Lane.Alleys[0];
        double width = (a - b).Length;
        say.WriteLine($"alley mouth {b} .. {a}: {width:0.00} m");
        Assert.InRange(width, 1.6, 4.0);
        // both ends are corners of houses and the mouth is part of the outer boundary of the floor
        Assert.Contains(Lane.Houses.Single(h => h.Name == "lowcot").Footprints[0], v => (v - a).Length < 1e-9);
        Assert.Contains(Lane.Houses.Single(h => h.Name == "farm").Footprints[0], v => (v - b).Length < 1e-9);
        var verts = Lane.Outer.Vertices.ToList();
        int ia = verts.FindIndex(v => (v - a).Length < 1e-9), ib = verts.FindIndex(v => (v - b).Length < 1e-9);
        Assert.True(ia >= 0 && ib >= 0 && Math.Abs(ia - ib) == 1);
        // the alley behind the mouth is not floor, and the place in front of it is
        var mid = (a + b) / 2;
        var dir = (a - b).Normalized;
        var north = new Vector2d(-dir.y, dir.x);
        if (north.y < 0) north = -north;
        Assert.False(Lane.Outer.Contains(mid + north * 0.8));
        Assert.True(Lane.Outer.Contains(mid - north * 0.8));
        // the alley mouth lies at the well, north of the place
        Assert.InRange(mid.x, 9, 19);
        Assert.True(mid.y > 12);
    }

    [Fact]
    public void ManorArchwayOpensThroughTheMiddleOfTheYard()
    {
        var manor = Lane.Houses.Single(h => h.Name == "manor");
        Assert.Equal(2, manor.Footprints.Length);
        var (a, b) = Lane.Alleys[1];
        double width = (a - b).Length;
        say.WriteLine($"manor archway {b} .. {a}: {width:0.00} m");
        Assert.InRange(width, 2.2, 3.6);
        var mid = (a + b) / 2;
        Assert.InRange(mid.x, 36, 42);
        var dir = (a - b).Normalized;
        var north = new Vector2d(-dir.y, dir.x);
        if (north.y < 0) north = -north;
        // looking north through the archway goes outside the fighting floor and between the two wings
        Assert.False(Lane.Outer.Contains(mid + north * 0.8));
        Assert.True(Lane.Outer.Contains(mid - north * 0.8));
        Assert.DoesNotContain(manor.Footprints, f => new Polygon2d(f).Contains(mid + north * 2.0));
        // the trough no longer blocks the sightline through the middle of the archway
        var trough = Lane.Level.Obstacles.Single(o => o.Name == "Trough");
        Assert.True(Math.Abs(trough.Center.x - mid.x) > 2.0, $"Trough at {trough.Center} blocks archway {mid}");
    }

    [Fact]
    public void WellSquareHasThreeDistinctStoryGroupsAndCalmFloorBetweenThem()
    {
        var well = Lane.Level.Obstacles.Single(o => o.Name == "Well");
        var stall = Lane.Level.Obstacles.Single(o => o.Name == "MarketStall");
        var cart = Lane.Level.Obstacles.Single(o => o.Name == "Cart");
        var bench = Lane.Level.Obstacles.Single(o => o.Name == "DoorBench");

        // each story group stands well clear of the well so calm fighting floor remains between them
        Assert.True((stall.Center - well.Center).Length >= 4.5, $"MarketStall too close to Well: {(stall.Center - well.Center).Length:0.00} m");
        Assert.True((cart.Center - well.Center).Length >= 4.5, $"Cart too close to Well: {(cart.Center - well.Center).Length:0.00} m");
        Assert.True((bench.Center - well.Center).Length >= 4.5, $"DoorBench too close to Well: {(bench.Center - well.Center).Length:0.00} m");
        // and the three groups stay separated from each other
        Assert.True((stall.Center - bench.Center).Length >= 3.2);
        Assert.True((stall.Center - cart.Center).Length >= 8.0);
        Assert.True((bench.Center - cart.Center).Length >= 6.0);
    }

    [Fact]
    public void YardAndChurchyardHaveTheirNamedObjects()
    {
        var names = Lane.Level.Obstacles.Select(o => o.Name).ToHashSet();
        foreach (var expected in new[] { "Haycart", "Trough", "Logpile", "Tomb", "Stone A", "Stone B", "Stone C", "OpenGrave" })
            Assert.Contains(expected, names);
    }

    [Fact]
    public void AllLaneHousesAreDetailedWithVariedTradesAndFitUnderLowEaves()
    {
        Assert.All(Lane.Houses, h => Assert.All(h.Blocks, b => Assert.NotNull(b.Detail)));
        Assert.True(Lane.Houses.Select(h => h.Trade).Distinct().Count() >= 4);
        Assert.InRange(Lane.Houses.Count(h => h.RustRoof), 1, 2);
        // no Baker/Innkeeper brass trade sign disc (z ~ 2.38..2.62 outside the wall) should clip under low eaves
        foreach (var h in Lane.Houses.Where(x => x.Trade is HouseTrade.Baker or HouseTrade.Innkeeper))
            for (int i = 0; i < h.Blocks.Length; i++)
            {
                var b = h.Blocks[i];
                double eaves = b.WallHeight - b.Overhang * b.Slope;
                Assert.True(eaves < 2.62);
                var poly = new Polygon2d(b.Outline);
                bool signAboveEaves = h.Built[i].Facets.Any(f =>
                    f.Part == HousePart.Timber && f.A.z > eaves + 0.15 && f.A.z < 2.75 &&
                    Math.Sqrt(poly.DistanceSquared(new Vector2d(f.A.x, f.A.y))) > 0.55);
                Assert.False(signAboveEaves, $"{h.Name}.{i}: hanging sign pokes out above low eaves ({eaves:0.00} m)");
            }
    }
}
