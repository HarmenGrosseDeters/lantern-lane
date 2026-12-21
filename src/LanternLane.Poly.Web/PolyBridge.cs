using System.Diagnostics;
using System.Text.Json;
using LanternLane.Poly.Core;
using Microsoft.JSInterop;

namespace LanternLane.Poly.Web;

/// <summary>
/// Blazor bridge for Variant 2 (fully polygonal platformer).
/// Exposes packed float[] vertex/edge buffers for WebGL2, runtime oracles, and the S1/S2 benchmark runner.
/// </summary>
public sealed class PolyBridge
{
    private readonly PolyPlatformerSimulation sim = new(1.0);
    private double accumulator;
    private bool qJump, qDash, qPulse, qCut, qShatter;

    [JSInvokable] public void Reset() { accumulator = 0; sim.Reset(); }
    [JSInvokable] public void DemoCutAndShatter()
    {
        sim.CarveAt(new g3.Vector2d(9.6, 3.6), 1.45);
        sim.ShatterGlassAt(new g3.Vector2d(15.2, 10.2));
    }

    /// <summary>Runs a quick S1 timing check (carve + shatter + packed vertex upload) right in the browser / iPad.</summary>
    [JSInvokable]
    public string RunS1Bench()
    {
        var bSim = new PolyPlatformerSimulation(1.0);
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 60; i++)
            bSim.Step(new PolyInput(1.0, false, false, false, i % 10 == 0, CutPressed: i == 20, ShatterPressed: i == 40));
        sw.Stop();
        double avgMs = sw.Elapsed.TotalMilliseconds / 60.0;
        var v = bSim.BuildPackedTriangles();
        return JsonSerializer.Serialize(new { avgMs = Math.Round(avgMs, 3), tris = v.Length / 18, verts = v.Length / 6 });
    }

    [JSInvokable]
    public string StepFrame(double dt, double moveX, bool jumpHeld, bool jumpPressed, bool dashPressed, bool pulsePressed, bool cutPressed, bool shatterPressed)
    {
        qJump |= jumpPressed; qDash |= dashPressed; qPulse |= pulsePressed; qCut |= cutPressed; qShatter |= shatterPressed;
        accumulator = Math.Min(0.1, accumulator + Math.Clamp(dt, 0.0, 0.05));
        double stepMs = 0.0;
        var sw = Stopwatch.StartNew();
        while (accumulator >= PolyPlatformerSimulation.FixedDt)
        {
            sim.Step(new PolyInput(moveX, jumpHeld, qJump, qDash, qPulse, qCut, qShatter));
            qJump = qDash = qPulse = qCut = qShatter = false;
            accumulator -= PolyPlatformerSimulation.FixedDt;
        }
        sw.Stop();
        stepMs = sw.Elapsed.TotalMilliseconds;

        float[] verts = sim.BuildPackedTriangles();
        float[] edges = sim.BuildPackedEdges();
        var o = sim.BuildOracleReport();
        return JsonSerializer.Serialize(new
        {
            w = PolyPlatformerSimulation.BaseWidth,
            h = PolyPlatformerSimulation.BaseHeight,
            time = Math.Round(sim.Time, 2),
            bossHp = sim.BossHp,
            bossPhase = sim.BossPhase,
            victory = sim.Victory,
            lastEvent = sim.LastEvent,
            stepMs = Math.Round(stepMs, 3),
            triCount = verts.Length / 18,
            vertCount = verts.Length / 6,
            verts,
            edges,
            bolts = sim.Bolts.Select(b => new[] { Math.Round(b.X, 2), Math.Round(b.Y, 2) }).ToArray(),
            oracle = new
            {
                cuts = o.CutsPerformed,
                cutErr = o.LastCutRelErr.ToString("E1"),
                cutsOk = o.AllCutsOk,
                shattered = o.GlassShattered,
                shards = o.GlassShards,
                shatterErr = o.ShatterRelErr.ToString("E1"),
                shatterOk = o.ShatterOk,
                flipped = o.TotalFlippedTriangles,
                blobDrift = o.MaxBlobAreaDriftPct,
                blobsOk = o.BlobsOk,
                bpChecks = o.BroadphaseChecks,
                bpOk = o.BroadphaseOk,
                finite = o.AllFinite,
                hash = o.StateHashHex,
                violation = o.FirstViolation
            }
        });
    }
}
