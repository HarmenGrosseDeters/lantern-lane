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
        // a slab of 4.0 by 0.55, bitten through: the shorter end has lost its hold
        var o = VigilLevelGeometry.CreateObstacle(1, "slab", ObstacleKind.BrittlePillar, new Vector2d[] { new(0, 0), new(4, 0), new(4, 0.55), new(0, 0.55) }, 2);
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
        Assert.True(s.Time - when > 0.1, $"announced {s.Time - when} before");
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
