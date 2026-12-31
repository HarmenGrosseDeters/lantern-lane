using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>A gap in the railing of a gallery: down through it in one step, never back up.</summary>
public class DuelDropTests
{
    /// <summary>A gallery along the east wall as the library has it: 1.5 m high, x 16 to 19.5, with a gap from y 6 to 8 in the wall that divides it off.</summary>
    private static DuelSimulation Library(Vector2d hunter, params DuelGhost[] ghosts)
    {
        var outer = new Polygon2d(new[] { new Vector2d(4.4, 3), new(15.4, 3), new(15.4, 1), new(19.5, 1), new(19.5, 10), new(15.4, 10), new(15.4, 14.8), new(4.4, 14.8) });
        var wall = VigilLevelGeometry.CreateObstacle(1, "Brüstung", ObstacleKind.SolidWall, new Vector2d[] { new(15.4, 1), new(16, 1), new(16, 10), new(15.4, 10) }, 2.8);
        return new DuelSimulation(new DuelRoom(outer, new[] { wall }, hunter, new Vector2d(10, 8)) { Ledge = new Ledge(new Segment2d(new Vector2d(16, 6), new Vector2d(16, 8)), -Vector2d.AxisX, 1.6, 1.5) }, 1, ghosts);
    }

    private static List<DuelEvent> Walk(DuelSimulation s, Vector2d way, double seconds, bool dodge = false)
    {
        var told = new List<DuelEvent>();
        for (int i = 0; i < seconds / DuelSimulation.Dt; i++)
        {
            s.Step(new DuelInput(way, s.Hunter + way, Dodge: dodge && i == 0));
            told.AddRange(s.Events);
        }
        return told;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OutThroughTheGap_TheHunterLandsInTheRoom(bool dodge)
    {
        var s = Library(new(17.2, 7));
        double? last = null;
        bool fell = false;
        for (int i = 0; i < 120; i++)
        {
            s.Step(new DuelInput(-Vector2d.AxisX, s.Hunter - Vector2d.AxisX, Dodge: dodge && i == 0));
            if (s.Aloft is { } high)
            {
                fell = true;
                Assert.InRange(high, 0, last ?? 1.5);
                Assert.True(last == null || high < last);
                last = high;
                Assert.True(s.Safe > 0);
                // in the plan they are inside the wall now: the light stays what it was above
                Assert.True(s.Light.IsDark(new(8, 12)));
                Assert.True(double.IsFinite(s.Hunter.x));
            }
            else if (fell) break;
        }
        Assert.True(fell);
        Assert.InRange(last!.Value, 0, 0.15);
        Assert.InRange(s.Hunter.x, 13, 15.4 - DuelSimulation.HunterRadius);
        Assert.Equal(7, s.Hunter.y, 6);
        Assert.Contains(s.Events, e => e.Kind == DuelEventKind.Landed && e.Amount == 1.5);
        Assert.Equal(HunterState.Free, s.State);
        // the light is that of the room again
        s.Step(new DuelInput(Vector2d.Zero, new(8, 7)));
        Assert.True(s.Light.IsLit(new(12.5, 7)));
    }

    [Fact]
    public void NobodyGetsBackUp_AndTheRailingHoldsBesideTheGap()
    {
        var below = Library(new(14, 7));
        Assert.DoesNotContain(Walk(below, Vector2d.AxisX, 2), e => e.Kind == DuelEventKind.Dropped);
        Assert.DoesNotContain(Walk(below, Vector2d.AxisX, 1, dodge: true), e => e.Kind == DuelEventKind.Dropped);
        Assert.True(below.Hunter.x < 15.4);
        // nor does one fall again while walking on into the room
        Assert.DoesNotContain(Walk(below, -Vector2d.AxisX, 1), e => e.Kind == DuelEventKind.Dropped);
        var beside = Library(new(17.2, 4));
        Assert.DoesNotContain(Walk(beside, -Vector2d.AxisX, 2), e => e.Kind == DuelEventKind.Dropped);
        Assert.True(beside.Hunter.x > 16);
        // along the gap, or standing in it, is not over the edge
        var along = Library(new(16.45, 5));
        Assert.DoesNotContain(Walk(along, Vector2d.AxisY, 1.2), e => e.Kind == DuelEventKind.Dropped);
        var stands = Library(new(16.45, 7));
        Assert.DoesNotContain(Walk(stands, Vector2d.Zero, 1), e => e.Kind == DuelEventKind.Dropped);
    }

    [Fact]
    public void TheWallHoldsTheLightBack_AlsoWhereItDividesTheRoomCompletely()
    {
        var s = Library(new(17.2, 7));
        s.Step(new DuelInput(Vector2d.Zero, new(10, 7)));
        Assert.True(s.Light.IsLit(new(17.5, 3)));
        foreach (var p in new Vector2d[] { new(12, 7), new(8, 12), new(6, 4) }) Assert.True(s.Light.IsDark(p), $"{p} is lit through the wall");
        // and the other way round
        s = Library(new(13, 7));
        s.Step(new DuelInput(Vector2d.Zero, new(17, 7)));
        Assert.True(s.Light.IsLit(new(8, 12)));
        Assert.True(s.Light.IsDark(new(17.5, 7)));
    }

    [Fact]
    public void WhoeverWaitsBelow_HearsIt()
    {
        // it looks away and has lost the hunter
        var guard = DuelGhost.Guard(new(8, 12), new(6, 13));
        guard.Mood = GhostMood.Search;
        guard.KnowsAge = 9;
        var s = Library(new(17.2, 7), guard);
        Walk(s, -Vector2d.AxisX, 0.2);
        while (s.State != HunterState.Free || s.Hunter.x > 16)
        {
            Assert.True(guard.Knows.Distance(new(14.4, 7)) > 3, $"it knew before: {guard.Knows}, {s.State}");
            s.Step(new DuelInput(-Vector2d.AxisX, new(5, 7), ShutterHeld: true));
        }
        Assert.True(guard.Knows.Distance(s.Hunter) < 1.5, $"it looks at {guard.Knows}");
    }

    [Fact]
    public void AGapNobodyUses_ChangesNothing()
    {
        foreach (uint seed in new uint[] { 1, 4 })
        {
            string Play(DuelRoom room)
            {
                var s = new DuelSimulation(room, seed);
                var (r, m) = (new Random(5), new Dictionary<string, double>());
                while (!s.Won && !s.Lost && s.Time < 60) s.Step(DuelBots.Adapting(s, r, m));
                return $"{s.Time:R} {s.Hp:R} {s.Hunter.x:R} {s.Hunter.y:R}";
            }
            Assert.Equal(Play(DuelRoom.Choir()), Play(DuelRoom.Choir() with { Ledge = new Ledge(new Segment2d(new Vector2d(50, 0), new Vector2d(50, 2)), Vector2d.AxisX, 1.6, 1.5) }));
        }
    }
}
