using g3;
using LanternLane.Poly.Core;
using Xunit;

namespace LanternLane.Poly.Core.Tests;

public class CourtyardCampaignTests
{
    [Theory]
    [InlineData(CourtyardRoomId.Gatehouse)]
    [InlineData(CourtyardRoomId.CarvedCloister)]
    [InlineData(CourtyardRoomId.MirrorTerrace)]
    [InlineData(CourtyardRoomId.BouncyCellar)]
    [InlineData(CourtyardRoomId.DustwickDuel)]
    public void AllRooms_LoadCleanly_ZeroFlippedTriangles(CourtyardRoomId room)
    {
        var sim = new CourtyardCampaign(room);
        for (int i = 0; i < 10; i++) sim.Step(default);

        Assert.Equal(room, sim.Room);
        Assert.Equal(0, sim.TotalFlippedTris);
        Assert.True(double.IsFinite(sim.HeroX) && double.IsFinite(sim.HeroY));
        Assert.NotNull(sim.HeroLight);
        Assert.True(sim.HeroLight.Ring.Length >= 3);
        Assert.NotEmpty(sim.Platforms);
    }

    [Fact]
    public void Room12_CarvedCloister_BlocksBeforeCarve_WalkableAfterCarve()
    {
        var sim = new CourtyardCampaign(CourtyardRoomId.CarvedCloister);
        Assert.False(sim.RoomExitOpen);
        Assert.Single(sim.Curtains);

        // Walking straight right without carving must be blocked by the ectoplasm curtain (x=11.8).
        for (int i = 0; i < 120; i++)
            sim.Step(new CourtyardInput(MoveX: 1.0, JumpHeld: false, JumpPressed: false, DashPressed: false, PulsePressed: false));
        Assert.True(sim.HeroX < 11.85, $"Hero walked through uncarved curtain: HeroX={sim.HeroX}");
        Assert.False(sim.RoomExitOpen);

        // Carve a wide opening right across the doorway band!
        sim.CarveAt(new Vector2d(12.75, 2.8), 1.85);
        Assert.True(sim.RoomExitOpen);
        Assert.Equal(1, sim.CutsPerformed);
        Assert.True(sim.LastCutRelErr <= 1e-9, $"Cut area conservation error too high: {sim.LastCutRelErr}");
        Assert.Equal(0, sim.TotalFlippedTris);

        // Walking right now must pass straight past the carved curtain (x > 14.0).
        for (int i = 0; i < 60; i++)
            sim.Step(new CourtyardInput(MoveX: 1.0, JumpHeld: false, JumpPressed: false, DashPressed: false, PulsePressed: false));
        Assert.True(sim.HeroX > 14.0, $"Hero still blocked after carving doorway: HeroX={sim.HeroX}");
    }

    [Fact]
    public void Room13_MirrorTerrace_ForwardRotationUnlocksRuneLock()
    {
        var sim = new CourtyardCampaign(CourtyardRoomId.MirrorTerrace);
        Assert.False(sim.RoomExitOpen);
        Assert.NotNull(sim.RuneLock);
        Assert.False(sim.RuneHitThisTick);

        // Move closer to mirror so [E] reaches it.
        sim.HeroX = 12.6;
        // Tilt mirror upward (positive delta, matching [E]) until beam hits the RuneLock.
        for (int step = 0; step < 8; step++)
        {
            sim.Step(new CourtyardInput(0, false, false, false, false, RotateMirrorPressed: true));
            if (sim.RuneHitThisTick) break;
        }
        Assert.True(sim.RuneHitThisTick, $"Beam never hit RuneLock. Mirror AngleRad={sim.Mirrors[0].AngleRad}");

        // Hold beam on rune lock until fully charged and exit opens.
        for (int i = 0; i < 90; i++)
        {
            sim.Step(default);
            if (sim.RoomExitOpen) break;
        }
        Assert.True(sim.RoomExitOpen);
        Assert.True(sim.RuneLock!.Unlocked);
    }

    [Fact]
    public void Room14_BouncyCellar_BlobBouncesAndSplitsMerges()
    {
        var sim = new CourtyardCampaign(CourtyardRoomId.BouncyCellar);
        Assert.Single(sim.SpringBlobs);

        // Drop hero onto Ecto-Spring pad center and verify skyward launch.
        var bb = sim.SpringBlobs[0].Mesh.ComputeBounds();
        sim.HeroX = bb.Center.x;
        sim.HeroY = bb.Max.y + 1.15;
        bool bounced = false;
        for (int i = 0; i < 20; i++)
        {
            sim.Step(default);
            if (sim.HeroJustBounced || sim.HeroVy > 15.0) { bounced = true; break; }
        }
        Assert.True(bounced, $"Hero did not bounce on Ecto-Spring! HeroVy={sim.HeroVy}");

        // Split 1 -> 2 stepping pads.
        sim.ToggleSpringBlobs();
        Assert.Equal(2, sim.SpringBlobs.Count);
        Assert.Equal(0, sim.TotalFlippedTris);

        // Merge 2 -> 1 high vault pad.
        sim.ToggleSpringBlobs();
        Assert.Single(sim.SpringBlobs);
        Assert.Equal(0, sim.TotalFlippedTris);
    }

    [Fact]
    public void Room15_DustwickDuel_CarveMirrorSealVictoryAndContainedShatter()
    {
        var sim = new CourtyardCampaign(CourtyardRoomId.DustwickDuel);
        Assert.True(sim.BossActive);
        Assert.True(sim.BossShielded);
        Assert.False(sim.WindowShattered);
        Assert.NotNull(sim.WindowRect);

        // Carve curtain directly along the sconce beam line (y=3.5).
        sim.CarveAt(new Vector2d(9.05, 3.5), 1.75);
        Assert.True(sim.LastCutRelErr <= 1e-9);

        // Stand near mirror and tilt upward until reflected beam shatters Dustwick's shield!
        sim.HeroX = 14.5;
        for (int step = 0; step < 12; step++)
        {
            sim.Step(new CourtyardInput(0, false, false, false, false, RotateMirrorPressed: true));
            if (sim.BossStunned) break;
        }
        Assert.False(sim.BossShielded, $"Beam did not break Dustwick shield. Mirror AngleRad={sim.Mirrors[0].AngleRad}");
        Assert.True(sim.BossStunned);

        // Draw a freehand Salt Seal around stunned Dustwick -> -4 HP critical!
        int hpBefore = sim.BossHp;
        var loop = new List<Vector2d>();
        for (int i = 0; i < 10; i++)
        {
            double a = Math.PI * 2.0 * i / 10.0;
            loop.Add(new Vector2d(sim.BossX + Math.Cos(a) * 2.15, sim.BossY + Math.Sin(a) * 2.15));
        }
        int cells = sim.DrawSealStroke(loop);
        Assert.True(cells >= 1);
        Assert.Equal(hpBefore - 4, sim.BossHp);
        Assert.Equal(1, sim.SealsCast);

        // Finish Dustwick with two more critical seals -> Victory + WindowShattered!
        for (int k = 0; k < 3 && sim.BossActive; k++)
        {
            for (int w = 0; w < 10; w++) sim.Step(default); // clear hitstop
            sim.CastQuickSealAtBoss();
        }
        Assert.True(sim.CampaignVictory);
        Assert.True(sim.RoomExitOpen);
        Assert.True(sim.WindowShattered);
        Assert.NotEmpty(sim.GlassParticles);

        // Ensure all shattered shards stay contained inside the courtyard bounds.
        for (int i = 0; i < 60; i++) sim.Step(default);
        foreach (var g in sim.GlassParticles)
        {
            Assert.InRange(g.X, 0.9, CourtyardCampaign.Width - 0.9);
            Assert.InRange(g.Y, CourtyardCampaign.FloorY, CourtyardCampaign.Height);
        }
    }

    [Fact]
    public void CourtyardCampaign_DeterministicReplay()
    {
        double Run()
        {
            var sim = new CourtyardCampaign(CourtyardRoomId.Gatehouse);
            for (int i = 0; i < 120; i++)
            {
                bool jump = i is 15 or 35 or 75;
                bool dash = i == 50;
                sim.Step(new CourtyardInput(MoveX: 1.0, JumpHeld: i is >= 15 and <= 28, JumpPressed: jump, DashPressed: dash, PulsePressed: i == 60));
            }
            return sim.HeroX + sim.HeroY * 100.0 + sim.TotalShards * 1000.0;
        }

        Assert.Equal(Run(), Run());
    }
}
