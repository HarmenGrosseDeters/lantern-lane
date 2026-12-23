using g3;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class GothicTests
{
    private static readonly WallFrame Front = new(Vector2d.Zero, new Vector2d(1, 0), new Vector2d(0, -1));

    /// <summary>Welds the facets as they are wound towards their outward side; a closed solid has every edge once in each direction.</summary>
    private static void AssertClosed(List<HouseFacet> facets, double volume)
    {
        var ids = new Dictionary<(long, long, long), int>();
        int Id(Vector3d p) => ids.TryAdd(((long)Math.Round(p.x * 1e6), (long)Math.Round(p.y * 1e6), (long)Math.Round(p.z * 1e6)), ids.Count) ? ids.Count - 1
            : ids[((long)Math.Round(p.x * 1e6), (long)Math.Round(p.y * 1e6), (long)Math.Round(p.z * 1e6))];
        var edges = new Dictionary<(int, int), int>();
        double sum = 0;
        foreach (var f in facets)
        {
            Vector3d a = f.A, b = f.B, c = f.C;
            if ((b - a).Cross(c - a).Dot(f.Outward) < 0) (b, c) = (c, b);
            sum += a.Dot(b.Cross(c)) / 6;
            int i = Id(a), j = Id(b), k = Id(c);
            foreach (var e in new[] { (i, j), (j, k), (k, i) }) edges[e] = edges.GetValueOrDefault(e) + 1;
        }
        Assert.All(edges, e => Assert.Equal(e.Value, edges.GetValueOrDefault((e.Key.Item2, e.Key.Item1))));
        Assert.Equal(volume, sum, 6);
    }

    private static double Area(Vector2d[] p)
    {
        double a = 0;
        for (int i = 0; i < p.Length; i++) a += p[i].x * p[(i + 1) % p.Length].y - p[(i + 1) % p.Length].x * p[i].y;
        return a / 2;
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(1.0)]
    public void AnArchRunsCounterClockwiseUpToItsPoint(double spring)
    {
        var arch = Gothic.Arch(1.2, 0, spring, 1.1);
        Assert.True(Area(arch) > 0);
        Assert.Equal(spring + 1.1, arch.Max(p => p.y), 12);
        Assert.Equal(0.6, arch.Max(p => p.x), 12);
        Assert.Equal(-0.6, arch.Min(p => p.x), 12);
        for (int i = 0; i < arch.Length; i++) Assert.True(arch[i].Distance(arch[(i + 1) % arch.Length]) > 1e-3, "two corners in one place");
    }

    [Fact]
    public void AnArchFlatterThanAHalfCircleIsRefused() => Assert.Throws<ArgumentException>(() => Gothic.Arch(2, 0, 1, 0.9));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnExtrudedProfileIsAClosedSolidOfItsVolume(bool clockwise)
    {
        var profile = Gothic.Arch(1, 0, 0.5);
        double area = Area(profile);
        var facets = new List<HouseFacet>();
        Gothic.Extrude(facets, Front, clockwise ? profile.Reverse().ToArray() : profile, -0.1, 0.3, HousePart.Stone);
        AssertClosed(facets, area * 0.4);
    }

    [Fact]
    public void TheGateLeavesItsOpeningFree()
    {
        var facets = new List<HouseFacet>();
        Gothic.ArchWall(facets, Front, width: 5, height: 5.5, thick: 0.8, opening: 2.4, spring: 2);
        // straight through the middle and near the jambs nothing is in the way; beside the opening and above the point the wall is
        foreach (var (x, z, blocked) in new[] { (0.0, 1.0, false), (1.1, 1.0, false), (-1.1, 1.9, false), (0.0, 3.9, false), (1.7, 1.0, true), (0.0, 4.7, true), (1.0, 3.8, true) })
        {
            var ray = new Ray3d(new Vector3d(x + 0.013, -5, z + 0.007), Vector3d.AxisY);
            bool hit = facets.Any(f => { var test = new IntrRay3Triangle3(ray, new Triangle3d(f.A, f.B, f.C)); return test.Find(); });
            Assert.True(hit == blocked, $"x {x}, z {z}: hit {hit}");
        }
    }

    [Fact]
    public void ASpireAndAButtressAreClosed()
    {
        var cone = new List<HouseFacet>();
        Gothic.Cone(cone, new Vector2d(2, 3), 1, 1, 3, 4, HousePart.RoofDark);
        AssertClosed(cone, 2.0);   // a square pyramid with diagonals of 2 and height 3
        var buttress = new List<HouseFacet>();
        Gothic.Buttress(buttress, Front, 1, 4, 0.5, 0.6);
        AssertClosed(buttress, buttress.Count > 0 ? Volume(buttress) : 0);
        Assert.InRange(Volume(buttress), 0.3, 0.6 * 4 * 0.5);
        // it stands on the outer side of the wall
        Assert.All(buttress, f => Assert.True(f.A.y <= 1e-9 && f.B.y <= 1e-9 && f.C.y <= 1e-9));
    }

    private static double Volume(List<HouseFacet> facets) => facets.Sum(f =>
    {
        Vector3d a = f.A, b = f.B, c = f.C;
        if ((b - a).Cross(c - a).Dot(f.Outward) < 0) (b, c) = (c, b);
        return a.Dot(b.Cross(c)) / 6;
    });

    [Fact]
    public void AWindowStandsProudOfItsWall()
    {
        var facets = new List<HouseFacet>();
        Gothic.Window(facets, Front, 2, 1, 0.8, 1.8, true);
        Assert.Contains(facets, f => f.Part == HousePart.Glass);
        Assert.All(facets, f => Assert.True(f.A.y <= 1e-9 && f.B.y <= 1e-9 && f.C.y <= 1e-9, "behind the wall"));
        double top = facets.Where(f => f.Part == HousePart.Glass).Max(f => Math.Max(f.A.z, Math.Max(f.B.z, f.C.z)));
        Assert.Equal(2.8, top, 9);
    }

    [Fact]
    public void AStoneHouseKeepsItsRoofAndHasNoTimberFrame()
    {
        var block = new HouseBlock(new Vector2d[] { new(0, 0), new(5, 0), new(5, 7), new(0, 7) }) { WallHeight = 9, Slope = 1.8, Gables = new[] { 0, 2 }, Seed = 4 };
        var house = Gothic.StoneHouse(block, new StoneHouseStyle { Pinnacles = true, LitWindows = 1 });
        Assert.Equal(HouseRoof.Full, house.Roof);
        Assert.Equal(2, house.GablesBuilt);
        Assert.DoesNotContain(house.Facets, f => f.Part is HousePart.Timber or HousePart.Wall);
        Assert.Contains(house.Facets, f => f.Part == HousePart.Glass);
        Assert.All(house.Facets, f => Assert.True(f.A.IsFinite && f.B.IsFinite && f.C.IsFinite));
        Assert.NotNull(house.ChimneyTop);
        Assert.True(house.ChimneyTop!.Value.z > house.Top);
        // the plain house's lit attic window is gone: with no lit window there is no lit pane anywhere
        Assert.DoesNotContain(Gothic.StoneHouse(block, new StoneHouseStyle { LitWindows = 0 }).Facets, f => f.Part == HousePart.Glass);
        // the same plan gives the same house
        Assert.Equal(house.Facets, Gothic.StoneHouse(block, new StoneHouseStyle { Pinnacles = true, LitWindows = 1 }).Facets);
    }

    [Fact]
    public void AGableGetsItsWindowOnTheGableFace()
    {
        var block = new HouseBlock(new Vector2d[] { new(0, 0), new(5, 0), new(5, 7), new(0, 7) }) { WallHeight = 6, Slope = 1.8, Overhang = 0.3, Gables = new[] { 0 }, Seed = 4 };
        var house = Gothic.StoneHouse(block);
        Assert.Equal(1, house.GablesBuilt);
        var panes = house.Facets.Where(f => f.Part is HousePart.Glass or HousePart.DarkGlass && f.A.z > block.WallHeight).ToList();
        Assert.NotEmpty(panes);
        // in front of the face over the south wall, and below the ridge
        Assert.All(panes, f => Assert.InRange(f.A.y, -0.33, -0.29));
        Assert.All(panes, f => Assert.True(f.A.z < block.WallHeight + block.Slope * 2.5));
    }

    [Fact]
    public void CoursesStandOutALittleAndLeaveTheOpeningsFree()
    {
        var facets = new List<HouseFacet>();
        var openings = new[] { (1.0, 0.6, 2.0, 1.9) };
        Gothic.Ashlar(facets, Front, 4, 3, openings, new Random(3));
        Assert.True(facets.Count > 200);
        foreach (var f in facets)
            foreach (var p in new[] { f.A, f.B, f.C })
            {
                // the frame faces south: depth is -y
                Assert.InRange(-p.y, -1e-12, 0.03 + 1e-12);
                Assert.InRange(p.x, -1e-9, 4 + 1e-9);
                Assert.InRange(p.z, -1e-9, 3 + 1e-9);
            }
        foreach (var (x, z) in new[] { (1.5, 1.2), (1.02, 0.63), (1.98, 1.87) })
        {
            var ray = new Ray3d(new Vector3d(x, -5, z), Vector3d.AxisY);
            Assert.DoesNotContain(facets, f => new IntrRay3Triangle3(ray, new Triangle3d(f.A, f.B, f.C)).Find());
        }
        var again = new List<HouseFacet>();
        Gothic.Ashlar(again, Front, 4, 3, openings, new Random(3));
        Assert.Equal(facets, again);
    }

    [Fact]
    public void AVariedHouseClosesSomeWindowsAndNeverALitOne()
    {
        var block = new HouseBlock(new Vector2d[] { new(0, 0), new(9, 0), new(9, 9), new(0, 9) }) { WallHeight = 9, Seed = 2 };
        var plain = Gothic.StoneHouse(block, new StoneHouseStyle { LitWindows = 0 });
        var varied = Gothic.StoneHouse(block, new StoneHouseStyle { LitWindows = 0, Varied = true });
        Assert.Contains(varied.Facets, f => f.Part == HousePart.Door);
        Assert.DoesNotContain(plain.Facets, f => f.Part == HousePart.Door);
        Assert.DoesNotContain(Gothic.StoneHouse(block, new StoneHouseStyle { LitWindows = 1, Varied = true }).Facets, f => f.Part == HousePart.Door);
    }

    [Fact]
    public void ATowerIsAsHighAsAsked()
    {
        var facets = new List<HouseFacet>();
        Gothic.Tower(facets, new Vector2d(10, 80), 5, 20, 12);
        Assert.Equal(32, facets.Max(f => Math.Max(f.A.z, Math.Max(f.B.z, f.C.z))), 9);
        Assert.All(facets, f => Assert.True(f.A.IsFinite && f.B.IsFinite && f.C.IsFinite));
    }
}
