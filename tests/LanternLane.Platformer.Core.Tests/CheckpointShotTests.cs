using LanternLane.Platformer.Core.Simulation;
using Xunit;

namespace LanternLane.Platformer.Core.Tests;

/// <summary>A shot that takes the last heart sends the children back to the lantern and clears the enemy shots, in the middle of the step that moves them.</summary>
public class CheckpointShotTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void LastHeartLostToOneShotOfMany_GoesBackToTheCheckpoint(bool coop, bool tinkererHit)
    {
        var sim = new PlatformerSimulation(seed: 14);
        if (coop) sim.LoadBoss("dustwick");
        HeroState hit = tinkererHit ? sim.Tinkerer : sim.Hero;
        HeroState other = tinkererHit ? sim.Hero : sim.Tinkerer;
        if (coop) { other.NeedsRevive = true; other.Hearts = 0; }
        hit.Hearts = 1;
        hit.InvulnTimer = 0;
        hit.X = 14; hit.Y = 8;
        other.X = 24; other.Y = 8;
        sim.Boss.X = 20; sim.Boss.Y = 12;

        // The last one in the list hits; the step has not looked at the others yet.
        sim.Projectiles.Clear();
        for (int i = 0; i < 4; i++) sim.Projectiles.Add(Shot(i, false, 6 + i, 11));
        sim.Projectiles.Add(Shot(4, true, 11, 6));
        sim.Projectiles.Add(Shot(5, false, hit.X, hit.Y));

        if (coop) sim.StepCoop(default, default); else sim.Step(default);

        Assert.Equal(1, hit.CheckpointResets);
        Assert.Equal(hit.MaxHearts, hit.Hearts);
        Assert.False(hit.NeedsRevive);
        Assert.Equal(4, Assert.Single(sim.Projectiles).Id); // the child's own shot flies on
        for (int i = 0; i < 60; i++) if (coop) sim.StepCoop(default, default); else sim.Step(default);
    }

    private static Projectile Shot(int id, bool own, double x, double y) => new() { Id = id, FromPlayer = own, X = x, Y = y, Life = 2, Radius = 0.2 };
}
