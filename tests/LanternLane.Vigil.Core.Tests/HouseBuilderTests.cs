using gs;
using g3;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class HouseBuilderTests
{
    public static IEnumerable<object[]> Names() => HousePlans.All.Select(h => new object[] { h.Name });

    private static HouseBlock[] Plan(string name) => HousePlans.All.First(h => h.Name == name).Blocks;

    [Theory]
    [MemberData(nameof(Names))]
    public void EveryPlanGetsItsWholeRoofWithAllGables(string name)
    {
        foreach (var block in Plan(name))
        {
            var house = HouseBuilder.Build(block);
            Assert.True(house.Roof == HouseRoof.Full, $"{house.Roof}: {house.Refusal}");
            Assert.Equal(block.Gables.Length, house.GablesBuilt);
            Assert.Equal("", MeshRobustRepair.NotCleanReason(house.RoofSolid!, true));
            Assert.All(house.Facets, f => Assert.True(f.A.IsFinite && f.B.IsFinite && f.C.IsFinite));
            Assert.All(house.Facets, f => Assert.InRange(Math.Max(f.A.z, Math.Max(f.B.z, f.C.z)), 0, house.Top + 0.3));
        }
    }

    /// <summary>A gable is a face standing upright; without it the same edge carries a sloped hip.</summary>
    [Fact]
    public void AGableStandsUprightOverItsEdge()
    {
        var block = Plan("cottage")[0];
        static int Upright(DMesh3 m) => m.TriangleIndices().Count(t => Math.Abs(m.GetTriNormal(t).z) < 1e-9);
        var gabled = HouseBuilder.Build(block);
        var hipped = HouseBuilder.Build(block with { Gables = Array.Empty<int>() });
        Assert.Equal(2, Upright(gabled.RoofSolid!));
        Assert.Equal(0, Upright(hipped.RoofSolid!));
        Assert.Equal(hipped.RoofSolid!.GetBounds().Max.z, gabled.RoofSolid!.GetBounds().Max.z, 9);
    }

    /// <summary>Over a long edge there is no hip triangle to turn; the roof stays hipped there and says so.</summary>
    [Fact]
    public void AnEdgeThatCannotCarryAGableKeepsItsHip()
    {
        var house = HouseBuilder.Build(Plan("cottage")[0] with { Gables = new[] { 0 } });
        Assert.Equal(HouseRoof.Hipped, house.Roof);
        Assert.Equal(0, house.GablesBuilt);
        Assert.Equal("", MeshRobustRepair.NotCleanReason(house.RoofSolid!, true));
    }

    [Fact]
    public void ARefusedRoofBecomesAFlatRoof()
    {
        var house = HouseBuilder.Build(Plan("farmhouse")[0], new StraightSkeleton2dOptions { MaxWorkSteps = 1 });
        Assert.Equal(HouseRoof.Flat, house.Roof);
        Assert.Null(house.RoofSolid);
        Assert.NotEqual("", house.Refusal);
        Assert.Contains(house.Facets, f => f.Part == HousePart.Roof);
    }

    /// <summary>A slot narrower than twice the overhang closes up, so the roof is built flush with the walls instead.</summary>
    [Fact]
    public void ANarrowSlotLosesTheOverhang()
    {
        var u = new[] { new Vector2d(0, 0), new(8, 0), new(8, 6), new(4.2, 6), new(4.2, 2), new(3.8, 2), new(3.8, 6), new(0, 6) };
        var house = HouseBuilder.Build(new HouseBlock(u));
        Assert.Equal(HouseRoof.NoOverhang, house.Roof);
        Assert.Equal("", MeshRobustRepair.NotCleanReason(house.RoofSolid!, true));
    }
}

public class VillageTests
{
    private static readonly Village.Plot[] Plots = { new("cottage", 0, 0, 0, 30), new("farmhouse", 20, 0, -2, -20), new("hall", 40, 0, 0, 0) };

    [Fact]
    public void TheSameSeedLaysTheSameVillage()
    {
        static List<HouseFacet> All(int seed) => Village.Lay(Plots, seed).SelectMany(h => h.Facets).ToList();
        Assert.Equal(All(5), All(5));
        Assert.NotEqual(All(5), All(6));
    }

    [Fact]
    public void HousesDifferAndSomeWindowsAreDark()
    {
        var village = Village.Lay(Plots, 5);
        var parts = village.SelectMany(h => h.Facets).Select(f => f.Part).ToHashSet();
        Assert.Contains(HousePart.Glass, parts);
        Assert.Contains(HousePart.DarkGlass, parts);
        Assert.NotEqual(village[0].Tone, village[1].Tone);
        // the farmhouse stands two metres lower: its footing starts there
        Assert.Equal(-2, village[1].Facets.Min(f => Math.Min(f.A.z, Math.Min(f.B.z, f.C.z))), 6);
    }

    /// <summary>The count is written down, so that a choice that changes from run to run cannot pass.</summary>
    [Fact]
    public void TheDarkWindowsAreTheSameInEveryRun()
    {
        var plan = HousePlans.All.First(h => h.Name == "cottage").Blocks[0];
        var facets = HouseBuilder.Build(plan with { DarkWindows = 0.5, Seed = 3 }).Facets;
        Assert.Equal(35, facets.Count(f => f.Part == HousePart.DarkGlass));
    }

    [Fact]
    public void AFootprintIsTurnedAndSetDownWithItsHouse()
    {
        var at = Village.Lay(new Village.Plot[] { new("cottage", 10, 5, 0, 90) }, 5)[0].Footprints.Single();
        var box = new AxisAlignedBox2d(at[0]);
        foreach (var p in at) box.Contain(p);
        // the cottage is 8 by 5 metres, turned by a quarter
        Assert.Equal(5, box.Width, 9);
        Assert.Equal(8, box.Height, 9);
        Assert.Equal(10, box.Center.x, 9);
    }

    /// <summary>A sunken roof keeps its walls and only comes down above them.</summary>
    [Fact]
    public void ASunkenRoofComesDownInTheMiddleOnly()
    {
        var plan = HousePlans.All.First(h => h.Name == "cottage").Blocks[0];
        var straight = HouseBuilder.Build(plan).Facets;
        var sunken = HouseBuilder.Build(plan with { Sag = 0.5 }).Facets;
        Assert.Equal(straight.Count, sunken.Count);
        var drop = straight.Zip(sunken, (a, b) => (From: a.A, By: a.A.z - b.A.z)).ToList();
        Assert.All(drop, d => Assert.InRange(d.By, 0, 0.5));
        Assert.All(drop.Where(d => d.From.z <= plan.WallHeight), d => Assert.Equal(0, d.By));
        Assert.Contains(drop, d => d.By > 0.3);
    }
}
