using LanternLane.Platformer.Core.Simulation;
using Xunit;

namespace LanternLane.Platformer.Core.Tests;

public class DustwickBossTests
{
    [Fact]
    public void Dustwick_TransitionsToPhase2ShattersGlassAndCanBeDefeated()
    {
        var sim = new PlatformerSimulation(seed: 14);
        // Move hero safely past the barrier (already simulated via explicit carve)
        sim.CarveBarrierAt(new g3.Vector2d(8.45, 3.0), 2.5);
        sim.Hero.X = 11.0;

        bool sawPhase2 = false;
        int guard = 0;
        while (sim.Status == PlatformerStatus.Playing && guard < 1800)
        {
            guard++;
            // Simple aiming bot: align roughly with Dustwick and fire lantern pulses!
            sim.Hero.InvulnTimer = 1.0; // focus test on boss phase/victory progression
            sim.Hero.Facing = sim.Boss.X >= sim.Hero.X ? 1 : -1;
            sim.Hero.Y = sim.Boss.Y;
            sim.Hero.Vy = 0.0;
            bool fire = (guard % 18 == 1);
            sim.Step(new PlatformerInput(0, false, false, false, fire));
            if (sim.Boss.Phase == BossPhase.Phase2_ShatterCharge)
            {
                sawPhase2 = true;
                Assert.True(sim.WindowShattered, "Phase 2 transition should shatter the stained-glass window.");
            }
        }

        Assert.True(sawPhase2, "Bot should trigger Phase 2.");
        Assert.Equal(PlatformerStatus.Victory, sim.Status);
        Assert.Equal(BossPhase.Defeated, sim.Boss.Phase);
        Assert.Equal(0, sim.Boss.Hp);
        Assert.True(sim.GetCheckStatus().CarveAreaConserved);
        Assert.True(sim.GetCheckStatus().ShatterWatertight);
        Assert.True(sim.GetCheckStatus().BroadphaseMatchesBruteForce);
    }

    [Fact]
    public void Hero_LosingAllHeartsResetsToCheckpointWithZeroGameOver()
    {
        var sim = new PlatformerSimulation(seed: 14);
        sim.Hero.Hearts = 1;
        sim.Hero.X = sim.Boss.X;
        sim.Hero.Y = sim.Boss.Y;
        sim.Hero.InvulnTimer = 0.0;

        sim.Step(new PlatformerInput(0, false, false, false, false));

        Assert.Equal(PlatformerStatus.Playing, sim.Status);
        Assert.Equal(sim.Hero.MaxHearts, sim.Hero.Hearts);
        Assert.Equal(1, sim.Hero.CheckpointResets);
        Assert.Equal(5.6, sim.Hero.X);
    }
}
