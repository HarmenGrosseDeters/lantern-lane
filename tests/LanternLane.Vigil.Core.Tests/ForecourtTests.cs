using g3;
using LanternLane.Vigil.Core.Villa;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class ForecourtTests
{
    private static Vector2d WalkTowards(Vector2d from, Vector2d to, out string? door)
    {
        var p = from;
        door = null;
        for (int i = 0; i < 1200 && door == null && p.Distance(to) > 0.05; i++)
        {
            p = Forecourt.Walk(p, to - p, 1.0 / 60);
            door = Forecourt.Door(p);
        }
        return p;
    }

    [Fact]
    public void TheHunterWalksFromTheArchToTheFrontDoor()
    {
        var p = WalkTowards(Forecourt.Arrival, new Vector2d(5, 14.8), out var door);
        Assert.Null(door);
        WalkTowards(p, new Vector2d(20, Forecourt.FrontY), out door);
        Assert.Equal("front", door);
    }

    [Fact]
    public void ArrivingIsNoDoorAndNeitherIsTheRestOfTheEastWall()
    {
        Assert.Null(Forecourt.Door(Forecourt.Arrival));
        Assert.Equal(Forecourt.Arrival, Forecourt.Resolve(Forecourt.Arrival));
        WalkTowards(new Vector2d(13, 9), new Vector2d(20, 9), out var door);
        Assert.Null(door);
        // the arch stays shut behind the hunter
        var west = WalkTowards(Forecourt.Arrival, new Vector2d(-5, Forecourt.ArchY), out door);
        Assert.Null(door);
        Assert.Equal(Forecourt.BodyRadius, west.x, 9);
    }

    [Fact]
    public void NobodyWalksThroughTheWellOrTheNightLight()
    {
        foreach (var (middle, radius) in new[] { (Forecourt.Well, Forecourt.WellRadius), (Forecourt.NightLight, Forecourt.NightLightRadius) })
        {
            var p = middle - new Vector2d(3, 0.01);
            for (int i = 0; i < 300; i++)
            {
                p = Forecourt.Walk(p, Vector2d.AxisX, 1.0 / 60);
                Assert.True(p.Distance(middle) >= radius + Forecourt.BodyRadius - 1e-9, $"{p} is inside");
            }
            // and one gets round it rather than sticking to it
            Assert.True(p.x > middle.x + 1, $"stuck at {p}");
            Assert.True(Forecourt.Resolve(middle).Distance(middle) >= radius + Forecourt.BodyRadius - 1e-9);
        }
    }

    [Fact]
    public void StandingStillMovesNothing() => Assert.Equal(new Vector2d(3, 3), Forecourt.Walk(new Vector2d(3, 3), Vector2d.Zero, 1));
}
