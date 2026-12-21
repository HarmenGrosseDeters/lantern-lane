using g3;
using LanternLane.Platformer.Core.Geometry;
using LanternLane.Platformer.Core.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Platformer.Core.Tests;

public class GeometryInvariantTests
{
    private readonly ITestOutputHelper output;

    public GeometryInvariantTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    [Fact]
    public void EctoplasmCarve_ConservesAreaAcrossOverlappingAndEdgeBlasts()
    {
        var carver = new EctoplasmCarver(new Rect2d(7.7, 1.4, 9.2, 6.8), worldScale: 1.0);
        var blasts = new[]
        {
            (new Vector2d(8.45, 2.5), 0.9),   // interior hole
            (new Vector2d(8.45, 3.1), 1.0),   // overlapping hole
            (new Vector2d(7.7, 4.5), 1.1),    // left edge bite
            (new Vector2d(9.2, 5.4), 1.2),    // right edge bite
            (new Vector2d(8.45, 1.4), 0.8),   // bottom edge bite
            (new Vector2d(8.45, 6.8), 0.95),  // top edge bite
            (new Vector2d(8.45, 3.8), 2.8),   // big wipe blast
        };

        foreach (var (center, rad) in blasts)
        {
            CarveResult res = carver.CarveBlast(center, rad);
            Assert.True(res.Check.Ok, res.Check.Message);
            Assert.True(PlatformerGeometryChecks.AllFinite(res.Remaining));
            Assert.True(res.AreaAfter <= res.AreaBefore + 1e-10);
        }

        Assert.True(carver.IsCleared);
    }

    [Fact]
    public void GlassShatter_IsWatertightForMultipleImpactPoints()
    {
        var pane = new Rect2d(11.6, 7.6, 16.0, 12.2);
        var impacts = new[]
        {
            new Vector2d(13.8, 9.9),   // dead center
            new Vector2d(11.6, 7.6),   // corner (clamped safely)
            new Vector2d(15.9, 12.1),  // opposite corner
            new Vector2d(12.2, 11.4),  // upper-left
            new Vector2d(15.0, 8.2),   // lower-right
        };

        foreach (var impact in impacts)
        {
            ShatterResult res = GlassShatterer.ShatterPane(pane, impact, worldScale: 1.0, seed: 42);
            Assert.True(res.Check.Ok, res.Check.Message);
            Assert.True(res.Shards.Count >= 12);
            double shardSum = res.Shards.Sum(sh => sh.Area);
            Assert.True(Math.Abs(shardSum - res.ExpectedArea) <= res.ExpectedArea * 1e-9);
        }
    }

    [Fact]
    public void BroadphaseGrid_MatchesBruteForceOn500RandomQueries()
    {
        var rng = new Random(1337);
        var grid = new BroadphaseGrid2d(cellSize: 2.0);
        for (int i = 1; i <= 80; i++)
        {
            double x = rng.NextDouble() * 30.0 - 2.0;
            double y = rng.NextDouble() * 16.0 - 2.0;
            double w = 0.2 + rng.NextDouble() * 4.5;
            double h = 0.2 + rng.NextDouble() * 3.5;
            grid.Insert(i, new Rect2d(x, y, x + w, y + h));
        }

        for (int q = 0; q < 500; q++)
        {
            double x = rng.NextDouble() * 32.0 - 3.0;
            double y = rng.NextDouble() * 18.0 - 3.0;
            double w = rng.NextDouble() * 6.0;
            double h = rng.NextDouble() * 5.0;
            var box = new Rect2d(x, y, x + w, y + h);
            InvariantCheckResult chk = PlatformerGeometryChecks.CheckBroadphaseMatchesBruteForce(
                grid.Query(box), grid.QueryBruteForce(box));
            Assert.True(chk.Ok, $"Query {q} failed: {chk.Message}");
        }
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(10)]
    public void FrameReplay_IsBitForBitScaleInvariantUnderPowersOfTwo(int k)
    {
        double s = Math.Pow(2.0, k);
        double inv = 1.0 / s;

        var baseSim = new PlatformerSimulation(seed: 14, worldScale: 1.0);
        var scaledSim = new PlatformerSimulation(seed: 14, worldScale: s);

        List<PlatformerInput> script = BuildReplayScript(600);
        for (int t = 0; t < script.Count; t++)
        {
            PlatformerInput inp = script[t];
            baseSim.Step(inp);
            scaledSim.Step(inp);

            // Force carve and shatter mid-replay so Clipper2 and CDT run across every scale!
            if (t == 120)
            {
                baseSim.CarveBarrierAt(new Vector2d(8.45, 3.2), 1.5);
                scaledSim.CarveBarrierAt(new Vector2d(8.45 * s, 3.2 * s), 1.5 * s);
            }
            if (t == 240)
            {
                baseSim.ShatterWindowAt(new Vector2d(13.8, 9.9));
                scaledSim.ShatterWindowAt(new Vector2d(13.8 * s, 9.9 * s));
            }

            if (t % 60 == 59 || t == 120 || t == 240)
            {
                AssertBitEqual(baseSim.Hero.X, scaledSim.Hero.X * inv, $"t={t} Hero.X");
                AssertBitEqual(baseSim.Hero.Y, scaledSim.Hero.Y * inv, $"t={t} Hero.Y");
                AssertBitEqual(baseSim.Hero.Vx, scaledSim.Hero.Vx * inv, $"t={t} Hero.Vx");
                AssertBitEqual(baseSim.Hero.Vy, scaledSim.Hero.Vy * inv, $"t={t} Hero.Vy");
                AssertBitEqual(baseSim.Boss.X, scaledSim.Boss.X * inv, $"t={t} Boss.X");
                AssertBitEqual(baseSim.Boss.Y, scaledSim.Boss.Y * inv, $"t={t} Boss.Y");
                Assert.Equal(baseSim.Barrier.Barrier.Count, scaledSim.Barrier.Barrier.Count);
                Assert.Equal(baseSim.Shards.Count, scaledSim.Shards.Count);
                Assert.Equal(baseSim.ComputeCanonicalStateHash(), scaledSim.ComputeCanonicalStateHash());
            }
        }

        Assert.True(scaledSim.GetCheckStatus().CarveAreaConserved);
        Assert.True(scaledSim.GetCheckStatus().ShatterWatertight);
        Assert.True(scaledSim.GetCheckStatus().BroadphaseMatchesBruteForce);
        Assert.Null(scaledSim.GetCheckStatus().FirstViolation);
    }

    [Fact]
    public void DeterministicReplay_ProducesIdenticalCanonicalHashEveryTick()
    {
        List<PlatformerInput> script = BuildReplayScript(480);
        ulong[] hashesA = RunAndHash(script, seed: 2026);
        ulong[] hashesB = RunAndHash(script, seed: 2026);

        Assert.Equal(hashesA.Length, hashesB.Length);
        for (int t = 0; t < hashesA.Length; t++)
            Assert.Equal(hashesA[t], hashesB[t]);

        output.WriteLine($"Canonical final hash (tick 480, seed 2026): 0x{hashesA[^1]:X16}");
    }

    [Fact]
    public void SaltSeal_Arrangement2d_Fuzz200ProceduralAndAdversarialCases()
    {
        // Known clean closed triangle & square seals must be detected accurately.
        var tri = new[]
        {
            (new Vector2d(0, 0), new Vector2d(4, 0)),
            (new Vector2d(4, 0), new Vector2d(2, 3)),
            (new Vector2d(2, 3), new Vector2d(0, 0))
        };
        List<Polygon2d> triCells = SaltSealDetector.FindClosedSeals(tri, new AxisAlignedBox2d(-1, -1, 5, 4));
        Assert.Contains(triCells, p => Math.Abs(Math.Abs(PlatformerGeometryChecks.SignedArea(p)) - 6.0) < 1e-6);

        var rng = new Random(1414);
        int closedCount = 0;
        var failures = new List<string>();

        for (int trial = 0; trial < 200; trial++)
        {
            double s = (trial % 4 == 0) ? Math.Pow(2.0, (trial / 4) % 5) : 1.0;
            var segs = new List<(Vector2d A, Vector2d B)>();
            int n = 4 + rng.Next(0, 7);
            int mode = trial % 5;

            if (mode == 0)
            {
                // Random star/crossing chords inside a box
                for (int i = 0; i < n; i++)
                {
                    segs.Add((
                        new Vector2d(rng.Next(-4, 5) * s, rng.Next(-4, 5) * s),
                        new Vector2d(rng.Next(-4, 5) * s, rng.Next(-4, 5) * s)));
                }
            }
            else if (mode == 1)
            {
                // Bowtie / X-crossing polygon
                segs.Add((new Vector2d(0, 0) * s, new Vector2d(4, 4) * s));
                segs.Add((new Vector2d(4, 4) * s, new Vector2d(4, 0) * s));
                segs.Add((new Vector2d(4, 0) * s, new Vector2d(0, 4) * s));
                segs.Add((new Vector2d(0, 4) * s, new Vector2d(0, 0) * s));
            }
            else if (mode == 2)
            {
                // Collinear overlapping segments + crossbars
                segs.Add((new Vector2d(0, 0) * s, new Vector2d(4, 0) * s));
                segs.Add((new Vector2d(1, 0) * s, new Vector2d(6, 0) * s));
                segs.Add((new Vector2d(1, 0) * s, new Vector2d(1, 3) * s));
                segs.Add((new Vector2d(4, 0) * s, new Vector2d(4, 3) * s));
                segs.Add((new Vector2d(1, 3) * s, new Vector2d(4, 3) * s));
            }
            else if (mode == 3)
            {
                // T-junctions & near-parallel slants
                segs.Add((new Vector2d(0, 0) * s, new Vector2d(8, 0) * s));
                segs.Add((new Vector2d(4, 0) * s, new Vector2d(4, 4) * s));
                segs.Add((new Vector2d(0, 0) * s, new Vector2d(4, 4) * s));
                segs.Add((new Vector2d(8, 0) * s, new Vector2d(4, 4) * s));
                segs.Add((new Vector2d(0, 0.001 * s), new Vector2d(8, 0.002 * s)));
            }
            else
            {
                // Closed random convex-ish ring + extra salt line through the middle
                double prevAng = 0.0;
                var pts = new List<Vector2d>();
                for (int i = 0; i < n; i++)
                {
                    double ang = prevAng + (2.0 * Math.PI / n) * (0.7 + rng.NextDouble() * 0.6);
                    prevAng = ang;
                    double rad = (2.0 + rng.NextDouble() * 3.0) * s;
                    pts.Add(new Vector2d(Math.Round(Math.Cos(ang) * rad, 3), Math.Round(Math.Sin(ang) * rad, 3)));
                }
                for (int i = 0; i < pts.Count; i++)
                    segs.Add((pts[i], pts[(i + 1) % pts.Count]));
                segs.Add((pts[0], pts[pts.Count / 2]));
            }

            try
            {
                var found = SaltSealDetector.FindClosedSeals(
                    segs,
                    new AxisAlignedBox2d(-10 * s, -10 * s, 10 * s, 10 * s),
                    minArea: 1e-6 * s * s,
                    snapTol: 1e-5 * s);
                closedCount += found.Count;
                foreach (var p in found)
                {
                    if (!PlatformerGeometryChecks.AllFinite(p))
                        failures.Add($"trial={trial} mode={mode} scale={s}: non-finite polygon vertex");
                }
            }
            catch (Exception ex)
            {
                failures.Add($"trial={trial} mode={mode} scale={s}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        output.WriteLine($"Arrangement2d fuzz: 200 trials, {closedCount} closed cells found, {failures.Count} failures.");
        Assert.True(failures.Count == 0, "Arrangement2d fuzz failures:\n" + string.Join("\n", failures.Take(10)));
    }

    private static List<PlatformerInput> BuildReplayScript(int ticks)
    {
        var list = new List<PlatformerInput>(ticks);
        for (int t = 0; t < ticks; t++)
        {
            double moveX = t < 90 ? 1.0 : t < 180 ? -0.5 : t < 320 ? 1.0 : 0.0;
            bool jumpPressed = t == 40 || t == 165 || t == 290;
            bool jumpHeld = (t >= 40 && t < 58) || (t >= 165 && t < 182) || (t >= 290 && t < 306);
            bool dashPressed = t == 100 || t == 210 || t == 360;
            bool pulsePressed = (t % 35 == 10);
            list.Add(new PlatformerInput(moveX, jumpHeld, jumpPressed, dashPressed, pulsePressed));
        }
        return list;
    }

    private static ulong[] RunAndHash(List<PlatformerInput> script, int seed)
    {
        var sim = new PlatformerSimulation(seed: seed);
        var hashes = new ulong[script.Count];
        for (int t = 0; t < script.Count; t++)
        {
            sim.Step(script[t]);
            hashes[t] = sim.ComputeCanonicalStateHash();
        }
        return hashes;
    }

    private static void AssertBitEqual(double expected, double actual, string label)
    {
        if (expected == 0.0) expected = 0.0;
        if (actual == 0.0) actual = 0.0;
        long eb = BitConverter.DoubleToInt64Bits(expected);
        long ab = BitConverter.DoubleToInt64Bits(actual);
        Assert.True(eb == ab, $"{label} bit mismatch: expected={expected:G17} (0x{eb:X16}) vs actual={actual:G17} (0x{ab:X16})");
    }
}
