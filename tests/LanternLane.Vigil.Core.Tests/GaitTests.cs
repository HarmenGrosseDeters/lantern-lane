using g3;
using LanternLane.Vigil.Core.Bend;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class GaitTests
{
    [Theory]
    [InlineData(120)]
    [InlineData(340)]
    [InlineData(420)]
    public void Foot_on_the_ground_does_not_slide(double speed)
    {
        var g = new Gait();
        const double dt = 1 / 240.0;
        double body = 0, most = 0;
        Vector2d? last = null;
        int flat = 0;
        for (int i = 0; i < 2400; i++)
        {
            g.Pass(speed, dt);
            body += speed * dt;
            var f = g.At(0);
            // between the two rolls the whole sole stands still
            bool still = f.Down && f.Turn == 0;
            var here = new Vector2d(body + f.Ankle.x, f.Ankle.y);
            if (still && last is { } l) { most = Math.Max(most, here.Distance(l)); flat++; }
            last = still ? here : null;
        }
        Assert.True(flat > 300);
        Assert.True(most < 1e-6, $"{most}");
    }

    [Fact]
    public void Feet_never_jump_and_never_go_through_the_ground()
    {
        var g = new Gait();
        g.Pass(340, 0);     // the length of a step follows from the speed
        var last = g.At(0);
        for (int i = 0; i < 2400; i++)
        {
            g.Pass(340, 1 / 240.0);
            var f = g.At(0);
            Assert.True(f.Ankle.Distance(last.Ankle) < 8, $"{g.Phase} {f.Ankle.Distance(last.Ankle)}");
            Assert.True(Math.Abs(f.Turn - last.Turn) < 0.1);
            foreach (var sole in new[] { new Vector2d(-9, 34), new Vector2d(44, 34) })
                Assert.True(f.Ankle.y + Math.Sin(f.Turn) * sole.x + Math.Cos(f.Turn) * sole.y < 1.5, $"{g.Phase}");
            last = f;
        }
    }

    [Fact]
    public void One_foot_is_always_down()
    {
        var g = new Gait();
        for (int i = 0; i < 600; i++)
        {
            g.Pass(300, 1 / 60.0);
            Assert.True(g.At(0).Down || g.At(0.5).Down);
        }
    }
}
