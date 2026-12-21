using System.Text.Json;
using g3;
using LanternLane.Platformer.Core.Simulation;
using Microsoft.JSInterop;

namespace LanternLane.Platformer.Web;

/// <summary>
/// Thin JSInterop bridge running PlatformerSimulation at a fixed 60 Hz with latched one-shot inputs
/// (so 120 Hz ProMotion iPads never drop taps!) and exporting lightweight JSON frames to Canvas 2D.
/// </summary>
public sealed class PlatformerBridge
{
    private PlatformerSimulation sim = new(seed: 14, worldScale: 1.0);
    private double accumulator;
    private bool pendingJump;
    private bool pendingDash;
    private bool pendingPulse;
    private bool showDebug = true;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    [JSInvokable]
    public void ResetRun()
    {
        sim.Reset();
        accumulator = 0.0;
        pendingJump = false;
        pendingDash = false;
        pendingPulse = false;
    }

    [JSInvokable]
    public void ToggleDebug()
    {
        showDebug = !showDebug;
    }

    [JSInvokable]
    public void DemoCarveAndShatter()
    {
        sim.CarveBarrierAt(new Vector2d(8.45, 3.2), 1.55);
        sim.ShatterWindowAt(new Vector2d(13.8, 9.9));
    }

    [JSInvokable]
    public string StepFrame(double dt, double moveX, bool jumpHeld, bool jumpPressed, bool dashPressed, bool pulsePressed)
    {
        pendingJump |= jumpPressed;
        pendingDash |= dashPressed;
        pendingPulse |= pulsePressed;

        accumulator = Math.Min(0.1, accumulator + Math.Clamp(dt, 0.0, 0.05));
        while (accumulator >= PlatformerSimulation.FixedDt)
        {
            var inp = new PlatformerInput(moveX, jumpHeld, pendingJump, pendingDash, pendingPulse);
            pendingJump = false;
            pendingDash = false;
            pendingPulse = false;
            sim.Step(inp);
            accumulator -= PlatformerSimulation.FixedDt;
        }

        return BuildSnapshotJson();
    }

    private string BuildSnapshotJson()
    {
        var chk = sim.GetCheckStatus();
        var barrierPolys = sim.Barrier.Barrier.Select(gp => new
        {
            outer = PolyPts(gp.Outer),
            holes = gp.Holes.Select(PolyPts).ToArray()
        }).ToArray();

        var shards = sim.Shards.Select(sh => new
        {
            x = R3(sh.Position.x),
            y = R3(sh.Position.y),
            a = R3(sh.Angle),
            v = sh.LocalVerts.Select(v => new[] { R3(v.x), R3(v.y) }).ToArray()
        }).ToArray();

        var projs = sim.Projectiles.Select(p => new
        {
            player = p.FromPlayer,
            x = R3(p.X),
            y = R3(p.Y),
            r = R3(p.Radius)
        }).ToArray();

        var platforms = sim.Platforms.Select(pl => new
        {
            kind = pl.Kind,
            minX = R3(pl.Bounds.MinX),
            minY = R3(pl.Bounds.MinY),
            maxX = R3(pl.Bounds.MaxX),
            maxY = R3(pl.Bounds.MaxY)
        }).ToArray();

        var snapshot = new
        {
            worldW = sim.WorldWidth,
            worldH = sim.WorldHeight,
            tick = sim.Tick,
            status = sim.Status.ToString(),
            lastEvent = sim.LastEvent,
            shake = R3(sim.ScreenShake),
            showDebug,
            hero = new
            {
                x = R3(sim.Hero.X),
                y = R3(sim.Hero.Y),
                vx = R3(sim.Hero.Vx),
                vy = R3(sim.Hero.Vy),
                hw = R3(sim.Hero.HalfW),
                hh = R3(sim.Hero.HalfH),
                facing = sim.Hero.Facing,
                onGround = sim.Hero.OnGround,
                dashing = sim.Hero.DashTimer > 0.0,
                invuln = sim.Hero.InvulnTimer > 0.0,
                hearts = sim.Hero.Hearts,
                maxHearts = sim.Hero.MaxHearts,
                resets = sim.Hero.CheckpointResets
            },
            boss = new
            {
                x = R3(sim.Boss.X),
                y = R3(sim.Boss.Y),
                r = R3(sim.Boss.Radius),
                hp = sim.Boss.Hp,
                maxHp = sim.Boss.MaxHp,
                phase = (int)sim.Boss.Phase,
                hitFlash = sim.Boss.HitFlashTimer > 0.0,
                chargeTelegraph = sim.Boss.ChargeTelegraph,
                charging = sim.Boss.Charging,
                chargeDir = sim.Boss.ChargeDir,
                chargeY = R3(sim.Boss.ChargeTargetY),
                trail = sim.BossTrail.Select(v => new[] { R3(v.x), R3(v.y) }).ToArray()
            },
            platforms,
            barrier = barrierPolys,
            barrierCleared = sim.Barrier.IsCleared,
            pane = new
            {
                minX = R3(sim.StainedGlassPane.MinX),
                minY = R3(sim.StainedGlassPane.MinY),
                maxX = R3(sim.StainedGlassPane.MaxX),
                maxY = R3(sim.StainedGlassPane.MaxY),
                shattered = sim.WindowShattered
            },
            shards,
            projectiles = projs,
            checks = new
            {
                carves = chk.CarveCount,
                carveDelta = chk.LastCarveAreaDelta.ToString("E1"),
                carveOk = chk.CarveAreaConserved,
                shattered = chk.WindowShattered,
                shardCount = chk.ShardCount,
                shatterDelta = chk.ShatterAreaDelta.ToString("E1"),
                shatterOk = chk.ShatterWatertight,
                bpChecks = chk.BroadphaseChecks,
                bpOk = chk.BroadphaseMatchesBruteForce,
                violation = chk.FirstViolation,
                hash = $"0x{sim.ComputeCanonicalStateHash():X16}"
            }
        };

        return JsonSerializer.Serialize(snapshot, JsonOpts);
    }

    private static double[][] PolyPts(Polygon2d poly)
    {
        var arr = new double[poly.VertexCount][];
        for (int i = 0; i < poly.VertexCount; i++)
            arr[i] = new[] { R3(poly[i].x), R3(poly[i].y) };
        return arr;
    }

    private static double R3(double v) => Math.Round(v, 3);
}
