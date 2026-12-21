using g3;
using LanternLane.Poly.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Poly.Core.Tests;

public class PolyPhase2Tests
{
    private readonly ITestOutputHelper output;
    public PolyPhase2Tests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void BlobMergeSplit_UnionCombinesTwoBlobsAndDifferenceSplitsCleanly()
    {
        var sim = new PolyPlatformerSimulation(1.0);
        Assert.Equal(2, sim.Blobs.Count);
        double areaBefore = sim.Blobs.Sum(b => Math.Abs(b.Mesh.SignedArea()));

        // Merge overlapping blobs -> 1 component!
        sim.ToggleBlobMergeSplit();
        Assert.Single(sim.Blobs);
        double areaMerged = Math.Abs(sim.Blobs[0].Mesh.SignedArea());
        Assert.True(areaMerged < areaBefore && areaMerged > areaBefore * 0.55, $"Merged area sane: {areaMerged} vs {areaBefore}");
        Assert.Equal(0, sim.Blobs[0].Mesh.CountFlippedTriangles());

        // Split merged blob vertically -> 2 components with exact area conservation!
        sim.ToggleBlobMergeSplit();
        Assert.Equal(2, sim.Blobs.Count);
        Assert.True(sim.LastBlobOpDriftPct < 0.01, $"Split drift too high: {sim.LastBlobOpDriftPct}%");
        Assert.All(sim.Blobs, b => Assert.Equal(0, b.Mesh.CountFlippedTriangles()));
        output.WriteLine($"Blob Union->Split ok: before={areaBefore:F3}, merged={areaMerged:F3}, splitDrift={sim.LastBlobOpDriftPct:E2}%");
    }

    [Fact]
    public void SaltSealEngine_ExtractsClosedLoopAndSurvives100SloppyFuzzTrials()
    {
        int succeeded = 0;
        for (int seed = 1; seed <= 100; seed++)
        {
            var center = new Vector2d(10 + (seed % 5), 5 + (seed % 3));
            var segs = SaltSealEngine.MakeHexLoop(center, radius: 2.0, jitter: 0.35, seed: seed);
            var meshes = SaltSealEngine.BuildSealMeshes(segs, new AxisAlignedBox2d(0, 0, 28, 14), minArea: 0.5, snapTol: 1e-4, idSeed: seed * 10);
            Assert.NotEmpty(meshes);
            foreach (var m in meshes)
            {
                Assert.True(m.AllFinite());
                Assert.Equal(0, m.CountFlippedTriangles());
            }
            succeeded++;
        }
        Assert.Equal(100, succeeded);
        output.WriteLine("SaltSealEngine Arrangement2d fuzz: 100/100 sloppy hex loops extracted cleanly (0 NaN, 0 flips).");
    }

    [Fact]
    public void MirrorBeamClipper_IsBlockedUntilEctoplasmWallIsCarvedThenReflectsOffMirror()
    {
        var sim = new PolyPlatformerSimulation(1.0);
        // Before carve: beam hits intact ectoplasm wall at X=8.6!
        Assert.True(sim.LastBeam.BlockedByEctoplasm, "Intact ectoplasm wall should block beam");

        // Carve directly across beam height (Y=3.6)
        sim.CarveAt(new Vector2d(9.6, 3.6), 1.6);
        sim.Step(default);

        Assert.False(sim.LastBeam.BlockedByEctoplasm, "Carved hole should let beam pass straight through!");
        Assert.True(sim.LastBeam.HitMirror, "Beam should reach angled brass mirror at X=16.6, Y=3.6!");
        Assert.True(sim.LastBeam.Segments.Count >= 2, "Reflected beam should contain incoming + bounce segments!");
        output.WriteLine($"MirrorBeamClipper ok: segments={sim.LastBeam.Segments.Count}, blocked={sim.LastBeam.BlockedByEctoplasm}, hitMirror={sim.LastBeam.HitMirror}");
    }

    [Fact]
    public void CrossPlatformReplayTrace_IsDeterministicAndExportsCompactHashes()
    {
        ulong[] TraceOnce()
        {
            var sim = new PolyPlatformerSimulation(1.0);
            var trace = new ulong[8];
            for (int i = 0; i < 120; i++)
            {
                if (i == 20) sim.ToggleBlobMergeSplit();
                if (i == 45) sim.CastSaltSealAtBoss();
                if (i == 60) sim.CarveAt(new Vector2d(9.6, 3.6), 1.5);
                sim.Step(new PolyInput(i < 50 ? 1.0 : -0.4, false, i == 15, i == 30, i == 70));
                if (i % 15 == 14) trace[i / 15] = sim.ComputeCanonicalHash();
            }
            return trace;
        }
        Assert.Equal(TraceOnce(), TraceOnce());
    }
}
