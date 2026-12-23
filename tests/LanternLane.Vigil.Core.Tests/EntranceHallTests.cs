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

    private static readonly Vector2d West = new(-1, 0);
    private static void Run(DuelSimulation s, double seconds, Vector2d move)
    {
        for (int i = 0; i < seconds * 60; i++) s.Step(new DuelInput(move, s.Hunter + new Vector2d(1, 1)));
    }

    [Fact]
    public void WhoWalksIn_FindsHimWaiting_AndNothingComesWhileTheyLookRound()
    {
        var s = EntranceHall.Enter("front", 3, beaten: false);
        Assert.Null(EntranceHall.Through(s.Hunter));
        Run(s, 20, Vector2d.Zero);
        Assert.False(EntranceHall.Wake(s));
        var he = Assert.Single(s.Ghosts);
        Assert.True(he.Asleep);
        Assert.Equal((he.MaxHp, DuelSimulation.FullHp), (he.Hp, s.Hp));
        // and out again
        Run(s, 1.5, West);
        Assert.Equal("front", EntranceHall.Through(s.Hunter));
        // the wall beside the door leads nowhere
        Assert.Null(EntranceHall.Through(s.Hunter + new Vector2d(0, 1.5)));
        Assert.Null(EntranceHall.Through(s.Hunter + new Vector2d(0, -1.5)));
    }

    [Fact]
    public void HeWakesWhenTheHunterComesNear_AndTheCameraIsAtRestBeforeHisFirstBlow()
    {
        for (uint seed = 1; seed <= 12; seed++)
        {
            var s = EntranceHall.Enter("front", seed, beaten: false);
            int steps = 0;
            while (!EntranceHall.Wake(s) && steps++ < 600) s.Step(new DuelInput((s.Ghosts[0].Position - s.Hunter).Normalized, s.Ghosts[0].Position));
            var he = s.Ghosts[0];
            Assert.False(he.Asleep);
            Assert.InRange(he.Position.Distance(s.Hunter), EntranceHall.WakesAt - 0.3, EntranceHall.WakesAt);
            Assert.False(EntranceHall.Wake(s));
            // out of reach of his longest blow, with room to spare
            Assert.True(he.Position.Distance(s.Hunter) > GhostAttack.Slam.Reach + 2);
            // the hunter runs on straight at him: the shortest time there can be
            double woke = s.Time, blow = 0, shade = 0;
            while (s.Time < woke + 15 && !s.Lost && (blow == 0 || shade == 0))
            {
                s.Step(new DuelInput((he.Position - s.Hunter).Length > 1.5 ? (he.Position - s.Hunter).Normalized : Vector2d.Zero, he.Position));
                if (blow == 0 && he.Mood == GhostMood.Attack) blow = s.Time - woke;
                if (shade == 0 && s.Ghosts.Count > 1) shade = s.Time - woke;
            }
            // the change between the two cameras takes 1.2 s
            Assert.True(blow > 1.6, $"seed {seed}: first blow {blow:0.00} s after he woke");
            Assert.True(shade == 0 || shade > 8.9, $"seed {seed}: the shade came {shade:0.0} s after he woke");
        }
    }

    [Fact]
    public void OnceHeIsBeatenTheHallStaysEmpty()
    {
        var s = EntranceHall.Enter("front", 5, beaten: true);
        Run(s, 20, Vector2d.Zero);
        Assert.Empty(s.Ghosts);
        Assert.False(EntranceHall.Wake(s));
        Run(s, 1.5, West);
        Assert.Equal("front", EntranceHall.Through(s.Hunter));
    }

    [Fact]
    public void TheQuietCameraStaysInsideTheHall()
    {
        var view = EntranceHall.Quiet();
        for (double x = 0.4; x < 17.7; x += 0.4)
            for (double y = 0.9; y < 12.7; y += 0.4)
            {
                var p = new Vector2d(x, y);
                var ahead = view.HeadingAt(p);
                var (back, _) = view.Choose(p, ahead);
                var eye = p - ahead * back;
                Assert.True(view.Allowed(eye), $"from {p} it stands at {eye}");
                Assert.True(ahead.y > 0.8, $"at {p} forward leads along {ahead}");
            }
    }
}
