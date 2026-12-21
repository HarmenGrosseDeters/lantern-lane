using g3;
using LanternLane.Poly.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Poly.Core.Tests;

public class PolyPhase3Tests
{
    private readonly ITestOutputHelper output;
    public PolyPhase3Tests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void CageDeformer2d_ReproducesAffineTransformToMachinePrecision()
    {
        var sim = new PolyPlatformerSimulation(1.0);
        double err = sim.BossCage.RunAffineCanary(new Vector2d(1.75, -0.85), sx: 1.18, sy: 0.87, shear: 0.14);
        Assert.True(err < 1e-12, $"MVC affine canary error too high: {err:E3}");
        output.WriteLine($"Floater (2003) MVC 8-point cage affine canary maxErr = {err:E3}");
    }

    [Fact]
    public void VisibilityLight2d_ExpandsCleanlyWhenEctoplasmWallIsCarved()
    {
        var sim = new PolyPlatformerSimulation(1.0);
        // Move hero close to the intact ectoplasm wall at X=8.6 so light is heavily occluded
        sim.HeroX = 7.2;
        sim.HeroY = 3.6;
        sim.Step(default);
        double areaBlocked = sim.HeroLight.Area;

        // Carve a wide opening right in front of the lantern
        sim.CarveAt(new Vector2d(9.6, 3.6), 1.8);
        sim.Step(default);
        double areaOpen = sim.HeroLight.Area;

        Assert.True(areaOpen > areaBlocked * 1.15, $"Visibility light should flood through carved hole: blocked={areaBlocked:F2}, open={areaOpen:F2}");
        output.WriteLine($"VisibilityLight2d: blockedArea={areaBlocked:F2} -> openArea={areaOpen:F2} (+{(areaOpen / areaBlocked - 1) * 100:F1}%)");
    }

    [Fact]
    public void ActII_Hushmire_DoubleBounceMirrorBeamAndMistSubtractionWork()
    {
        var sim = new PolyPlatformerSimulation(1.0, PolyAct.Hushmire);
        Assert.Equal(2, sim.ArenaMirrors.Count);
        Assert.True(sim.LastBeam.BlockedByEctoplasm, "Pillar 1 should block beam initially");
        Assert.NotEmpty(sim.MistMeshes);
        Assert.True(sim.MistCoveragePct > 20.0 && sim.MistCoveragePct < 99.0, $"Mist should surround hero light hole: {sim.MistCoveragePct}%");

        // Carve Pillar 1 -> beam hits Mirror 1 and bounces UP into Pillar 2!
        sim.CarveAt(new Vector2d(8.2, 3.8), 1.5);
        sim.Step(default);
        Assert.True(sim.LastBeam.BlockedByEctoplasm, "Pillar 2 should block the vertical bounce after Pillar 1 is carved!");
        Assert.True(sim.LastBeam.BounceCount == 1, $"Expected 1 bounce before Pillar 2 is carved, got {sim.LastBeam.BounceCount}");

        // Carve Pillar 2 -> FULL Z-shaped double-bounce laser bank shot!
        sim.CarveAt(new Vector2d(12.6, 6.25), 1.5);
        sim.Step(default);
        Assert.False(sim.LastBeam.BlockedByEctoplasm, "Both pillars carved -> beam must run completely unobstructed!");
        Assert.True(sim.LastBeam.BounceCount == 2, $"Expected 2-mirror double bounce, got {sim.LastBeam.BounceCount}");
        Assert.True(sim.LastBeam.Segments.Count >= 3, "Double bounce must produce 3 beam segments!");
        var rep = sim.BuildOracleReport();
        Assert.Equal(0, rep.TotalFlippedTriangles);
        Assert.True(rep.AllFinite);
        output.WriteLine($"Hushmire ok: bounces={sim.LastBeam.BounceCount}, segs={sim.LastBeam.Segments.Count}, mist={sim.MistCoveragePct}%, flips={rep.TotalFlippedTriangles}");
    }

    [Fact]
    public void FreehandDrawSealAndSlash_TrapBossAndCarveWall()
    {
        var sim = new PolyPlatformerSimulation(1.0, PolyAct.Frostbell);
        int hpBefore = sim.BossHp;
        // Sketch a sloppy 10-point hand-drawn loop around Frostbell
        var stroke = new List<Vector2d>();
        for (int i = 0; i < 10; i++)
        {
            double a = (Math.PI * 2.0 * i) / 10.0;
            double r = 2.1 + (i % 2 == 0 ? 0.25 : -0.18);
            stroke.Add(new Vector2d(sim.BossX + Math.Cos(a) * r, sim.BossY + Math.Sin(a) * r));
        }
        int cells = sim.DrawSealFromStroke(stroke);
        Assert.True(cells >= 1, "Sloppy freehand loop must extract >= 1 Arrangement2d cell!");
        Assert.Equal(hpBefore - 4, sim.BossHp);

        // Draw a diagonal slash across Pillar 1
        sim.DrawSlash(new Vector2d(6.2, 2.8), new Vector2d(9.5, 4.8), 1.1);
        Assert.True(sim.CutsPerformed >= 1);
        Assert.True(sim.AllCutsOk);
        output.WriteLine($"Freehand ok: sealCells={cells}, bossHp={hpBefore}->{sim.BossHp}, cuts={sim.CutsPerformed}, cutErr={sim.LastCutRelErr:E1}");
    }

    [Theory]
    [InlineData(PolyAct.Dustwick)]
    [InlineData(PolyAct.Hushmire)]
    [InlineData(PolyAct.Frostbell)]
    public void AllThreeActs_Survive300TicksWithZeroFlipsAndBitForBitScaleInvariance(PolyAct act)
    {
        ulong Run(double scale)
        {
            var sim = new PolyPlatformerSimulation(scale, act);
            for (int t = 0; t < 300; t++)
            {
                if (t == 40) sim.DemoClearAllBlockers();
                if (t == 90) sim.ToggleBlobMergeSplit();
                if (t == 150) sim.CastSaltSealAtBoss();
                if (t == 210) sim.ToggleBlobMergeSplit();
                double mv = t < 100 ? 0.8 : t < 200 ? -0.5 : 0.4;
                sim.Step(new PolyInput(mv, t % 45 < 12, t % 45 == 0 || t % 45 == 10, t == 60, t % 20 == 5));
            }
            var o = sim.BuildOracleReport();
            Assert.Equal(0, o.TotalFlippedTriangles);
            Assert.True(o.AllFinite, $"{act} produced NaN/Inf");
            Assert.True(o.AllCutsOk, $"{act} cut oracle failed: {o.FirstViolation}");
            Assert.True(o.ShatterOk, $"{act} shatter oracle failed: {o.FirstViolation}");
            Assert.True(o.BroadphaseOk, $"{act} broadphase mismatch");
            Assert.True(o.MvcCanaryErr < 1e-11, $"{act} MVC canary failed: {o.MvcCanaryErr:E2}");
            return sim.ComputeCanonicalHash();
        }
        ulong h1 = Run(1.0);
        ulong h4 = Run(4.0);
        Assert.Equal(h1, h4);
        output.WriteLine($"{act}: 300 ticks clean, hash(1x)=hash(4x)=0x{h1:X16}");
    }
}
