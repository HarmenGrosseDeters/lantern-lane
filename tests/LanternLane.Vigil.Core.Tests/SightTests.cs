using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>When a high pillar has to become see-through. The camera stands south of the fight at a height of 5.2 m, as in the game.</summary>
public class SightTests
{
    private static readonly Vector2d Camera = new(9, -1);

    private static double Hides(Vector2d shaft, Vector2d place, double height = 0.9) => Sight.Hides(Camera, 5.2, shaft, 0.6, 2.24, place, height);

    [Fact]
    public void AShaftInTheLineOfSight_HidesFully_OneBesideItNotAtAll()
    {
        Assert.Equal(1, Hides(new(9, 4), new(9, 7)), 9);
        Assert.Equal(1, Hides(new(9.5, 4), new(9, 7)), 9);
        Assert.Equal(0, Hides(new(11.5, 4), new(9, 7)), 9);
        Assert.Equal(0, Hides(new(6.5, 4), new(9, 7)), 9);
    }

    [Fact]
    public void AShaftBehindTheFighter_OrBehindTheCamera_HidesNothing()
    {
        // without a foot, so that only the order along the line of sight decides
        double Bare(double y) => Sight.Hides(Camera, 5.2, new(9, y), 0.6, -10, new(9, 7), 0.9);
        Assert.Equal(1, Bare(4), 9);
        Assert.Equal(0, Bare(8), 9);
        Assert.Equal(0, Bare(-3), 9);
        Assert.Equal(0, Bare(-0.8), 9);
        Assert.Equal(0, Hides(Camera, Camera), 9);
    }

    [Fact]
    public void RightBeforeTheFighter_OnlyTheFootIsInTheWay()
    {
        // so close, the line to the figure passes below the top of the foot
        Assert.Equal(0, Hides(new(9, 6.4), new(9, 7), 0), 9);
        Assert.Equal(1, Hides(new(9, 4), new(9, 7), 0), 9);
    }

    [Fact]
    public void ItOpensGraduallyFromTheSide()
    {
        double last = 1;
        for (double x = 9; x < 12; x += 0.05)
        {
            double h = Hides(new(x, 4), new(9, 7));
            Assert.InRange(h, last - 0.15, last);
            last = h;
        }
        Assert.Equal(0, last, 9);
        // a whole figure is wider than its middle: the shaft opens before its edge reaches it
        Assert.True(Hides(new(9.9, 4), new(9, 7)) > 0.5);
    }

    [Fact]
    public void ThePlaceOfABlow_AndTheGroundBetweenTheTwo_Matter()
    {
        var s = new DuelSimulation { Hunter = new(9, 5) };
        var g = s.Ghosts[0];
        (g.Position, g.Cooldown) = (new(9, 8), 60);
        var quiet = Sight.Matters(s).ToList();
        Assert.Equal(3, quiet.Count);
        Assert.Contains(quiet, p => (p.At - new Vector2d(9, 6.5)).Length < 1e-9);
        s.StartAttack(g, GhostAttack.Slam);
        var blow = Sight.Matters(s).Skip(3).ToList();
        Assert.NotEmpty(blow);
        Assert.All(blow, p => Assert.True((p.At - g.Position).Length > 0.3 && p.Height == 0));
        g.Position = new(9, 12);
        Assert.DoesNotContain(Sight.Matters(s), p => (p.At - new Vector2d(9, 8.5)).Length < 1e-9);
    }
}
