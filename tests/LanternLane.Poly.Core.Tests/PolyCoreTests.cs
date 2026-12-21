using System.Diagnostics;
using g3;
using LanternLane.Poly.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Poly.Core.Tests;

public class PolyCoreTests
{
    private readonly ITestOutputHelper output;
    public PolyCoreTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void SpikeS3_MeasuresFlat300VertexLaplacianAndArap()
    {
        var (lap, arap) = DeformEngine.RunSpikeS3(17, 16);
        output.WriteLine($"S3 Laplacian: verts={lap.VertexCount}, tris={lap.TriangleCount}, ms={lap.SolveMs}, maxZ={lap.MaxZDrift:E2}, flipped={lap.FlippedTriangles}, canaryErr={lap.TranslationCanaryErr:E2}, pass={lap.Passed}");
        output.WriteLine($"S3 ARAP:      verts={arap.VertexCount}, tris={arap.TriangleCount}, ms={arap.SolveMs}, maxZ={arap.MaxZDrift:E2}, flipped={arap.FlippedTriangles}, canaryErr={arap.TranslationCanaryErr:E2}, pass={arap.Passed}");

        // Translation canary must stay accurate (CG soft-constraint Laplacian vs direct ARAP)
        Assert.True(lap.TranslationCanaryErr < 1e-3, $"Laplacian canary drift: {lap.TranslationCanaryErr}");
        Assert.True(arap.TranslationCanaryErr < 1e-12, $"ARAP canary drift: {arap.TranslationCanaryErr}");
        // Flat mesh must stay strictly in plane (z == 0) with 0 flips
        Assert.True(lap.MaxZDrift < 1e-9, $"Laplacian left z=0 plane: {lap.MaxZDrift}");
        Assert.True(arap.MaxZDrift < 1e-9, $"ARAP left z=0 plane: {arap.MaxZDrift}");
        Assert.Equal(0, lap.FlippedTriangles);
        Assert.Equal(0, arap.FlippedTriangles);
    }

    [Fact]
    public void CutAndUvEngine_ConservesAreaFlagsCutEdgesAndTransfersSkinnedUvs()
    {
        // World-space cut check
        var wall = CutAndUvEngine.BuildWorldRect(1, PolyMaterial.Ectoplasm, 0, 0, 4, 8, 2.0, destructible: true);
        var cutter = new Polygon2d(new[] { new Vector2d(1, 2), new Vector2d(3, 2), new Vector2d(3, 4), new Vector2d(1, 4) });
        var cutRes = CutAndUvEngine.CutPieces(new[] { wall }, cutter, worldScale: 1.0);
        Assert.True(cutRes.Oracle.Ok, cutRes.Oracle.Failure ?? "cut failed");
        Assert.True(cutRes.Oracle.RelativeAreaError <= 1e-9);
        Assert.Contains(cutRes.Pieces.SelectMany(p => p.BoundaryEdges), e => e.IsCutEdge);

        // Skinned UV transfer check via TriangulationMesh2.TryLocate
        var outer = new Polygon2d(new[] { new Vector2d(0, 0), new Vector2d(4, 0), new Vector2d(4, 4), new Vector2d(0, 4) });
        var skin = CutAndUvEngine.TriangulateGeneralPolygon(2, PolyMaterial.SkinDustwick, new GeneralPolygon2d(outer), worldSpaceUv: false, 1.0, true, false, null, null, null);
        for (int i = 0; i < skin.RestUvs.Length; i++)
            skin.RestUvs[i] = new Vector2d(skin.RestPositions[i].x / 4.0, skin.RestPositions[i].y / 4.0);
        var sCut = CutAndUvEngine.CutPieces(new[] { skin }, new Polygon2d(new[] { new Vector2d(1.5, -1), new Vector2d(2.5, -1), new Vector2d(2.5, 5), new Vector2d(1.5, 5) }), worldScale: 1.0);
        Assert.True(sCut.Oracle.Ok, sCut.Oracle.Failure ?? "skin cut failed");
        Assert.True(sCut.Oracle.RestAreaMonotone);
        Assert.True(sCut.Oracle.UvContinuous);
        Assert.Equal(2, sCut.Pieces.Count);
        foreach (var p in sCut.Pieces)
            for (int i = 0; i < p.Positions.Length; i++)
            {
                Assert.Equal(p.Positions[i].x / 4.0, p.RestUvs[i].x, 6);
                Assert.Equal(p.Positions[i].y / 4.0, p.RestUvs[i].y, 6);
            }
    }

    [Fact]
    public void Phase1Slice_PassesAllFiveOraclesAndIsBitForBitScaleInvariant()
    {
        ulong RunAt(int k)
        {
            double s = Math.Pow(2.0, k);
            var sim = new PolyPlatformerSimulation(s);
            for (int i = 0; i < 160; i++)
            {
                var inp = new PolyInput(
                    MoveX: i < 80 ? 1.0 : -0.5,
                    JumpHeld: i % 40 < 10,
                    JumpPressed: i % 40 == 5,
                    DashPressed: i == 30,
                    PulsePressed: i == 65,
                    CutPressed: i == 50,
                    ShatterPressed: i == 90);
                sim.Step(inp);
            }
            var rep = sim.BuildOracleReport();
            Assert.True(rep.AllCutsOk, rep.FirstViolation ?? "cut oracle failed");
            Assert.True(rep.ShatterOk, rep.FirstViolation ?? "shatter oracle failed");
            Assert.True(rep.BroadphaseOk, rep.FirstViolation ?? "broadphase oracle failed");
            Assert.True(rep.AllFinite, "non-finite vertex");
            Assert.Equal(0, rep.TotalFlippedTriangles);
            Assert.True(rep.CutsPerformed >= 1);
            Assert.True(rep.GlassShattered && rep.GlassShards >= 12);
            return sim.ComputeCanonicalHash();
        }

        ulong h0 = RunAt(0);
        foreach (int k in new[] { -3, 2, 5, 10 })
            Assert.Equal(h0, RunAt(k));
    }

    [Fact]
    public void SpikeS1_NativeCanaryBenchmarksStepWithCarveAndShatter()
    {
        var sim = new PolyPlatformerSimulation(1.0);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 60; i++)
            sim.Step(new PolyInput(1.0, false, false, false, i % 10 == 0, CutPressed: i == 20, ShatterPressed: i == 40));
        sw.Stop();
        double avgMs = sw.Elapsed.TotalMilliseconds / 60.0;
        var verts = sim.BuildPackedTriangles();
        output.WriteLine($"S1 Native Canary: 60 ticks avg={avgMs:F3} ms/tick, packedFloats={verts.Length} ({verts.Length / 6} verts, {verts.Length / 18} tris)");
        Assert.True(avgMs < 5.0, $"Native canary too slow: {avgMs} ms");
    }
}
