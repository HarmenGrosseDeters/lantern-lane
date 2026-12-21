using g3;
using LanternLane.Platformer.Core.Geometry;
using LanternLane.Platformer.Core.Simulation;
using Xunit;

namespace LanternLane.Platformer.Core.Tests;

public class FullEditionTests
{
    [Theory]
    [InlineData("dustwick")]
    [InlineData("frostbell")]
    [InlineData("clatterkin")]
    [InlineData("hushmire")]
    [InlineData("inkwell")]
    [InlineData("emberwisp")]
    public void AllSixBosses_LoadStepAndGenerateValidGeometry(string bossId)
    {
        var sim = new PlatformerSimulation(seed: 14);
        sim.LoadBoss(bossId, enableCoop: true);
        Assert.Equal(bossId, sim.Boss.Id);

        for (int t = 0; t < 120; t++)
            sim.StepCoop(default, default);

        Assert.True(double.IsFinite(sim.Boss.X) && double.IsFinite(sim.Boss.Y));
        Assert.True(sim.GetCheckStatus().BroadphaseMatchesBruteForce);

        if (sim.CurrentBossSpec.UsesMetaballs)
        {
            Assert.NotEmpty(sim.MetaballContours);
            foreach (var (a, b) in sim.MetaballContours)
                Assert.True(double.IsFinite(a.x) && double.IsFinite(a.y) && double.IsFinite(b.x) && double.IsFinite(b.y));
        }

        if (sim.CurrentBossSpec.UsesShieldHull && sim.Boss.ShieldActive)
            Assert.True(sim.ShieldHull.Count >= 3);
    }

    [Fact]
    public void Lighter_CapeGlideSlowsDescentAndParryReflectsOrbs()
    {
        var simDrop = new PlatformerSimulation(seed: 14);
        simDrop.LoadBoss("dustwick", enableCoop: true);
        simDrop.SetBuddyFollow(false);
        simDrop.Hero.Y = 9.0; simDrop.Hero.OnGround = false;

        var simGlide = new PlatformerSimulation(seed: 14);
        simGlide.LoadBoss("dustwick", enableCoop: true);
        simGlide.SetBuddyFollow(false);
        simGlide.Hero.Y = 9.0; simGlide.Hero.OnGround = false;

        for (int i = 0; i < 30; i++)
        {
            simDrop.StepCoop(new PlatformerInput(0, JumpHeld: false, false, false, false), default);
            simGlide.StepCoop(new PlatformerInput(0, JumpHeld: true, false, false, false), default);
        }
        Assert.True(simGlide.Hero.Y > simDrop.Hero.Y + 1.0, "Cape glide should slow Lighter's fall.");

        // Mirror Shield Parry reflects incoming orb back at boss
        var orb = new Projectile
        {
            Id = 999, FromPlayer = false, X = simGlide.Hero.X + 0.3, Y = simGlide.Hero.Y,
            Vx = -8.0, Vy = 0.0, Radius = 0.3, Life = 2.0
        };
        simGlide.Projectiles.Add(orb);
        simGlide.StepCoop(new PlatformerInput(0, false, false, false, false, ParryHeld: true), default);
        Assert.True(orb.Reflected && orb.FromPlayer && simGlide.ParryCount == 1);
    }

    [Fact]
    public void Frostbell_MeltAndGrappleBellBreaksIceShield()
    {
        var sim = new PlatformerSimulation(seed: 14);
        sim.LoadBoss("frostbell", enableCoop: true);
        sim.SetBuddyFollow(false);
        Assert.True(sim.Boss.ShieldActive);
        var bell = sim.GrappleHooks[0];
        Assert.True(bell.IsBell && bell.Frozen);

        // Lighter aims beam from left to melt frozen bell
        sim.Hero.X = bell.X - 3.0; sim.Hero.Y = bell.Y; sim.Hero.Facing = 1;
        sim.StepCoop(new PlatformerInput(0, false, false, false, PulsePressed: true), default);
        Assert.False(bell.Frozen);

        // Tinkerer grapples the melted bell to stun Frostbell & break shield
        sim.Tinkerer.X = bell.X - 1.5; sim.Tinkerer.Y = bell.Y - 2.0;
        int hpBefore = sim.Boss.Hp;
        sim.StepCoop(default, new PlatformerInput(0, false, false, false, false, GrapplePressed: true));
        Assert.False(sim.Boss.ShieldActive);
        Assert.True(sim.Boss.Hp < hpBefore);
        Assert.True(sim.Boss.StaggerTimer > 1.0);
    }

    [Fact]
    public void MusicBox_LuresBossIntoArmedTrapForThreeDamage()
    {
        var sim = new PlatformerSimulation(seed: 14);
        sim.LoadBoss("clatterkin", enableCoop: true);
        sim.SetBuddyFollow(false);
        sim.Tinkerer.X = 12.0; sim.Tinkerer.Y = 2.025; sim.Tinkerer.Facing = 1;
        sim.Boss.X = 14.5; sim.Boss.Y = 2.6;
        int hpBefore = sim.Boss.Hp;

        sim.StepCoop(default, new PlatformerInput(0, false, false, false, false, TrapPressed: true, MusicPressed: true));
        for (int t = 0; t < 120 && sim.TrapCatchCount == 0; t++)
            sim.StepCoop(default, default);

        Assert.Equal(1, sim.TrapCatchCount);
        Assert.Equal(hpBefore - 3, sim.Boss.Hp);
    }

    [Fact]
    public void SaltLightSeal_EnclosesBossUsingArrangement2d()
    {
        var sim = new PlatformerSimulation(seed: 14);
        sim.LoadBoss("hushmire", enableCoop: true);
        sim.SetBuddyFollow(false);
        sim.Hero.X = 10.0; sim.Hero.Y = 2.025;
        sim.Tinkerer.X = 20.0; sim.Tinkerer.Y = 2.025;
        sim.Boss.X = 15.0; sim.Boss.Y = 4.5;
        int hpBefore = sim.Boss.Hp;

        sim.StepCoop(new PlatformerInput(0, false, false, false, false, SealPressed: true), default);

        Assert.Equal(1, sim.SealCount);
        Assert.Equal(hpBefore - 3, sim.Boss.Hp);
        Assert.True(sim.ActiveSeal.Verts.Length >= 3);
    }

    [Fact]
    public void Coop_ReviveAndBezierCurveHelperWork()
    {
        var sim = new PlatformerSimulation(seed: 14);
        sim.LoadBoss("dustwick", enableCoop: true);
        sim.SetBuddyFollow(false);
        sim.Tinkerer.NeedsRevive = true;
        sim.Tinkerer.Hearts = 0;
        sim.Hero.X = sim.Tinkerer.X + 0.5;
        sim.Hero.Y = sim.Tinkerer.Y;

        sim.StepCoop(default, default);
        Assert.False(sim.Tinkerer.NeedsRevive);
        Assert.Equal(2, sim.Tinkerer.Hearts);

        Vector2d[] arc = CurveHelpers.SampleQuadraticBezier(
            new Vector2d(0, 0), new Vector2d(2, 3), new Vector2d(4, 0), samples: 8);
        Assert.Equal(9, arc.Length);
        Assert.Equal(0.0, arc[0].x, 6);
        Assert.Equal(4.0, arc[^1].x, 6);
        Assert.True(arc[4].y > 1.0);
    }

    [Fact]
    public void CollectorFinaleBoss_AndScrollingLevelWorkWithSlopesAndWallJump()
    {
        var sim = new PlatformerSimulation(seed: 14);
        sim.SetDifficulty("hero");
        sim.LoadBoss("collector", enableCoop: true, scrollingApproach: true);
        Assert.Equal(2, sim.Hero.MaxHearts);
        Assert.Equal(48.0, sim.LevelWidth);
        Assert.False(sim.BossEngaged);
        Assert.True(sim.BossSigilVerts.Length >= 8);
        Assert.NotEmpty(sim.SlopeRamps);

        // Verify DistLine2Segment2 slope ramp query
        Assert.True(SlopePhysics.TryGetSurfaceY(sim.SlopeRamps[0], 6.75, out double surfY, out Vector2d nrm));
        Assert.InRange(surfY, 2.0, 3.0);
        Assert.True(nrm.y > 0.7);

        // Step scrolling level -> speedrun timer advances
        for (int i = 0; i < 60; i++)
            sim.StepCoop(new PlatformerInput(1, false, false, false, false), default);
        Assert.True(sim.SpeedrunSeconds > 0.9);
        Assert.True(sim.Hero.X > 4.0);

        // Wall-jump off vertical approach chimney pillar (X = 15.2..16.0, Y = 1.4..7.0)
        sim.Hero.X = 14.80; sim.Hero.Y = 4.0; sim.Hero.OnGround = false; sim.Hero.CoyoteTimer = 0.0; sim.Hero.Vy = -3.0;
        sim.StepCoop(new PlatformerInput(1, false, false, false, false), default);
        Assert.Equal(1, sim.Hero.WallSlideDir);
        sim.StepCoop(new PlatformerInput(1, true, JumpPressed: true, false, false), default);
        Assert.True(sim.Hero.Vy > 10.0 && sim.Hero.Vx < 0.0, $"Wall-jump should launch up and away from wall (Vx={sim.Hero.Vx}, Vy={sim.Hero.Vy}).");

        // Skip cleanly into boss arena engages Collector finale boss
        sim.SkipToBossArena();
        Assert.True(sim.BossEngaged);
        Assert.True(sim.Hero.X >= sim.ArenaOffsetX);

        // Shatter inside scrolling arena must NOT clamp shards back to BaseWidth - 1 (27.0)
        sim.ShatterWindowAt(new Vector2d(sim.StainedGlassPane.CenterX, sim.StainedGlassPane.CenterY));
        for (int i = 0; i < 20; i++)
            sim.StepCoop(default, default);
        Assert.True(sim.Shards.Count >= 12);
        Assert.All(sim.Shards, sh => Assert.True(sh.Position.x > 29.0, $"Shard clamped out of scrolling arena: x={sh.Position.x}"));

        // Flowing cape Bezier ribbon produces finite points
        var cape = VectorSigil.SampleFlowingCape(new Vector2d(sim.Hero.X, sim.Hero.Y), 1, 5.0, 0.0, 1.0, 1.0);
        Assert.Equal(7, cape.Length);
        Assert.True(double.IsFinite(cape[^1].x) && double.IsFinite(cape[^1].y));

        // Cozy difficulty restores 4 hearts
        sim.SetDifficulty("cozy");
        sim.LoadBoss("dustwick", enableCoop: true, scrollingApproach: false);
        Assert.Equal(4, sim.Hero.MaxHearts);
    }
}
