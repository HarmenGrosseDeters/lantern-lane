using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The villa's entrance hall: the ground plan holds together, and the Küster's fight in it is neither a gift nor a wall.</summary>
public class EntranceHallTests
{
    private static DuelSimulation Fight(uint seed) => new(EntranceHall.Room(), seed);

    [Fact]
    public void EveryDoor_StandsInAWall_WithRoomInFrontOfIt()
    {
        var room = EntranceHall.Room();
        var walls = Enumerable.Range(0, room.Outer.VertexCount).Select(room.Outer.Segment).ToArray();
        Assert.Equal(EntranceHall.Doors.Count, EntranceHall.Doors.Select(d => d.Name).Distinct().Count());
        foreach (var (name, at) in EntranceHall.Doors)
        {
            var wall = walls.MinBy(w => w.DistanceSquared(at));
            Assert.True(wall.DistanceSquared(at) < 1e-9, $"{name} stands {Math.Sqrt(wall.DistanceSquared(at)):0.00} m off the wall");
            // half a door and its frame fit between the corners
            Assert.True(Math.Min(at.Distance(wall.P0), at.Distance(wall.P1)) >= 1, $"{name} sits in a corner");
            foreach (var pier in room.Pillars)
                Assert.True(pier.Polygon.Outer.Vertices.Min(v => v.Distance(at)) > 2, $"{pier.Id} stands in front of {name}");
        }
    }

    [Fact]
    public void BothFightersStartInTheOpen_AndThePiersCanBreak()
    {
        var room = EntranceHall.Room();
        Assert.Equal(2, room.Pillars.Count);
        Assert.All(room.Pillars, o => Assert.Equal(ObstacleKind.BrittlePillar, o.Kind));
        foreach (var start in new[] { room.Hunter, room.Warden })
        {
            Assert.True(room.Outer.Contains(start));
            Assert.All(room.Pillars, o => Assert.True(o.Polygon.Outer.Vertices.Min(v => v.Distance(start)) > 1.5));
        }
        // seen from the front door both piers leave a way to the stair
        Assert.All(room.Pillars, o => Assert.True(o.Polygon.Outer.Vertices.Min(v => v.y) > 3));
    }

    [Fact]
    public void VariedPlayWins_OneRepeatedAnswerDoesNot_AndEveryFightEnds()
    {
        const int n = 24;
        DuelBots.Result[] Play(DuelBots.Bot bot) => Enumerable.Range(1, n).AsParallel().Select(i => DuelBots.Play(bot, (uint)i, 150, null, Fight)).ToArray();
        var varied = Play(DuelBots.Adapting);
        Assert.InRange(varied.Count(r => r.Won), (int)(n * 0.5), (int)(n * 0.95));
        Assert.DoesNotContain(varied, r => !r.Won && !r.Lost);
        // his blows reach the piers here too
        Assert.Contains(varied, r => r.Sim.Level.Obstacles.Any(o => o.Kind == ObstacleKind.BrittlePillar && !o.Active));
        foreach (var habit in new[] { Habit.Glare, Habit.DodgeLeft, Habit.DodgeRight, Habit.DodgeBack })
        {
            int won = Play(DuelBots.Always(habit)).Count(r => r.Won);
            Assert.True(won <= n * 0.45, $"always {habit} wins {won} of {n}");
        }
        Assert.DoesNotContain(Play(DuelBots.Idle), r => r.Won);
    }
}
