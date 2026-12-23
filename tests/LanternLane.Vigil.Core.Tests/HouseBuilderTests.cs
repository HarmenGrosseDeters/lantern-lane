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
