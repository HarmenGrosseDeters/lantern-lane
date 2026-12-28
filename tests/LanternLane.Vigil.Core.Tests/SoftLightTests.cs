using g3;
using LanternLane.Vigil.Core.SoftLight;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>Depth, soft shadows and rounded edges of the duel's cellar (docs/vigil/cellar-depth-trial.md).</summary>
public class SoftLightTests
{
    private static readonly AxisAlignedBox2d Room = new(-5, -2, 22, 10);
    private static PlanShadows Pillar() => new(Room, [new AxisAlignedBox2d(5, 0.2, 6, 0.8), new AxisAlignedBox2d(11, 0.2, 12, 0.8)]);

    [Fact]
    public void BehindAPillar_ItIsDark_AndBesideIt_ItIsLight()
    {
        var light = Pillar().From(new Vector2d(5.5, -1), 0.2);
        Assert.Equal(0, PlanShadows.At(light, new Vector2d(5.5, 1.5)), 6);
        Assert.Equal(1, PlanShadows.At(light, new Vector2d(8.5, 0.5)), 6);
        Assert.Equal(1, PlanShadows.At(light, new Vector2d(5.5, 0.1)), 6);
    }

    [Fact]
    public void ShadowEdges_GetSofterWithTheDistance()
    {
        var light = Pillar().From(new Vector2d(4, -1), 0.2);
        double near = Soft(1.2), far = Soft(5);
        Assert.True(near > 0, "The edge near the pillar is hard.");
        Assert.True(far > near * 1.8, $"{near:0.00} m near, {far:0.00} m far");

        double Soft(double z)
        {
            int half = 0;
            for (double x = 4; x < 14; x += 0.01) if (PlanShadows.At(light, new Vector2d(x, z)) is > 0.02 and < 0.98) half++;
            return half * 0.01;
        }
    }

    [Fact]
    public void ShadowsMoveSmoothly_WhenTheLampDoes()
    {
        var room = Pillar();
        double last = -1;
        for (double x = 2; x < 9; x += 0.02)
        {
            double now = PlanShadows.At(room.From(new Vector2d(x, -1), 0.25), new Vector2d(5.5, 3));
            if (last >= 0) Assert.True(Math.Abs(now - last) < 0.12, $"jumps from {last:0.00} to {now:0.00} at {x:0.00}");
            last = now;
        }
    }

    [Fact]
    public void ALampInsideOfSomething_GivesNoMap() => Assert.Empty(Pillar().From(new Vector2d(5.5, 0.5), 0.2));

    [Fact]
    public void ACutOut_FacesOutwardsAtTheEdge_AndTheViewerInTheMiddle()
    {
        var r = Rounded.Of(new GeneralPolygon2d(new Polygon2d(new Vector2d[] { new(0, 0), new(100, 0), new(100, 100), new(0, 100) })), 20, 10);
        for (int i = 0; i < r.Points.Length; i++)
        {
            var (p, t) = (r.Points[i], r.Tilt[i]);
            if (p.x is > 25 and < 75 && p.y is > 25 and < 75) Assert.True(t.Length < 1e-9);
            if (p.x < 1e-9 && p.y is > 25 and < 75) Assert.True(t.x < -0.95 && Math.Abs(t.y) < 0.2);
        }
        Assert.Contains(r.Points, p => p.x is > 25 and < 75 && p.y is > 25 and < 75);
    }

    [Fact]
    public void DeeperPlaces_LieFurtherBack_AndTheMiddleStays()
    {
        double near = Depth.OnFloor(600, 608, 345, 0.8), far = Depth.OnFloor(450, 608, 345, 0.8);
        Assert.True(far < near && near < 1);
        Assert.True(Depth.Behind(far) > Depth.Behind(near));
        Assert.Equal(0, Depth.Behind(1), 9);
        Assert.Equal(8, Depth.Along(8, 8, far), 9);
    }
}
