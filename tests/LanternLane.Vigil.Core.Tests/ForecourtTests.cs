using g3;
using LanternLane.Vigil.Core;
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

    [Fact]
    public void NobodyStandsInTheBarrelsOrTheCartAtTheWalls()
    {
        var things = Forecourt.Barrels.Select(b => (At: b, Radius: Forecourt.BarrelRadius)).Concat(Forecourt.Cart).ToList();
        for (double x = 0; x <= Forecourt.Width; x += 0.05)
            for (double y = 12; y <= Forecourt.Depth; y += 0.05)
            {
                var p = Forecourt.Resolve(new Vector2d(x, y));
                Assert.InRange(p.x, Forecourt.BodyRadius - 1e-9, Forecourt.Width - Forecourt.BodyRadius + 1e-9);
                Assert.InRange(p.y, Forecourt.BodyRadius - 1e-9, Forecourt.Depth - Forecourt.BodyRadius + 1e-9);
                // two round places that touch can leave a hair of overlap after two passes
                foreach (var (at, radius) in things) Assert.True(p.Distance(at) >= radius + Forecourt.BodyRadius - 0.05, $"{p} from ({x}, {y}) is in the thing at {at}");
            }
    }

    [Fact]
    public void ComingThroughADoorOneStandsInsideItAndIsNotAtOnceGoneAgain()
    {
        var (at, facing) = Forecourt.Entry("front");
        Assert.Equal(at, Forecourt.Resolve(at));
        Assert.Null(Forecourt.Door(at));
        Assert.True(facing.x < 0);
        // back the way one came is out again
        WalkTowards(at, new Vector2d(20, Forecourt.FrontY), out var door);
        Assert.Equal("front", door);
        Assert.Equal(Forecourt.Arrival, Forecourt.Entry(null).At);
        Assert.Equal(Forecourt.Arrival, Forecourt.Entry("nowhere").At);
    }

    [Fact]
    public void HoldingForwardAfterComingOutOfTheFrontDoorLeadsAwayFromIt()
    {
        var view = new QuietView { Focus = p => Forecourt.Focus(p, "front") };
        var p = Forecourt.Entry("front").At;
        double start = p.x;
        for (int i = 0; i < 180; i++)
        {
            view.Follow(p, 1.0 / 60);
            p = Forecourt.Walk(p, view.Wish(new Vector2d(0, 1)), 1.0 / 60);
            Assert.Null(Forecourt.Door(p));
        }
        Assert.True(p.x < start - 5, $"only got to {p}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("front")]
    public void WhereverOneStandsWhatHidesTheHunterIsCloseEnoughToTheCameraToBeFaded(string? cameBy)
    {
        var bad = new List<string>();
        int places = 0;
        for (double x = 0.5; x < Forecourt.Width; x += 0.25)
            for (double y = 0.5; y < Forecourt.Depth; y += 0.25)
            {
                var p = new Vector2d(x, y);
                if (Forecourt.Resolve(p).Distance(p) > 1e-9) continue;
                places++;
                var view = new QuietView { Focus = q => Forecourt.Focus(q, cameBy), Blocked = Forecourt.Sight.Blocked };
                var (eye, _) = view.Follow(p, 0);
                var chest = new Vector3d(x, y, 1.0);
                // the room fades what is within 2 m of the lens; a wall farther from it would hide the hunter for good
                double t = Forecourt.Sight.First(eye, chest);
                if (t <= 1 && t * eye.Distance(chest) > 2.0) bad.Add($"({x}, {y}) at {t * eye.Distance(chest):0.00} m");
            }
        Assert.True(places > 2000);
        Assert.True(bad.Count <= places / 100, $"{bad.Count} of {places}: {string.Join(" ", bad.Take(12))}");
    }

    [Fact]
    public void TheCameraCostsLittle()
    {
        var view = new QuietView { Focus = q => Forecourt.Focus(q, null), Blocked = Forecourt.Sight.Blocked };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        const int n = 4000;
        // walking round the yard, through the places where many views are blocked
        for (int i = 0; i < n; i++) view.Follow(Forecourt.Resolve(new Vector2d(7.7 + 7.4 * Math.Cos(i * 0.01), 8 + 7.6 * Math.Sin(i * 0.013))), 1.0 / 60);
        Assert.True(watch.Elapsed.TotalMilliseconds / n < 0.5, $"{watch.Elapsed.TotalMilliseconds / n:0.000} ms a picture");
    }
}
