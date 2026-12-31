using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilInputLatchTests
{
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(75)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(240)]
    public void EveryPress_StartsExactlyOneAttack_AtAnyFrameRate(int framesPerSecond)
    {
        var sim = new VigilSimulation(ChapelLayout.BuildFullChapel());
        var latch = new VigilInputLatch();
        double frameDt = 1.0 / framesPerSecond;
        double accumulator = 0.0;
        double nextPress = 0.1;
        int presses = 0;

        for (int frame = 0; presses < 30 || frame * frameDt < nextPress; frame++)
        {
            bool press = presses < 30 && frame * frameDt >= nextPress;
            if (press)
            {
                presses++;
                nextPress += 0.5137; // not a multiple of any frame time, so presses hit every phase
            }
            latch.Add(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), LightAttackPressed: press));

            accumulator += frameDt;
            while (accumulator >= sim.Config.FixedDt)
            {
                accumulator -= sim.Config.FixedDt;
                sim.Step(latch.TakeForStep());
            }
        }

        Assert.Equal(30, sim.Player.ComboIndex);
    }

    [Fact]
    public void FramesWithoutStep_KeepEveryKindOfPress_AndTheNewestMovement()
    {
        var latch = new VigilInputLatch();
        var stroke = new[] { new Vector2d(0, 0), new Vector2d(1, 0), new Vector2d(1, 1) };
        var none = new VigilInput(Vector2d.Zero, new Vector2d(1, 0));
        latch.Add(none with { LightAttackPressed = true, SwapRelicIndex = 2 });
        latch.Add(none with { HeavyAttackPressed = true, ParryPressed = true });
        latch.Add(none with { DodgePressed = true, LanternFlashPressed = true });
        latch.Add(none with { UseTrapPressed = true, CycleTrapPressed = true, FreehandSaltStroke = stroke });
        latch.Add(none with { InteractPressed = true, ToggleDifficultyPressed = true });
        latch.Add(new VigilInput(new Vector2d(0, 1), new Vector2d(0, -1)));

        var expected = new VigilInput(new Vector2d(0, 1), new Vector2d(0, -1),
            true, true, true, true, true, true, true, true, true, 2, stroke);
        Assert.Equal(expected, latch.TakeForStep());
        Assert.Equal(new VigilInput(new Vector2d(0, 1), new Vector2d(0, -1)), latch.TakeForStep());
    }

    [Fact]
    public void Clear_DropsWaitingPresses()
    {
        var latch = new VigilInputLatch();
        latch.Add(new VigilInput(Vector2d.Zero, new Vector2d(1, 0), DodgePressed: true));
        latch.Clear();
        Assert.False(latch.TakeForStep().DodgePressed);
    }
}
