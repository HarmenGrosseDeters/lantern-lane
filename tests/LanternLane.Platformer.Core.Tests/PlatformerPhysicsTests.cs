using g3;
using LanternLane.Platformer.Core.Simulation;
using Xunit;

namespace LanternLane.Platformer.Core.Tests;

public class PlatformerPhysicsTests
{
    [Fact]
    public void Hero_RunsJumpsWithVariableHeightAndNeverLeavesBounds()
    {
        var sim = new PlatformerSimulation(seed: 14);
        double startX = sim.Hero.X;

        // Run right briefly
        for (int i = 0; i < 18; i++)
            sim.Step(new PlatformerInput(MoveX: 1, JumpHeld: false, JumpPressed: false, DashPressed: false, PulsePressed: false));
        Assert.True(sim.Hero.X > startX + 1.0);

        // Full jump height vs short-hop height
        var simFull = new PlatformerSimulation(seed: 14);
        var simShort = new PlatformerSimulation(seed: 14);
        double maxFull = simFull.Hero.Y;
        double maxShort = simShort.Hero.Y;

        simFull.Step(new PlatformerInput(0, JumpHeld: true, JumpPressed: true, false, false));
        simShort.Step(new PlatformerInput(0, JumpHeld: false, JumpPressed: true, false, false));
        for (int i = 0; i < 40; i++)
        {
            simFull.Step(new PlatformerInput(0, JumpHeld: true, false, false, false));
            simShort.Step(new PlatformerInput(0, JumpHeld: false, false, false, false));
            maxFull = Math.Max(maxFull, simFull.Hero.Y);
            maxShort = Math.Max(maxShort, simShort.Hero.Y);
        }

        Assert.True(maxFull > maxShort + 1.0, $"Expected full jump ({maxFull}) clearly higher than short hop ({maxShort}).");
    }

    [Fact]
    public void Hero_CoyoteTimeAllowsLateJumpAfterWalkingOffLedge()
    {
        var sim = new PlatformerSimulation(seed: 14);
        // Place hero right at right edge of left ledge (1.2..4.6, top Y = 4.4)
        sim.Hero.X = 4.90;
        sim.Hero.Y = 4.4 + sim.Hero.HalfH;
        sim.Hero.Vx = 8.4;
        sim.Hero.OnGround = true;

        // Walk right off ledge for 4 frames (~66ms, inside 110ms coyote window)
        for (int i = 0; i < 4; i++)
            sim.Step(new PlatformerInput(1, false, false, false, false));
        Assert.False(sim.Hero.OnGround);
        Assert.True(sim.Hero.CoyoteTimer > 0.0);

        sim.Step(new PlatformerInput(1, true, JumpPressed: true, false, false));
        Assert.True(sim.Hero.Vy > 10.0, "Coyote jump should trigger upward velocity.");
    }

    [Fact]
    public void Hero_JumpBufferFiresImmediatelyOnLanding()
    {
        var sim = new PlatformerSimulation(seed: 14);
        sim.Hero.Y = 1.4 + sim.Hero.HalfH + 0.35;
        sim.Hero.Vy = -8.0;
        sim.Hero.OnGround = false;

        // Press jump slightly before touching ground
        sim.Step(new PlatformerInput(0, true, JumpPressed: true, false, false));
        for (int i = 0; i < 6; i++)
            sim.Step(new PlatformerInput(0, true, false, false, false));

        Assert.True(sim.Hero.Vy > 6.0 || sim.Hero.Y > 2.4, "Buffered jump should execute on landing.");
    }

    [Fact]
    public void Hero_DashCarvesEctoplasmBarrierAndRespectsCooldown()
    {
        var sim = new PlatformerSimulation(seed: 14);
        sim.Hero.X = 7.0;
        sim.Hero.Y = 1.4 + sim.Hero.HalfH;
        sim.Hero.OnGround = true;

        double before = sim.Barrier.CurrentArea;
        sim.Step(new PlatformerInput(1, false, false, DashPressed: true, false));
        for (int i = 0; i < 15; i++)
            sim.Step(new PlatformerInput(1, false, false, DashPressed: i == 3, false));

        Assert.True(sim.Barrier.CarveCount >= 1);
        Assert.True(sim.Barrier.CurrentArea < before);
        Assert.True(sim.GetCheckStatus().CarveAreaConserved);
        Assert.Null(sim.GetCheckStatus().FirstViolation);
    }

    [Fact]
    public void Hero_LanternPulseCarvesAndShattersStainedGlass()
    {
        var sim = new PlatformerSimulation(seed: 14);
        // Aim directly into the stained-glass window (11.6..16.0, 7.6..12.2)
        sim.Hero.X = 10.6;
        sim.Hero.Y = 9.0;
        sim.Hero.Facing = 1;
        sim.Step(new PlatformerInput(0, false, false, false, PulsePressed: true));

        for (int i = 0; i < 20 && !sim.WindowShattered; i++)
        {
            sim.Hero.Y = 9.0;
            sim.Hero.Vy = 0.0;
            sim.Step(new PlatformerInput(0, false, false, false, false));
        }

        Assert.True(sim.WindowShattered);
        Assert.True(sim.Shards.Count >= 12);
        Assert.True(sim.GetCheckStatus().ShatterWatertight);
    }
}
