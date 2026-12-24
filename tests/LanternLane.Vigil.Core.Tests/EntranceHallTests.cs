using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The villa's entrance hall: the ground plan holds together, and the Küster's fight in it is neither a gift nor a wall.</summary>
public class EntranceHallTests
{
    private static DuelSimulation Fight(uint seed) => EntranceHall.Fight(seed);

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
        Assert.InRange(varied.Count(r => r.Won), (int)(n * 0.6), (int)(n * 0.95));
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

    /// <summary>Beats him at once and lets him run; <paramref name="watch"/> sees every step.</summary>
    private static DuelSimulation Beaten(uint seed, Action<DuelSimulation>? watch = null, Vector2d? from = null)
    {
        var s = Fight(seed);
        var he = s.Ghosts[0];
        if (from is { } at)
        {
            he.Position = at;
            s.Ghosts.Add(DuelGhost.Shade(new Vector2d(15, 6), 2));
        }
        s.ImpactGhost(he, 9999);
        for (int i = 0; i < 60 * 15 && !s.Won; i++)
        {
            s.Step(new DuelInput(Vector2d.Zero, he.Position));
            watch?.Invoke(s);
        }
        return s;
    }

    [Fact]
    public void HeFleesUpTheStair_ThroughTheRoom_AndNothingTouchesHim()
    {
        // from the open floor and from behind each pier, with a shade in the room
        foreach (var (seed, from) in new (uint, Vector2d)[] { (1, new(9, 9)), (2, new(13.4, 2.6)), (3, new(6.6, 3.4)), (4, new(8.2, 1)), (5, new(16.8, 12)), (6, new(12, 3.4)) })
        {
            var told = new List<DuelEventKind>();
            var last = from;
            // the thinking figure that stands on the landing (ChoirPlace.Hall.Furniture)
            var figure = new Vector2d(1.2, 14.5);
            double fastest = 0, nearest = 99;
            double hp = 0;
            var s = Beaten(seed, s =>
            {
                var he = s.Ghosts[0];
                told.AddRange(s.Events.Select(e => e.Kind));
                fastest = Math.Max(fastest, he.Position.Distance(last) / DuelSimulation.Dt);
                last = he.Position;
                nearest = Math.Min(nearest, he.Position.Distance(figure));
                hp = s.Hp;
                if (he.FleesPast == 0)
                {
                    Assert.True(s.Level.OuterBoundary.Contains(he.Position));
                    Assert.All(s.Level.Obstacles.Where(o => o.Active), o => Assert.False(o.Polygon.Contains(he.Position)));
                }
                Assert.True(he.Asleep);
                Assert.False(s.Ghosts[1].Alive);
            }, from);
            Assert.True(s.Won, $"seed {seed}: he is at {s.Ghosts[0].Position}");
            Assert.Equal(DuelSimulation.FullHp, hp);
            Assert.InRange(fastest, 2, DuelSimulation.FleesAt + 0.1);
            Assert.InRange(s.Time, 4, 11);
            Assert.True(EntranceHall.Flight[^1].Distance(s.Ghosts[0].Position) < 0.2);
            Assert.Equal(1, told.Count(k => k == DuelEventKind.GrilleTorn));
            Assert.True(nearest > 1.1, $"seed {seed}: {nearest:0.00} m from the figure on the landing");
            Assert.Equal(1, told.Count(k => k == DuelEventKind.Won));
            Assert.Equal(2, s.Ghosts.Count);
        }
    }

    [Fact]
    public void WhatEndsTheFight_AStoneThatFallsOnHim_DoesNotKeepHimFromFleeing()
    {
        var s = Fight(3);
        var he = s.Ghosts[0];
        s.ImpactGhost(he, 9999, 1);
        Assert.Equal(GhostMood.Flee, he.Mood);
        // nor does one that hits him on the way
        for (int i = 0; i < 30; i++) s.Step(new DuelInput(Vector2d.Zero, he.Position));
        s.ImpactGhost(he, 50, 1);
        Assert.Equal(GhostMood.Flee, he.Mood);
        for (int i = 0; i < 900 && !s.Won; i++)
        {
            Assert.False(EntranceHall.Wake(s));
            s.Step(new DuelInput(Vector2d.Zero, he.Position));
        }
        Assert.True(s.Won);
    }

    [Fact]
    public void TheFirstVisit_OneHelperInPlate_IsWonByASlowPlayerWhoReads_AndNotByMashing()
    {
        const int n = 24;
        int Won(DuelBots.Bot bot, bool teach = false) => Enumerable.Range(1, n).AsParallel().Count(i =>
            DuelBots.Play(bot, (uint)i, 150, null, s => EntranceHall.FirstFight(s, teach ? new GuardTeacher() : null)).Won);
        // blinding is the new thing here: this player does not know it yet
        Assert.InRange(Won(DuelBots.Slow(Lesson.Dodge, Lesson.Strike, Lesson.Cut), teach: true), (int)(n * 0.8), n);
        Assert.InRange(Won(DuelBots.Adapting), (int)(n * 0.8), n);
        Assert.InRange(Won(DuelBots.Mash), 0, 2);

        // he sleeps, wakes when somebody comes near, and nobody else comes
        var s = EntranceHall.Enter("front", 2, beaten: false, first: true);
        Assert.Equal(new[] { GhostKind.Warden }, s.Ghosts.Select(g => g.Kind));
        foreach (var g in s.Ghosts)
        {
            Assert.True(g.Asleep);
            Assert.True(s.Level.ResolveCircleCollision(g.Position, g.Radius).Distance(g.Position) < 1e-9, $"{g.Kind} stands in stone");
        }
        Assert.False(EntranceHall.Wake(s));
        for (int i = 0; i < 1200; i++) s.Step(new DuelInput(Vector2d.Zero, s.Ghosts[0].Position));
        Assert.Equal(DuelSimulation.FullHp, s.Hp);
        for (int i = 0; i < 900 && !EntranceHall.Wake(s); i++) s.Step(new DuelInput((s.Ghosts[0].Position - s.Hunter).Normalized, s.Ghosts[0].Position));
        Assert.All(s.Ghosts, g => Assert.False(g.Asleep));
        for (int i = 0; i < 1500; i++) s.Step(new DuelInput(Vector2d.Zero, s.Ghosts[0].Position));
        Assert.Single(s.Ghosts);
    }

    [Fact]
    public void ThePieceTheHunterCutOff_BecomesArmour_AndWhoeverCutNothingGetsTheRim()
    {
        var rim = Beaten(1).Loot!;
        Assert.False(rim.Cut);
        Assert.Equal(0.08, rim.Guards);

        // a whole fight in which the blade opened the plate
        var s = Enumerable.Range(1, 20).Select(i => DuelBots.Play(DuelBots.Adapting, (uint)i, 150, null, Fight)).First(r => r.Won && !r.Sim.Loot!.Taken).Sim;
        var loot = s.Loot!;
        Assert.True(loot.Cut);
        Assert.InRange(loot.Guards, 0.10, 0.20);
        Assert.Equal(s.Pieces.Where(p => p.Iron).Max(p => Math.Abs(p.Ring.SignedArea)), Math.Abs(loot.Piece.Ring.SignedArea));

        // it lies where one can stand, and is only taken by going there
        foreach (var (sim, piece) in new[] { (s, loot), (Beaten(1), null) })
        {
            var at = (piece ?? sim.Loot!).At;
            Assert.False((piece ?? sim.Loot!).Taken);
            Assert.True(sim.Level.ResolveCircleCollision(at, DuelSimulation.HunterRadius).Distance(at) < DuelSimulation.PicksUpAt);
            for (int i = 0; i < 600 && !sim.Loot!.Taken; i++) sim.Step(new DuelInput((at - sim.Hunter).Normalized, at));
            Assert.True(sim.Loot!.Taken);
            Assert.Equal(sim.Loot.Guards, sim.ArmourShare);
        }
    }

    [Fact]
    public void ArmourTakesItsShareOfEveryBlow()
    {
        double Lost(double share)
        {
            var s = Fight(4);
            s.ArmourShare = share;
            while (s.HitsTaken == 0 && s.Time < 30) s.Step(new DuelInput(Vector2d.Zero, s.Ghosts[0].Position));
            return DuelSimulation.FullHp - s.Hp;
        }
        double bare = Lost(0);
        Assert.True(bare > 10);
        Assert.Equal(bare * 0.8, Lost(0.2), 9);
    }
}
