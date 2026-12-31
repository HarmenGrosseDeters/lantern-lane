using Xunit;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Tests;

public class StoneBreakTests
{
    private static LevelObstacle Pillar => DuelRoom.Choir().Pillars[0];

    [Fact]
    public void NoStoneIsLostOrGained_FromAnySide()
    {
        var o = Pillar;
        int bitten = 0;
        for (int i = 0; i < 48; i++)
        {
            var dir = new Vector2d(Math.Cos(i * Math.PI / 24), Math.Sin(i * Math.PI / 24));
            var b = StoneBreak.Of(o, o.Center - dir * 1.7 + dir.Perp * (0.3 * Math.Sin(i)), dir);
            Assert.Equal(o.Polygon.Area, (b.Stays?.Area ?? 0) + b.Falls.Sum(f => f.Area), 0.02);
            if (b.Bite == null) continue;
            bitten++;
            Assert.True(b.Stays!.Area >= StoneBreak.Stands);
            // the bite is where the blow lands
            Assert.False(b.Stays.Contains(b.Impact + dir * 0.2));
        }
        Assert.Equal(48, bitten); // a whole pillar always survives the first blow
    }

    private static Vector2d Around(int k, int of = StoneBreak.Places) => new(Math.Cos(2 * Math.PI * k / of), Math.Sin(2 * Math.PI * k / of));

    private static LevelObstacle Stump(LevelObstacle o, StoneBreak b) => VigilLevelGeometry.CreateObstacle(o.Id, o.Name, o.Kind, b.Stays!.Outer.Vertices.ToArray(), o.ExtrudeHeight);

    /// <summary>Whoever sees a bitten pillar must be able to rely on it.</summary>
    [Fact]
    public void TheSecondBlowAlwaysFellsAPillar_WhereverBothLand()
    {
        var o = Pillar;
        for (int i = 0; i < StoneBreak.Places; i++)
        {
            var first = StoneBreak.Of(o, o.Center + Around(i) * 1.7, -Around(i));
            Assert.NotNull(first.Stays);
            var stump = Stump(o, first);
            for (int k = 0; k < 2 * StoneBreak.Places; k++)
            {
                var d = Around(k, 2 * StoneBreak.Places);
                Assert.Null(StoneBreak.Of(stump, o.Center + d * 1.7, -d).Stays);
            }
        }
    }

    /// <summary>The display keeps one set of solids for all pillars of the same outline.</summary>
    [Fact]
    public void TheSamePlaceBreaksTheSameWay_OnEveryPillar()
    {
        var all = DuelRoom.Choir().Pillars;
        for (int k = 0; k < StoneBreak.Places; k++)
        {
            var breaks = all.Select(o => StoneBreak.Of(o, o.Center + Around(k) * 1.7, -Around(k)).Moved(-o.Center)).ToList();
            foreach (var b in breaks.Skip(1))
            {
                Assert.Equal(breaks[0].Seed, b.Seed);
                Assert.True((b.Impact - breaks[0].Impact).Length < 1e-6);
                Assert.True((b.Before.Outer[0] - breaks[0].Before.Outer[0]).Length < 1e-6);
                Assert.All(b.Bite!.Vertices, v => Assert.Contains(breaks[0].Bite!.Vertices, w => (v - w).Length < 1e-6));
                Assert.All(b.Stays!.Outer.Vertices, v => Assert.True(Math.Sqrt(breaks[0].Stays!.Outer.DistanceSquared(v)) < 1e-3));
            }
        }
    }

    /// <summary>A ghost turns and drifts while it raises the pole. That must not change what is being prepared.</summary>
    [Fact]
    public void ASlightlyDifferentBlow_IsTheSameBreak()
    {
        var o = Pillar;
        var seen = new List<Vector2d>();
        for (int i = 0; i < 360; i++)
        {
            var d = new Vector2d(Math.Cos(i * Math.PI / 180), Math.Sin(i * Math.PI / 180));
            var b = StoneBreak.Of(o, o.Center + d * 1.7, -d);
            if (!seen.Any(p => (p - b.Impact).Length < 1e-9)) seen.Add(b.Impact);
        }
        Assert.Equal(StoneBreak.Places, seen.Count);
        var one = StoneBreak.Of(o, o.Center + new Vector2d(1.7, 0.03), new Vector2d(-1, 0));
        Assert.Same(one, StoneBreak.Of(o, o.Center + new Vector2d(1.6, -0.03), new Vector2d(-1, 0), one));
        Assert.NotSame(one, StoneBreak.Of(o, o.Center + new Vector2d(0, 1.7), new Vector2d(0, -1), one));
        // the outline has been cut anew: what was prepared for the old one no longer counts, even if the new one looks the same
        var anew = VigilLevelGeometry.CreateObstacle(o.Id, o.Name, o.Kind, o.Polygon.Outer.Vertices.ToArray(), o.ExtrudeHeight);
        Assert.NotSame(one, StoneBreak.Of(anew, o.Center + new Vector2d(1.7, 0.03), new Vector2d(-1, 0), one));
    }

    [Fact]
    public void ABlowExactlyOnACorner_BreaksTheNearSide()
    {
        var o = VigilLevelGeometry.CreateObstacle(1, "", ObstacleKind.BrittlePillar, new Vector2d[] { new(1, 0), new(0, 1), new(-1, 0), new(0, -1) }, 2);
        foreach (var d in new Vector2d[] { new(1, 0), new(0, 1), new(-1, 0), new(0, -1) })
            Assert.True((StoneBreak.Of(o, d * 1.5, -d).Impact - d).Length < 1e-9);
    }

    [Theory]
    [InlineData(6.0, 2.4)] // free floor: where the head of the pole comes down
    [InlineData(1.5, 1.15)] // a wall 1.5 in front of it: before the wall, not in it
    public void AHeavyBlow_StrikesTheFloorOnce(double free, double away)
    {
        var at = new Vector2d(9, free);
        var s = new DuelSimulation(null, 1, new[] { DuelGhost.Warden(at, at + new Vector2d(0, -1)) }) { Hunter = new Vector2d(9, free > 3 ? 3 : 11.5) };
        var g = s.Ghosts[0];
        s.StartAttack(g, GhostAttack.Slam);
        g.AttackDir = new Vector2d(0, -1);
        var struck = new List<Vector2d>();
        for (int i = 0; i < 90; i++)
        {
            if (g.Mood == GhostMood.Windup) (g.Position, g.AttackDir) = (at, new Vector2d(0, -1));
            s.Step(new DuelInput(Vector2d.Zero, at));
            struck.AddRange(s.Events.Where(e => e.Kind == DuelEventKind.FloorStruck).Select(e => e.At));
        }
        Assert.InRange((Assert.Single(struck) - at).Length, away - 0.05, away + 0.05);
        Assert.True(struck[0].y < at.y);
    }

    [Fact]
    public void AStumpThatIsTooSmall_ComesDownWhole()
    {
        var o = Pillar;
        for (int blows = 1; blows < 5; blows++)
        {
            var b = StoneBreak.Of(o, o.Center + new Vector2d(-1.7, 0), new Vector2d(1, 0));
            if (b.Stays == null)
            {
                Assert.Same(o.Polygon, Assert.Single(b.Falls));
                Assert.InRange(blows, 2, 3);
                return;
            }
            o = VigilLevelGeometry.CreateObstacle(o.Id, o.Name, o.Kind, b.Stays.Outer.Vertices.ToArray(), o.ExtrudeHeight);
        }
        Assert.Fail("it still stands");
    }

    [Fact]
    public void WhatTheBiteCutsOff_FallsAsWell()
    {
        // a slab of 5.0 by 0.55, bitten through: the shorter end has lost its hold
        var o = VigilLevelGeometry.CreateObstacle(1, "slab", ObstacleKind.BrittlePillar, new Vector2d[] { new(0, 0), new(5, 0), new(5, 0.55), new(0, 0.55) }, 2);
        var b = StoneBreak.Of(o, new Vector2d(1.4, -1), new Vector2d(0, 1));
        Assert.True(b.Stays!.Contains(new Vector2d(3.5, 0.3)));
        Assert.False(b.Stays.Contains(new Vector2d(0.2, 0.3)));
        Assert.Contains(b.Falls, f => f.Contains(new Vector2d(0.2, 0.3)));
        Assert.Equal(o.Polygon.Area, b.Stays.Area + b.Falls.Sum(f => f.Area), 0.02);
    }

    /// <summary>The display builds the pieces from what is announced; it must be the blow that lands.</summary>
    [Fact]
    public void WhatIsAnnounced_IsWhatHappens()
    {
        var at = Pillar.Center;
        var s = new DuelSimulation(null, 1, new[] { DuelGhost.Warden(at + new Vector2d(0, 1.6), at) }) { Hunter = at + new Vector2d(0, -1.8) };
        var g = s.Ghosts[0];
        s.StartAttack(g, GhostAttack.Slam);
        StoneBreak? announced = null;
        double when = 0;
        for (int i = 0; i < 80 && s.Pieces.Count == 0; i++)
        {
            Assert.All(s.Level.Obstacles, o => Assert.True(o.Active));
            if (s.Coming(g).FirstOrDefault() is { } b && (announced == null || !announced.Same(b))) (announced, when) = (b, s.Time);
            s.Step(new DuelInput(Vector2d.Zero, g.Position));
        }
        Assert.NotNull(announced);
        // from the first moment the pole goes up, not only once the blow can no longer turn
        Assert.InRange(when, 0, 0.05);
        Assert.True(s.Time - when > 0.5, $"announced {s.Time - when} before");
        Assert.All(s.Pieces, p => Assert.True(p.Break!.Same(announced!)));
        Assert.Equal(announced!.Stays!.Area, s.Level.Obstacles.First(o => o.Id == announced.ObstacleId).Polygon.Area, 1e-6);
    }

    [Fact]
    public void WhatIsBittenOff_SpringsAwayFromTheStump()
    {
        var at = Pillar.Center;
        var s = new DuelSimulation(null, 1, new[] { DuelGhost.Warden(at + new Vector2d(0, 1.6), at) }) { Hunter = at + new Vector2d(0, -1.8) };
        s.StartAttack(s.Ghosts[0], GhostAttack.Slam);
        for (int i = 0; i < 80 && s.Pieces.Count == 0; i++) s.Step(new DuelInput(Vector2d.Zero, at));
        Assert.True(s.Pieces.Count > 1);
        Assert.All(s.Pieces, p => Assert.True(p.Velocity.y > 1, $"{p.Velocity}"));
    }
}
