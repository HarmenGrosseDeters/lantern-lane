using System.Diagnostics;
using System.Text.Json;
using g3;
using LanternLane.Poly.Core;
using Microsoft.JSInterop;

namespace LanternLane.Poly.Web;

/// <summary>
/// Blazor bridge for Variant 2 Phase 3 All-In (3-Act polygonal WebGL2 platformer).
/// Exposes packed vertex/edge buffers, Floater (2003) MVC cage handles, visibility light fan,
/// chained multi-mirror bank-shot beams, freehand DrawSeal/DrawSlash, SFX events, and live oracles.
/// </summary>
public sealed class PolyBridge
{
    private readonly PolyPlatformerSimulation sim = new(1.0, PolyAct.Dustwick);
    private double accumulator;
    private bool qJump, qDash, qPulse, qCut, qShatter;

    [JSInvokable] public void Reset() { accumulator = 0; sim.Reset(); }
    [JSInvokable] public void LoadAct(int act) { accumulator = 0; sim.LoadAct((PolyAct)Math.Clamp(act, 0, 2)); }
    [JSInvokable] public void DemoCutAndShatter() => sim.DemoClearAllBlockers();
    [JSInvokable] public void ToggleBlobs() => sim.ToggleBlobMergeSplit();
    [JSInvokable] public void CastSeal() => sim.CastSaltSealAtBoss();

    [JSInvokable]
    public int DrawSealStroke(double[] xy)
    {
        if (xy == null || xy.Length < 6) return 0;
        var pts = new List<Vector2d>(xy.Length / 2);
        for (int i = 0; i + 1 < xy.Length; i += 2)
            pts.Add(new Vector2d(xy[i] * sim.WorldScale, xy[i + 1] * sim.WorldScale));
        return sim.DrawSealFromStroke(pts);
    }

    [JSInvokable]
    public void DrawSlashStroke(double ax, double ay, double bx, double by)
    {
        double s = sim.WorldScale;
        sim.DrawSlash(new Vector2d(ax * s, ay * s), new Vector2d(bx * s, by * s), 1.05 * s);
    }

    /// <summary>Runs a quick S1 timing check (carve + shatter + packed vertex upload) right in the browser / iPad.</summary>
    [JSInvokable]
    public string RunS1Bench()
    {
        var bSim = new PolyPlatformerSimulation(1.0, sim.CurrentAct);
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

        double invS = 1.0 / sim.WorldScale;
        float[] verts = sim.BuildPackedTriangles();
        float[] edges = sim.BuildPackedEdges();
        var o = sim.BuildOracleReport();

        var mirrors = sim.ArenaMirrors.Select(m => new
        {
            ax = Math.Round(m.A.x * invS, 3),
            ay = Math.Round(m.A.y * invS, 3),
            bx = Math.Round(m.B.x * invS, 3),
            by = Math.Round(m.B.y * invS, 3),
            nx = Math.Round(m.Normal.x, 3),
            ny = Math.Round(m.Normal.y, 3)
        }).ToArray();

        var beamSegs = sim.LastBeam.Segments.Select(pl =>
        {
            var pts = new double[pl.VertexCount][];
            for (int i = 0; i < pl.VertexCount; i++)
                pts[i] = new[] { Math.Round(pl[i].x * invS, 3), Math.Round(pl[i].y * invS, 3) };
            return pts;
        }).ToArray();

        var cage = sim.BossCage.DeformedCage.Select(p => new[] { Math.Round(p.x * invS, 3), Math.Round(p.y * invS, 3) }).ToArray();
        var lightRing = sim.HeroLight != null
            ? sim.HeroLight.Ring.Select(p => new[] { Math.Round(p.x * invS, 2), Math.Round(p.y * invS, 2) }).ToArray()
            : Array.Empty<double[]>();

        var sfx = sim.PendingSfx.Select(e => new { k = e.Kind, p = Math.Round(e.Param, 2) }).ToArray();
        sim.PendingSfx.Clear();

        return JsonSerializer.Serialize(new
        {
            w = PolyPlatformerSimulation.BaseWidth,
            h = PolyPlatformerSimulation.BaseHeight,
            act = (int)sim.CurrentAct,
            bossName = sim.BossName,
            maxBossHp = sim.MaxBossHp,
            bossHp = sim.BossHp,
            bossPhase = sim.BossPhase,
            hearts = sim.HeroHearts,
            combo = sim.ComboCount,
            time = Math.Round(sim.Time, 2),
            victory = sim.Victory,
            shake = Math.Round(sim.ShakeIntensity, 3),
            lastEvent = sim.LastEvent,
            stepMs = Math.Round(stepMs, 3),
            triCount = verts.Length / 18,
            vertCount = verts.Length / 6,
            blobCount = sim.Blobs.Count,
            sealsCast = sim.SealsCast,
            beamOrigin = new[] { Math.Round(sim.BeamOrigin.x * invS, 3), Math.Round(sim.BeamOrigin.y * invS, 3) },
            mirrors,
            beam = new
            {
                segs = beamSegs,
                blocked = sim.LastBeam.BlockedByEctoplasm,
                hitMirror = sim.LastBeam.HitMirror,
                hitBoss = sim.LastBeam.HitBoss,
                bounces = sim.LastBeam.BounceCount
            },
            cage,
            light = sim.HeroLight != null ? new
            {
                ox = Math.Round(sim.HeroLight.Origin.x * invS, 3),
                oy = Math.Round(sim.HeroLight.Origin.y * invS, 3),
                r = Math.Round(sim.HeroLight.Radius * invS, 2),
                ring = lightRing
            } : null,
            sparks = sim.Sparks.Select(sp => new object[] { Math.Round(sp.X * invS, 2), Math.Round(sp.Y * invS, 2), Math.Round(sp.Life, 2), sp.Kind }).ToArray(),
            sfx,
            verts,
            edges,
            bolts = sim.Bolts.Select(b => new object[] { Math.Round(b.X * invS, 2), Math.Round(b.Y * invS, 2), b.Player ? 1 : 0 }).ToArray(),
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
                blobCount = o.SoftBlobCount,
                blobDrift = o.MaxBlobAreaDriftPct,
                blobsOk = o.BlobsOk,
                bpChecks = o.BroadphaseChecks,
                bpOk = o.BroadphaseOk,
                finite = o.AllFinite,
                mvcErr = o.MvcCanaryErr.ToString("E1"),
                visTris = o.VisTris,
                visArea = o.VisArea,
                mistPct = o.MistCoveragePct,
                sealCells = o.SealCells,
                bounces = o.BeamBounces,
                hash = o.StateHashHex,
                violation = o.FirstViolation
            }
        });
    }
}
