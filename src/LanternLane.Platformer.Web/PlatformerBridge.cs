using System.Text.Json;
using g3;
using LanternLane.Platformer.Core.Geometry;
using LanternLane.Platformer.Core.Simulation;
using Microsoft.JSInterop;

namespace LanternLane.Platformer.Web;

/// <summary>
/// Complete-edition JSInterop bridge supporting scrolling approach levels (48x14) or instant boss rush,
/// all 7 bosses (6 shared ghosts + The Bell-Tower Collector), both co-op heroes with 3-frame art &amp;
/// flowing Bezier capes, Cozy/Hero difficulty, speedrun timer, DE/EN toggle, 120 Hz input latching,
/// PolygonFont2d boss sigils, and live geometry3Sharp self-checks.
/// </summary>
public sealed class PlatformerBridge
{
    private readonly PlatformerSimulation sim = new(seed: 14, worldScale: 1.0);
    private string currentBossId = "dustwick";
    private bool scrollingMode = true;
    private string lang = "de";
    private double accumulator;
    private bool showDebug = true;

    private bool p0Jump, p0Dash, p0Pulse, p0Seal;
    private bool p1Jump, p1Dash, p1Pulse, p1Grapple, p1Trap, p1Music, p1Seal;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public PlatformerBridge()
    {
        sim.LoadBoss("dustwick", enableCoop: true, scrollingApproach: scrollingMode);
    }

    [JSInvokable]
    public void LoadBoss(string bossId)
    {
        currentBossId = bossId;
        sim.LoadBoss(bossId, enableCoop: true, scrollingApproach: scrollingMode);
        ClearLatches();
    }

    [JSInvokable]
    public void SetScrollingMode(bool enabled)
    {
        scrollingMode = enabled;
        sim.LoadBoss(currentBossId, enableCoop: true, scrollingApproach: scrollingMode);
        ClearLatches();
    }

    [JSInvokable]
    public void SkipToBoss()
    {
        sim.SkipToBossArena();
    }

    [JSInvokable]
    public void SetDifficulty(string diff)
    {
        sim.SetDifficulty(diff);
        sim.LoadBoss(currentBossId, enableCoop: true, scrollingApproach: scrollingMode);
        ClearLatches();
    }

    [JSInvokable]
    public void ResetRun()
    {
        sim.LoadBoss(currentBossId, enableCoop: true, scrollingApproach: scrollingMode);
        ClearLatches();
    }

    [JSInvokable]
    public void SetLanguage(string nextLang)
    {
        lang = string.Equals(nextLang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "de";
    }

    [JSInvokable]
    public void SetActiveSoloRole(int roleIndex)
    {
        sim.SetActiveSoloRole(roleIndex);
    }

    [JSInvokable]
    public void ToggleBuddy()
    {
        sim.SetBuddyFollow(!sim.BuddyFollow);
    }

    [JSInvokable]
    public void ToggleDebug()
    {
        showDebug = !showDebug;
    }

    [JSInvokable]
    public void DemoCarveAndShatter()
    {
        double ox = sim.ArenaOffsetX;
        if (sim.CurrentBossSpec.HasCarveBarrier)
            sim.CarveBarrierAt(new Vector2d(ox + 8.45, 3.2), 1.55);
        if (sim.CurrentBossSpec.HasGlassPane)
            sim.ShatterWindowAt(new Vector2d(ox + 13.8, 9.9));
        sim.EmitSfx("shatter");
    }

    [JSInvokable]
    public string StepCoopFrame(
        double dt,
        double p0Move, bool p0JumpHeld, bool p0JumpPressed, bool p0DashPressed, bool p0PulsePressed, bool p0ParryHeld, bool p0SealPressed,
        double p1Move, bool p1JumpHeld, bool p1JumpPressed, bool p1DashPressed, bool p1PulsePressed, bool p1GrapplePressed, bool p1TrapPressed, bool p1MusicPressed, bool p1SealPressed)
    {
        p0Jump |= p0JumpPressed; p0Dash |= p0DashPressed; p0Pulse |= p0PulsePressed; p0Seal |= p0SealPressed;
        p1Jump |= p1JumpPressed; p1Dash |= p1DashPressed; p1Pulse |= p1PulsePressed;
        p1Grapple |= p1GrapplePressed; p1Trap |= p1TrapPressed; p1Music |= p1MusicPressed; p1Seal |= p1SealPressed;

        accumulator = Math.Min(0.1, accumulator + Math.Clamp(dt, 0.0, 0.05));
        while (accumulator >= PlatformerSimulation.FixedDt)
        {
            var i0 = new PlatformerInput(p0Move, p0JumpHeld, p0Jump, p0Dash, p0Pulse, ParryHeld: p0ParryHeld, SealPressed: p0Seal);
            var i1 = new PlatformerInput(p1Move, p1JumpHeld, p1Jump, p1Dash, p1Pulse, GrapplePressed: p1Grapple, TrapPressed: p1Trap, MusicPressed: p1Music, SealPressed: p1Seal);
            p0Jump = p0Dash = p0Pulse = p0Seal = false;
            p1Jump = p1Dash = p1Pulse = p1Grapple = p1Trap = p1Music = p1Seal = false;
            sim.StepCoop(i0, i1);
            accumulator -= PlatformerSimulation.FixedDt;
        }

        return BuildSnapshotJson();
    }

    private void ClearLatches()
    {
        accumulator = 0.0;
        p0Jump = p0Dash = p0Pulse = p0Seal = false;
        p1Jump = p1Dash = p1Pulse = p1Grapple = p1Trap = p1Music = p1Seal = false;
    }

    private string BuildSnapshotJson()
    {
        var chk = sim.GetCheckStatus();
        var spec = sim.CurrentBossSpec;
        bool isDe = lang == "de";

        var sfx = new List<string>();
        while (sim.SfxQueue.Count > 0)
            sfx.Add(sim.SfxQueue.Dequeue());

        var barrierPolys = sim.Barrier.Barrier.Select(gp => new
        {
            outer = PolyPts(gp.Outer),
            holes = gp.Holes.Select(PolyPts).ToArray()
        }).ToArray();

        var shards = sim.Shards.Select(sh => new
        {
            x = R3(sh.Position.x), y = R3(sh.Position.y), a = R3(sh.Angle),
            v = sh.LocalVerts.Select(v => new[] { R3(v.x), R3(v.y) }).ToArray()
        }).ToArray();

        double[][]? grappleRope = null;
        if (sim.Tinkerer.Grappling)
        {
            var p0 = new Vector2d(sim.Tinkerer.X, sim.Tinkerer.Y + 0.15);
            var p2 = new Vector2d(sim.Tinkerer.GrappleTargetX, sim.Tinkerer.GrappleTargetY);
            var p1 = new Vector2d((p0.x + p2.x) * 0.5, (p0.y + p2.y) * 0.5 - 0.85);
            grappleRope = CurveHelpers.SampleQuadraticBezier(p0, p1, p2, 8)
                .Select(v => new[] { R3(v.x), R3(v.y) }).ToArray();
        }

        var lighterCape = VectorSigil.SampleFlowingCape(
            new Vector2d(sim.Hero.X - sim.Hero.Facing * 0.18, sim.Hero.Y + 0.25),
            sim.Hero.Facing, sim.Hero.Vx, sim.Hero.Vy, sim.Time, 1.05, 6)
            .Select(v => new[] { R3(v.x), R3(v.y) }).ToArray();

        var tinkererScarf = VectorSigil.SampleFlowingCape(
            new Vector2d(sim.Tinkerer.X - sim.Tinkerer.Facing * 0.16, sim.Tinkerer.Y + 0.28),
            sim.Tinkerer.Facing, sim.Tinkerer.Vx, sim.Tinkerer.Vy, sim.Time + 0.8, 0.72, 5)
            .Select(v => new[] { R3(v.x), R3(v.y) }).ToArray();

        var snapshot = new
        {
            worldW = sim.LevelWidth,
            worldH = sim.WorldHeight,
            arenaOffsetX = R3(sim.ArenaOffsetX),
            scrolling = sim.ScrollingMode,
            bossEngaged = sim.BossEngaged,
            difficulty = sim.Difficulty,
            speedrun = R3(sim.SpeedrunSeconds),
            tick = sim.Tick,
            lang,
            status = sim.Status.ToString(),
            lastEvent = sim.LastEvent,
            shake = R3(sim.ScreenShake),
            showDebug,
            activeSolo = sim.ActiveSoloRole,
            buddyFollow = sim.BuddyFollow,
            combo = sim.ComboCount,
            clues = sim.ClueLanternsCollected,
            seals = sim.SealCount,
            parries = sim.ParryCount,
            trapCatches = sim.TrapCatchCount,
            sfx,
            spec = new
            {
                id = spec.Id,
                name = isDe ? spec.NameDe : spec.NameEn,
                arena = isDe ? spec.ArenaDe : spec.ArenaEn,
                trapKind = spec.TrapKind,
                trapName = isDe ? spec.TrapDe : spec.TrapEn,
                accent = spec.AccentHex,
                floorTex = spec.FloorTex,
                backdrop = spec.BackdropImg,
                skyTop = spec.SkyTopHex,
                skyBottom = spec.SkyBottomHex,
                slippery = spec.SlipperyFloor,
                hasBarrier = spec.HasCarveBarrier,
                hasPane = spec.HasGlassPane
            },
            lighter = HeroDto(sim.Hero, lighterCape),
            tinkerer = HeroDto(sim.Tinkerer, tinkererScarf),
            grappleRope,
            boss = new
            {
                id = sim.Boss.Id,
                x = R3(sim.Boss.X), y = R3(sim.Boss.Y), r = R3(sim.Boss.Radius),
                hp = sim.Boss.Hp, maxHp = sim.Boss.MaxHp, phase = (int)sim.Boss.Phase,
                hitFlash = sim.Boss.HitFlashTimer > 0.0,
                shield = sim.Boss.ShieldActive,
                staggered = sim.Boss.StaggerTimer > 0.0,
                invisible = sim.Boss.Invisible,
                lured = sim.Boss.LuredToMusic,
                chargeTelegraph = sim.Boss.ChargeTelegraph,
                charging = sim.Boss.Charging,
                chargeY = R3(sim.Boss.ChargeTargetY),
                trail = sim.BossTrail.Select(v => new[] { R3(v.x), R3(v.y) }).ToArray(),
                decoys = sim.BossDecoys.Where(d => d.Active).Select(d => new { x = R3(d.X), y = R3(d.Y), r = R3(d.Radius) }).ToArray(),
                shieldHull = sim.ShieldHull.Select(v => new[] { R3(v.x), R3(v.y) }).ToArray(),
                metaballs = sim.MetaballContours.Select(seg => new[] { R3(seg.A.x), R3(seg.A.y), R3(seg.B.x), R3(seg.B.y) }).ToArray(),
                sigil = sim.BossSigilVerts.Select(v => new[] { R3(v.x), R3(v.y) }).ToArray()
            },
            platforms = sim.Platforms.Select(pl => new
            {
                kind = pl.Kind,
                minX = R3(pl.Bounds.MinX), minY = R3(pl.Bounds.MinY),
                maxX = R3(pl.Bounds.MaxX), maxY = R3(pl.Bounds.MaxY)
            }).ToArray(),
            ramps = sim.SlopeRamps.Select(rm => new
            {
                ax = R3(rm.A.x), ay = R3(rm.A.y), bx = R3(rm.B.x), by = R3(rm.B.y)
            }).ToArray(),
            movingBooks = sim.MovingBooks.Select(mb => new
            {
                color = mb.ColorName,
                x = R3(mb.CurrentX), y = R3(mb.CurrentY),
                w = R3(mb.Width), h = R3(mb.Height)
            }).ToArray(),
            hooks = sim.GrappleHooks.Select(h => new
            {
                x = R3(h.X), y = R3(h.Y),
                isBell = h.IsBell, frozen = h.Frozen, swing = R3(Math.Sin(h.SwingPhase) * 0.14)
            }).ToArray(),
            clueLanterns = sim.ClueLanterns.Where(c => !c.Collected).Select(c => new { x = R3(c.X), y = R3(c.Y) }).ToArray(),
            valves = sim.SteamValves.Select(v => new { x = R3(v.X), y = R3(v.Y), on = v.Activated }).ToArray(),
            saltWall = new { active = sim.SaltWall.Active, x = R3(sim.SaltWall.X), y = R3(sim.SaltWall.Y), hw = R3(sim.SaltWall.HalfW), hh = R3(sim.SaltWall.HalfH) },
            armedTrap = new { armed = sim.ArmedTrap.Armed, kind = sim.ArmedTrap.Kind, x = R3(sim.ArmedTrap.X), y = R3(sim.ArmedTrap.Y), r = R3(sim.ArmedTrap.Radius), trig = sim.ArmedTrap.TriggeredTimer > 0.0 },
            musicBox = new { active = sim.MusicDecoy.Active, x = R3(sim.MusicDecoy.X), y = R3(sim.MusicDecoy.Y) },
            activeSeal = new { active = sim.ActiveSeal.Timer > 0.0, alpha = R3(sim.ActiveSeal.Timer), verts = sim.ActiveSeal.Verts.Select(v => new[] { R3(v.x), R3(v.y) }).ToArray() },
            barrier = barrierPolys,
            barrierCleared = sim.Barrier.IsCleared,
            pane = new
            {
                minX = R3(sim.StainedGlassPane.MinX), minY = R3(sim.StainedGlassPane.MinY),
                maxX = R3(sim.StainedGlassPane.MaxX), maxY = R3(sim.StainedGlassPane.MaxY),
                shattered = sim.WindowShattered
            },
            shards,
            projectiles = sim.Projectiles.Select(p => new
            {
                player = p.FromPlayer, reflected = p.Reflected, salt = p.IsSalt,
                debris = p.IsDebris, icicle = p.IsIcicle, ember = p.IsEmber,
                x = R3(p.X), y = R3(p.Y), r = R3(p.Radius)
            }).ToArray(),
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
                metaballSegs = sim.MetaballContours.Count,
                hullVerts = sim.ShieldHull.Count,
                seals = sim.SealCount,
                sigilVerts = sim.BossSigilVerts.Length,
                violation = chk.FirstViolation,
                hash = $"0x{sim.ComputeCanonicalStateHash():X16}"
            }
        };

        return JsonSerializer.Serialize(snapshot, JsonOpts);
    }

    private static object HeroDto(HeroState h, double[][] cape) => new
    {
        x = R3(h.X), y = R3(h.Y), vx = R3(h.Vx), vy = R3(h.Vy),
        hw = R3(h.HalfW), hh = R3(h.HalfH),
        facing = h.Facing, onGround = h.OnGround,
        dashing = h.DashTimer > 0.0, invuln = h.InvulnTimer > 0.0,
        gliding = h.CapeGliding, parrying = h.Parrying,
        grappling = h.Grappling, wallSlide = h.WallSlideDir,
        needsRevive = h.NeedsRevive,
        hearts = h.Hearts, maxHearts = h.MaxHearts, resets = h.CheckpointResets,
        cape
    };

    private static double[][] PolyPts(Polygon2d poly)
    {
        var arr = new double[poly.VertexCount][];
        for (int i = 0; i < poly.VertexCount; i++)
            arr[i] = new[] { R3(poly[i].x), R3(poly[i].y) };
        return arr;
    }

    private static double R3(double v) => Math.Round(v, 3);
}
