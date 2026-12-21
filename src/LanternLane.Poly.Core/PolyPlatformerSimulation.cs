using g3;
using g3.Clipper2;

namespace LanternLane.Poly.Core;

/// <summary>
/// Variant 2 (Fully Polygonal Lantern Lane Platformer) — Phase 3 All-In Edition.
/// Every foreground object is a live polygon mesh powered by geometry3Sharp:
/// - Floater (2003) 2D Mean Value Coordinates (MVC) cage deformation on every boss
/// - Real-time 2D visibility polygon light &amp; cast shadows opening as you carve walls
/// - Clipper2 mist blanket subtraction (Act II Hushmire)
/// - Chained multi-mirror laser bank shots clipped against carved ectoplasm walls
/// - Freehand mouse/touch Draw-to-Seal (Arrangement2d + GraphCells2d) and Draw-to-Slash
/// - Soft-blob Union/Difference merge &amp; split with Verlet springs and flip-rollback guard
/// - Watertight CDT stained glass &amp; ice-bridge shattering
/// - 3 distinct boss Acts (Dustwick, Hushmire, Frostbell), fully deterministic and 2^k scale-invariant!
/// </summary>
public sealed class PolyPlatformerSimulation
{
    public const double FixedDt = 1.0 / 60.0;
    public const double BaseWidth = 28.0;
    public const double BaseHeight = 14.0;
    public const int FloatsPerVertex = 6; // x, y, u, v, matId, cutFlag

    public double WorldScale { get; }
    public double WorldWidth => BaseWidth * WorldScale;
    public double WorldHeight => BaseHeight * WorldScale;
    public PolyAct CurrentAct { get; private set; } = PolyAct.Dustwick;
    public string BossName => CurrentAct switch
    {
        PolyAct.Hushmire => "Hushmire",
        PolyAct.Frostbell => "Frostbell",
        _ => "Dustwick"
    };
    public int MaxBossHp => CurrentAct switch
    {
        PolyAct.Hushmire => 15,
        PolyAct.Frostbell => 18,
        _ => 12
    };

    public int Tick { get; private set; }
    public double Time { get; private set; }
    public bool Victory { get; private set; }
    public string LastEvent { get; private set; } = "Variant 2 — Every shape is a polygon mesh!";

    // Hero state (polygon mesh with Tier A squash & stretch + double jump)
    public double HeroX { get; set; }
    public double HeroY { get; set; }
    public double HeroVx { get; set; }
    public double HeroVy { get; set; }
    public int HeroFacing { get; private set; } = 1;
    public bool HeroOnGround { get; private set; }
    public int HeroHearts { get; private set; } = 4;
    private int jumpsRemaining = 2;
    private double coyoteTimer;
    private double jumpBufferTimer;
    private double dashTimer;
    private double dashCooldown;
    private double pulseCooldown;
    private double invulnTimer;
    private double squashX = 1.0, squashY = 1.0;

    // Boss state (UV-skinned painted polygon mesh deformed by live Floater 2003 MVC Cage!)
    public double BossX { get; private set; }
    public double BossY { get; private set; }
    public int BossHp { get; private set; } = 12;
    public int BossPhase { get; private set; } = 1;
    private double bossHitFlash;
    private double bossAttackTimer;
    private double beamDamageTimer;
    private double prevBossX;

    // Feel & feedback (deterministic)
    public double HitstopTimer { get; private set; }
    public double ShakeIntensity { get; private set; }
    public int ComboCount { get; private set; }
    public double ComboTimer { get; private set; }
    public List<PolySfxEvent> PendingSfx { get; } = new();
    public List<(double X, double Y, double Vx, double Vy, double Life, string Kind)> Sparks { get; } = new();

    // Polygon scene meshes
    public List<PolyMesh2d> Terrain { get; } = new();
    public List<PolyMesh2d> EctoplasmWall { get; } = new();
    public PolyMesh2d GlassIntact { get; private set; } = null!;
    public List<PolyMesh2d> GlassShards { get; } = new();
    public List<Vector2d> ShardVels { get; } = new();
    public PolyMesh2d HeroMesh { get; private set; } = null!;
    public PolyMesh2d BossMesh { get; private set; } = null!;
    public CageDeformer2d BossCage { get; private set; } = null!;
    public double MvcCanaryErr { get; private set; }

    public List<DeformEngine.SoftBlobBody> Blobs { get; } = new();
    public DeformEngine.SoftBlobBody SoftBlob => Blobs[0];
    public DeformEngine.SoftBlobBody LanternRing { get; private set; } = null!;
    public List<PolyMesh2d> SealMeshes { get; } = new();
    public List<double> SealTimers { get; } = new();
    public List<PolyMesh2d> MistMeshes { get; } = new();
    public double MistCoveragePct { get; private set; }

    public Vector2d BeamOrigin { get; private set; }
    public Vector2d BeamDir { get; private set; } = new(1, 0);
    public List<(Vector2d A, Vector2d B, Vector2d Normal)> ArenaMirrors { get; } = new();
    public (Vector2d A, Vector2d B, Vector2d Normal) ArenaMirror => ArenaMirrors[0];
    public ClippedBeamResult LastBeam { get; private set; } = new(new List<PolyLine2d>(), false, false, false, 0);
    public VisibilityFanResult HeroLight { get; private set; } = null!;

    public double LastBlobOpDriftPct { get; private set; }
    public int LastBlobOpCount { get; private set; }
    public int SealsCast { get; private set; }
    public int LastSealCells { get; private set; }
    public List<(double X, double Y, double Vx, double Vy, double Life, bool Player)> Bolts { get; } = new();

    public bool GlassShattered { get; private set; }
    public double LastCutRelErr { get; private set; }
    public int CutsPerformed { get; private set; }
    public bool AllCutsOk { get; private set; } = true;
    public double ShatterRelErr { get; private set; }
    public bool ShatterOk { get; private set; } = true;
    public int BroadphaseChecks { get; private set; }
    public bool BroadphaseOk { get; private set; } = true;
    public string? FirstViolation { get; private set; }

    private int nextId = 100;
    private readonly List<float> packedVerts = new(24576);
    private readonly List<float> packedEdges = new(8192);
    private readonly List<(Vector2d A, Vector2d B)> occluderCache = new(256);

    public PolyPlatformerSimulation(double worldScale = 1.0, PolyAct startAct = PolyAct.Dustwick)
    {
        WorldScale = worldScale;
        CurrentAct = startAct;
        Reset();
    }

    public void LoadAct(PolyAct act)
    {
        CurrentAct = act;
        Reset();
    }

    public void Reset()
    {
        double s = WorldScale;
        Tick = 0; Time = 0.0; Victory = false;
        CutsPerformed = 0; LastCutRelErr = 0.0; AllCutsOk = true;
        GlassShattered = false; ShatterRelErr = 0.0; ShatterOk = true;
        BroadphaseChecks = 0; BroadphaseOk = true; FirstViolation = null;
        LastBlobOpDriftPct = 0.0; LastBlobOpCount = 0; SealsCast = 0; LastSealCells = 0;
        MistCoveragePct = 0.0; HitstopTimer = 0.0; ShakeIntensity = 0.0;
        ComboCount = 0; ComboTimer = 0.0; bossHitFlash = 0.0;
        bossAttackTimer = 2.6; beamDamageTimer = 0.65;

        Terrain.Clear(); EctoplasmWall.Clear(); GlassShards.Clear(); ShardVels.Clear();
        Bolts.Clear(); Blobs.Clear(); SealMeshes.Clear(); SealTimers.Clear();
        MistMeshes.Clear(); ArenaMirrors.Clear(); PendingSfx.Clear(); Sparks.Clear();

        // Outer stone arena shell
        Terrain.Add(CutAndUvEngine.BuildWorldRect(1, PolyMaterial.Stone, 0 * s, 0 * s, 28 * s, 1.5 * s, 3.0 * s));
        Terrain.Add(CutAndUvEngine.BuildWorldRect(2, PolyMaterial.Stone, 0 * s, 1.5 * s, 0.8 * s, 14 * s, 3.0 * s));
        Terrain.Add(CutAndUvEngine.BuildWorldRect(3, PolyMaterial.Stone, 27.2 * s, 1.5 * s, 28 * s, 14 * s, 3.0 * s));

        if (CurrentAct == PolyAct.Dustwick)
        {
            Terrain.Add(CutAndUvEngine.BuildWorldRect(4, PolyMaterial.Wood, 2.0 * s, 4.1 * s, 6.4 * s, 4.7 * s, 3.0 * s));
            Terrain.Add(CutAndUvEngine.BuildWorldRect(5, PolyMaterial.Ice, 12.2 * s, 5.5 * s, 18.2 * s, 6.1 * s, 3.2 * s));
            Terrain.Add(CutAndUvEngine.BuildWorldRect(6, PolyMaterial.Wood, 19.6 * s, 3.8 * s, 25.0 * s, 4.4 * s, 3.0 * s));

            EctoplasmWall.Add(CutAndUvEngine.BuildWorldRect(10, PolyMaterial.Ectoplasm, 8.6 * s, 1.5 * s, 10.6 * s, 7.6 * s, 2.6 * s, destructible: true));
            GlassIntact = CutAndUvEngine.BuildWorldRect(11, PolyMaterial.Glass, 13.0 * s, 8.2 * s, 17.4 * s, 12.2 * s, 2.8 * s, destructible: true);

            var blobA = CutAndUvEngine.BuildRegularPolygon(12, PolyMaterial.Ectoplasm, new Vector2d(5.45 * s, 2.7 * s), 0.75 * s, 12, 2.2 * s, worldSpaceUv: true);
            var blobB = CutAndUvEngine.BuildRegularPolygon(13, PolyMaterial.Ectoplasm, new Vector2d(7.10 * s, 2.7 * s), 0.72 * s, 12, 2.2 * s, worldSpaceUv: true);
            Blobs.Add(new DeformEngine.SoftBlobBody(blobA, s));
            Blobs.Add(new DeformEngine.SoftBlobBody(blobB, s));

            BeamOrigin = new Vector2d(5.2 * s, 3.6 * s);
            BeamDir = new Vector2d(1.0, 0.0);
            ArenaMirrors.Add(BuildMirror(16.6 * s, 3.6 * s, new Vector2d(-0.30697, 0.95172), 1.25 * s));

            BossMesh = CutAndUvEngine.BuildSkinnedGrid(21, PolyMaterial.SkinDustwick, 2.55 * s, 2.75 * s, 6, 6);
            BossX = 22.4 * s; BossY = 7.4 * s;
            LastEvent = "Act I · Dustwick — Carve the wall to aim the Mirror Beam!";
        }
        else if (CurrentAct == PolyAct.Hushmire)
        {
            Terrain.Add(CutAndUvEngine.BuildWorldRect(4, PolyMaterial.Wood, 1.8 * s, 4.4 * s, 6.2 * s, 5.0 * s, 3.0 * s));
            Terrain.Add(CutAndUvEngine.BuildWorldRect(5, PolyMaterial.Wood, 14.8 * s, 4.6 * s, 19.6 * s, 5.2 * s, 3.0 * s));
            Terrain.Add(CutAndUvEngine.BuildWorldRect(6, PolyMaterial.Ice, 18.6 * s, 8.2 * s, 24.4 * s, 8.8 * s, 3.2 * s));

            // Two ectoplasm mist pillars blocking a Z-shaped DOUBLE-BOUNCE laser bank shot!
            EctoplasmWall.Add(CutAndUvEngine.BuildWorldRect(10, PolyMaterial.Ectoplasm, 7.4 * s, 1.5 * s, 9.0 * s, 8.5 * s, 2.6 * s, destructible: true));
            EctoplasmWall.Add(CutAndUvEngine.BuildWorldRect(14, PolyMaterial.Ectoplasm, 11.4 * s, 5.5 * s, 13.8 * s, 7.0 * s, 2.6 * s, destructible: true));
            GlassIntact = CutAndUvEngine.BuildWorldRect(11, PolyMaterial.Glass, 18.5 * s, 9.2 * s, 22.5 * s, 12.6 * s, 2.8 * s, destructible: true);

            var blobA = CutAndUvEngine.BuildRegularPolygon(12, PolyMaterial.Ectoplasm, new Vector2d(4.9 * s, 2.6 * s), 0.72 * s, 12, 2.2 * s, worldSpaceUv: true);
            var blobB = CutAndUvEngine.BuildRegularPolygon(13, PolyMaterial.Ectoplasm, new Vector2d(6.35 * s, 2.6 * s), 0.70 * s, 12, 2.2 * s, worldSpaceUv: true);
            Blobs.Add(new DeformEngine.SoftBlobBody(blobA, s));
            Blobs.Add(new DeformEngine.SoftBlobBody(blobB, s));

            // Double-bounce bank shot: (4.0,3.8) -> (+X) -> Mirror1 (12.6,3.8) -> (+Y) -> Mirror2 (12.6,9.8) -> Hushmire (21.4,7.8)!
            BeamOrigin = new Vector2d(4.0 * s, 3.8 * s);
            BeamDir = new Vector2d(1.0, 0.0);
            ArenaMirrors.Add(BuildMirror(12.6 * s, 3.8 * s, new Vector2d(-0.70710678, 0.70710678), 1.25 * s));
            ArenaMirrors.Add(BuildMirror(12.6 * s, 9.8 * s, new Vector2d(0.62381, -0.78158), 1.25 * s));

            BossMesh = CutAndUvEngine.BuildSkinnedGrid(21, PolyMaterial.SkinHushmire, 2.75 * s, 2.95 * s, 6, 6);
            BossX = 21.4 * s; BossY = 7.8 * s;
            LastEvent = "Act II · Hushmire — Double-mirror bank shot & mist polygon carving!";
        }
        else // PolyAct.Frostbell
        {
            Terrain.Add(CutAndUvEngine.BuildWorldRect(4, PolyMaterial.Ice, 1.8 * s, 4.2 * s, 6.2 * s, 4.8 * s, 3.2 * s));
            Terrain.Add(CutAndUvEngine.BuildWorldRect(5, PolyMaterial.Ice, 9.2 * s, 5.4 * s, 17.8 * s, 6.0 * s, 3.2 * s));
            Terrain.Add(CutAndUvEngine.BuildWorldRect(6, PolyMaterial.Ice, 19.6 * s, 4.0 * s, 25.4 * s, 4.6 * s, 3.2 * s));

            EctoplasmWall.Add(CutAndUvEngine.BuildWorldRect(10, PolyMaterial.Ectoplasm, 7.0 * s, 1.5 * s, 8.6 * s, 8.8 * s, 2.6 * s, destructible: true));
            EctoplasmWall.Add(CutAndUvEngine.BuildWorldRect(14, PolyMaterial.Ectoplasm, 12.0 * s, 6.8 * s, 14.4 * s, 8.2 * s, 2.6 * s, destructible: true));
            // Grand belfry stained-glass arch pane
            GlassIntact = CutAndUvEngine.BuildWorldRect(11, PolyMaterial.Glass, 14.8 * s, 8.4 * s, 20.6 * s, 12.8 * s, 2.8 * s, destructible: true);

            var blobA = CutAndUvEngine.BuildRegularPolygon(12, PolyMaterial.Ectoplasm, new Vector2d(4.8 * s, 2.6 * s), 0.72 * s, 12, 2.2 * s, worldSpaceUv: true);
            var blobB = CutAndUvEngine.BuildRegularPolygon(13, PolyMaterial.Ectoplasm, new Vector2d(6.2 * s, 2.6 * s), 0.68 * s, 12, 2.2 * s, worldSpaceUv: true);
            Blobs.Add(new DeformEngine.SoftBlobBody(blobA, s));
            Blobs.Add(new DeformEngine.SoftBlobBody(blobB, s));

            BeamOrigin = new Vector2d(3.8 * s, 3.8 * s);
            BeamDir = new Vector2d(1.0, 0.0);
            ArenaMirrors.Add(BuildMirror(13.2 * s, 3.8 * s, new Vector2d(-0.70710678, 0.70710678), 1.25 * s));
            ArenaMirrors.Add(BuildMirror(13.2 * s, 10.6 * s, new Vector2d(0.60508, -0.79616), 1.25 * s));

            BossMesh = CutAndUvEngine.BuildSkinnedGrid(21, PolyMaterial.SkinFrostbell, 2.80 * s, 3.00 * s, 6, 6);
            BossX = 22.0 * s; BossY = 7.6 * s;
            LastEvent = "Act III · Frostbell — Sketch a Salt Seal around the prism bell!";
        }

        BossHp = MaxBossHp;
        BossPhase = 1;
        prevBossX = BossX;

        // Build Floater (2003) 2D Mean Value Coordinates cage around the boss rest mesh
        var restCage = CageDeformer2d.BuildBossCage(
            BossMesh.ComputeBounds().Width, BossMesh.ComputeBounds().Height, pad: 1.26);
        BossCage = new CageDeformer2d(restCage, BossMesh.RestPositions);
        MvcCanaryErr = BossCage.RunAffineCanary(new Vector2d(0.35 * s, -0.22 * s));

        // Hero Lighter (UV-skinned painted mesh with Tier A squash/stretch!)
        HeroMesh = CutAndUvEngine.BuildSkinnedGrid(20, PolyMaterial.SkinLighter, 1.55 * s, 2.35 * s, 6, 8);
        HeroX = 3.2 * s; HeroY = 1.5 * s + 1.175 * s; HeroVx = 0; HeroVy = 0;
        HeroFacing = 1; HeroOnGround = true; HeroHearts = 4; jumpsRemaining = 2;
        coyoteTimer = 0; jumpBufferTimer = 0; dashTimer = 0; dashCooldown = 0; pulseCooldown = 0;
        invulnTimer = 0; squashX = 1; squashY = 1;

        // Tier B wobbling golden lantern ring
        var ringMesh = CutAndUvEngine.BuildRegularPolygon(22, PolyMaterial.SolidGold, new Vector2d(BossX, BossY), 1.60 * s, 10, 1.0 * s, worldSpaceUv: true);
        LanternRing = new DeformEngine.SoftBlobBody(ringMesh, s);

        UpdateVisibilityLight();
        UpdateMistPolygon();
        UpdateMirrorBeam();
        ApplyCharacterDeforms();
    }

    private static (Vector2d A, Vector2d B, Vector2d Normal) BuildMirror(double cx, double cy, Vector2d normal, double halfLen)
    {
        var n = normal;
        n.Normalize();
        var t = new Vector2d(-n.y, n.x);
        var c = new Vector2d(cx, cy);
        return (c - t * halfLen, c + t * halfLen, n);
    }

    /// <summary>Demo convenience: carves clean openings through every pillar in the active Act to reveal the full laser bank shot.</summary>
    public void DemoClearAllBlockers()
    {
        double s = WorldScale;
        if (CurrentAct == PolyAct.Dustwick)
        {
            CarveAt(new Vector2d(9.6 * s, 3.6 * s), 1.45 * s);
        }
        else if (CurrentAct == PolyAct.Hushmire)
        {
            CarveAt(new Vector2d(8.2 * s, 3.8 * s), 1.45 * s);
            CarveAt(new Vector2d(12.6 * s, 6.25 * s), 1.45 * s);
        }
        else
        {
            CarveAt(new Vector2d(7.8 * s, 3.8 * s), 1.45 * s);
            CarveAt(new Vector2d(13.2 * s, 7.5 * s), 1.45 * s);
        }
        ShatterGlassAt(GlassIntact.ComputeBounds().Center);
    }

    public void CarveAt(Vector2d center, double radius)
    {
        if (EctoplasmWall.Count == 0) return;
        var pts = new Vector2d[12];
        for (int i = 0; i < 12; i++)
        {
            double a = (Math.PI * 2.0 * i) / 12.0;
            pts[i] = new Vector2d(center.x + Math.Cos(a) * radius, center.y + Math.Sin(a) * radius);
        }
        CarvePolygon(new Polygon2d(pts), center);
    }

    /// <summary>Freehand slash tool: carves a rounded capsule along segment A->B through ectoplasm and shatters glass on contact.</summary>
    public void DrawSlash(Vector2d a, Vector2d b, double radius)
    {
        double s = WorldScale;
        var dir = b - a;
        double len = dir.Length;
        if (len < 0.08 * s) { CarveAt(a, radius); }
        else
        {
            dir /= len;
            var n = new Vector2d(-dir.y, dir.x);
            var pts = new Vector2d[12];
            for (int i = 0; i <= 5; i++)
            {
                double ang = -Math.PI * 0.5 + (Math.PI * i) / 5.0;
                var off = (dir * Math.Cos(ang) + n * Math.Sin(ang)) * radius;
                pts[i] = b + off;
            }
            for (int i = 0; i <= 5; i++)
            {
                double ang = Math.PI * 0.5 + (Math.PI * i) / 5.0;
                var off = (dir * Math.Cos(ang) + n * Math.Sin(ang)) * radius;
                pts[6 + i] = a + off;
            }
            CarvePolygon(new Polygon2d(pts), (a + b) * 0.5);
        }

        if (!GlassShattered)
        {
            var gb = GlassIntact.ComputeBounds();
            var seg = new Segment2d(a, b);
            if (gb.Contains(a) || gb.Contains(b) || seg.DistanceSquared(gb.Center) <= Math.Pow(radius + gb.Width * 0.45, 2))
                ShatterGlassAt((a + b) * 0.5);
        }
    }

    private void CarvePolygon(Polygon2d cutterPoly, Vector2d sparkCenter)
    {
        if (EctoplasmWall.Count == 0) return;
        var res = CutAndUvEngine.CutPieces(EctoplasmWall, cutterPoly, WorldScale, nextId);
        nextId += Math.Max(4, res.Pieces.Count + 2);
        if (res.AreaRemoved > 1e-6 * WorldScale * WorldScale)
        {
            EctoplasmWall.Clear();
            EctoplasmWall.AddRange(res.Pieces);
            CutsPerformed++;
            LastCutRelErr = res.Oracle.RelativeAreaError;
            if (!res.Oracle.Ok) { AllCutsOk = false; FirstViolation ??= res.Oracle.Failure; }
            LastEvent = $"Carved! ΔA={res.Oracle.RelativeAreaError:E1}, light floods through!";
            ShakeIntensity = Math.Max(ShakeIntensity, 0.22);
            SpawnSparks(sparkCenter, 10, "teal");
            PendingSfx.Add(new PolySfxEvent("carve", Math.Min(1.0, res.AreaRemoved / (4.0 * WorldScale * WorldScale))));
            UpdateVisibilityLight();
            UpdateMistPolygon();
            UpdateMirrorBeam();
        }
    }

    /// <summary>Merges 2+ soft blobs via Clipper2.Union, or splits a single blob via Clipper2.Difference.</summary>
    public void ToggleBlobMergeSplit()
    {
        if (Blobs.Count >= 2)
        {
            var res = BlobMergeSplit.MergeBlobs(Blobs, WorldScale, nextId);
            nextId += Math.Max(4, res.Blobs.Count + 2);
            if (!res.Ok) { FirstViolation ??= res.Failure; return; }
            Blobs.Clear();
            Blobs.AddRange(res.Blobs);
            LastBlobOpDriftPct = res.AreaDriftPct;
            LastBlobOpCount = res.ComponentCount;
            LastEvent = $"Blobs fused (Union) → {Blobs.Count} mesh ({res.AreaDriftPct:F1}% overlap)";
            SpawnSparks(Blobs[0].Mesh.ComputeBounds().Center, 12, "teal");
            PendingSfx.Add(new PolySfxEvent("blob_merge"));
        }
        else if (Blobs.Count == 1)
        {
            var bounds = Blobs[0].Mesh.ComputeBounds();
            var res = BlobMergeSplit.SplitBlobVertical(Blobs[0], bounds.Center.x, 0.08 * WorldScale, WorldScale, nextId);
            nextId += Math.Max(4, res.Blobs.Count + 2);
            if (!res.Ok) { FirstViolation ??= res.Failure; return; }
            Blobs.Clear();
            Blobs.AddRange(res.Blobs);
            LastBlobOpDriftPct = res.AreaDriftPct;
            LastBlobOpCount = res.ComponentCount;
            LastEvent = $"Blob split (Diff) → {Blobs.Count} meshes, ΔA={res.AreaDriftPct:E1}%";
            SpawnSparks(bounds.Center, 12, "teal");
            PendingSfx.Add(new PolySfxEvent("blob_split"));
        }
    }

    /// <summary>Casts a glowing hexagonal Salt-Light Seal around the current boss via Arrangement2d + GraphCells2d.</summary>
    public void CastSaltSealAtBoss()
    {
        if (Victory) return;
        double s = WorldScale;
        var segs = SaltSealEngine.MakeHexLoop(new Vector2d(BossX, BossY), 2.1 * s, jitter: 0.0, seed: Tick + 1);
        ApplySealSegments(segs, 3, $"Salt Seal cast (#{SealsCast + 1}) via Arrangement2d!");
    }

    /// <summary>
    /// Feeds raw freehand mouse/touch polyline strokes directly into geometry3Sharp Arrangement2d + GraphCells2d!
    /// Any closed cell becomes a glowing golden CDT seal; enclosing the boss deals heavy damage (-4 HP).
    /// </summary>
    public int DrawSealFromStroke(IReadOnlyList<Vector2d> strokePts)
    {
        if (strokePts.Count < 3) return 0;
        double s = WorldScale;
        var segs = new List<(Vector2d A, Vector2d B)>(strokePts.Count);
        for (int i = 0; i < strokePts.Count - 1; i++)
            segs.Add((strokePts[i], strokePts[i + 1]));
        // Auto-close near-closed loops for friendly kid/iPad drawing feel
        if ((strokePts[0] - strokePts[strokePts.Count - 1]).Length <= 5.5 * s)
            segs.Add((strokePts[strokePts.Count - 1], strokePts[0]));

        var meshes = SaltSealEngine.BuildSealMeshes(
            segs, new AxisAlignedBox2d(0, 0, WorldWidth, WorldHeight),
            minArea: 0.45 * s * s, snapTol: 1e-3 * s, idSeed: nextId);
        nextId += Math.Max(2, meshes.Count + 1);
        LastSealCells = meshes.Count;
        if (meshes.Count == 0)
        {
            LastEvent = "Draw a closed loop to form a Salt Seal!";
            return 0;
        }

        bool hitBoss = false;
        var bossPt = new Vector2d(BossX, BossY);
        foreach (var m in meshes)
        {
            SealMeshes.Add(m);
            SealTimers.Add(1.35);
            var b = m.ComputeBounds();
            if (b.Contains(bossPt) || (b.Center - bossPt).Length <= 2.4 * s) hitBoss = true;
            SpawnSparks(b.Center, 14, "gold");
        }
        SealsCast++;
        if (hitBoss && !Victory)
        {
            DamageBoss(4, $"Freehand Salt Seal trapped {BossName}! -4 HP", hitstop: 0.08, shake: 0.48);
            PendingSfx.Add(new PolySfxEvent("seal_hit", meshes.Count));
        }
        else
        {
            LastEvent = $"Loop closed ({meshes.Count} cell{(meshes.Count == 1 ? "" : "s")}) — circle {BossName}!";
            PendingSfx.Add(new PolySfxEvent("seal_miss"));
        }
        return meshes.Count;
    }

    private void ApplySealSegments(IReadOnlyList<(Vector2d A, Vector2d B)> segs, int dmg, string prefix)
    {
        double s = WorldScale;
        var meshes = SaltSealEngine.BuildSealMeshes(
            segs, new AxisAlignedBox2d(0, 0, WorldWidth, WorldHeight),
            minArea: 0.5 * s * s, snapTol: 1e-4 * s, idSeed: nextId);
        nextId += Math.Max(2, meshes.Count + 1);
        LastSealCells = meshes.Count;
        foreach (var m in meshes)
        {
            SealMeshes.Add(m);
            SealTimers.Add(1.2);
            SpawnSparks(m.ComputeBounds().Center, 16, "gold");
        }
        SealsCast++;
        DamageBoss(dmg, $"{prefix} -{dmg} HP", hitstop: 0.06, shake: 0.36);
        PendingSfx.Add(new PolySfxEvent("seal_hit", meshes.Count));
    }

    public void ShatterGlassAt(Vector2d impact)
    {
        if (GlassShattered) return;
        double s = WorldScale;
        var b = GlassIntact.ComputeBounds();
        var (shards, _, relErr, valid, flipped) = CutAndUvEngine.ShatterPane(b.Min.x, b.Min.y, b.Max.x, b.Max.y, impact, 2.8 * s, s, nextId);
        nextId += shards.Count + 2;
        GlassShattered = true;
        ShatterRelErr = relErr;
        ShatterOk = valid && flipped == 0 && relErr <= 1e-9;
        if (!ShatterOk) FirstViolation ??= $"Shatter oracle fail: relErr={relErr:E2}, valid={valid}, flipped={flipped}";
        GlassShards.AddRange(shards);
        for (int i = 0; i < shards.Count; i++)
        {
            var sb = shards[i].ComputeBounds().Center;
            var d = sb - impact;
            double len = Math.Max(0.1 * s, d.Length);
            double spd = (2.2 + (i % 4) * 0.90) * s;
            ShardVels.Add(new Vector2d(d.x / len * spd, d.y / len * spd + 2.0 * s));
        }
        HitstopTimer = Math.Max(HitstopTimer, 0.05);
        ShakeIntensity = Math.Max(ShakeIntensity, 0.38);
        SpawnSparks(impact, 18, "ice");
        PendingSfx.Add(new PolySfxEvent("shatter", shards.Count));
        LastEvent = $"Shattered into {shards.Count} watertight CDT shards!";
        UpdateVisibilityLight();
    }

    private void DamageBoss(int amount, string message, double hitstop = 0.03, double shake = 0.20)
    {
        if (Victory) return;
        BossHp = Math.Max(0, BossHp - amount);
        bossHitFlash = 0.22;
        HitstopTimer = Math.Max(HitstopTimer, hitstop);
        ShakeIntensity = Math.Max(ShakeIntensity, shake);
        ComboCount++;
        ComboTimer = 3.0;
        SpawnSparks(new Vector2d(BossX, BossY), 10 + amount * 2, "gold");

        int half = MaxBossHp / 2;
        if (BossPhase == 1 && BossHp <= half && BossHp > 0)
        {
            BossPhase = 2;
            PendingSfx.Add(new PolySfxEvent("phase2"));
            LastEvent = $"{BossName} enters Phase 2!";
            // Act III signature: Phase 2 shatters the stained glass arch automatically in a bell shockwave!
            if (CurrentAct == PolyAct.Frostbell && !GlassShattered)
                ShatterGlassAt(GlassIntact.ComputeBounds().Center);
            return;
        }
        if (BossHp == 0)
        {
            Victory = true;
            ShakeIntensity = 0.55;
            PendingSfx.Add(new PolySfxEvent("victory"));
            SpawnSparks(new Vector2d(BossX, BossY), 32, "gold");
            LastEvent = $"{BossName} sealed & defeated!";
        }
        else
        {
            LastEvent = message;
        }
    }

    public void Step(PolyInput inp)
    {
        double s = WorldScale;
        Tick++;
        if (ShakeIntensity > 0) ShakeIntensity = Math.Max(0.0, ShakeIntensity - FixedDt * 1.45);
        StepSparks();
        if (Victory) return;

        if (HitstopTimer > 0)
        {
            HitstopTimer = Math.Max(0.0, HitstopTimer - FixedDt);
            return;
        }

        Time += FixedDt;
        if (coyoteTimer > 0) coyoteTimer -= FixedDt;
        if (jumpBufferTimer > 0) jumpBufferTimer -= FixedDt;
        if (dashCooldown > 0) dashCooldown -= FixedDt;
        if (pulseCooldown > 0) pulseCooldown -= FixedDt;
        if (invulnTimer > 0) invulnTimer -= FixedDt;
        if (bossHitFlash > 0) bossHitFlash -= FixedDt;
        if (ComboTimer > 0) { ComboTimer -= FixedDt; if (ComboTimer <= 0) ComboCount = 0; }
        if (inp.JumpPressed) jumpBufferTimer = 0.11;

        if (inp.CutPressed) CarveAt(new Vector2d(HeroX + HeroFacing * 1.4 * s, HeroY), 1.45 * s);
        if (inp.ShatterPressed) ShatterGlassAt(GlassIntact.ComputeBounds().Center);

        double mv = Math.Clamp(inp.MoveX, -1.0, 1.0);
        if (Math.Abs(mv) > 0.08) HeroFacing = mv > 0 ? 1 : -1;

        if (inp.PulsePressed && pulseCooldown <= 0)
        {
            pulseCooldown = 0.22;
            Bolts.Add((HeroX + HeroFacing * 0.85 * s, HeroY + 0.1 * s, HeroFacing * 19.0 * s, 0.0, 1.5, true));
            squashX = 1.18; squashY = 0.86;
            PendingSfx.Add(new PolySfxEvent("pulse"));
        }

        if (inp.DashPressed && dashCooldown <= 0)
        {
            dashTimer = 0.19; dashCooldown = 0.42;
            HeroVx = HeroFacing * 20.0 * s; HeroVy = 0;
            squashX = 1.35; squashY = 0.72;
            PendingSfx.Add(new PolySfxEvent("dash"));
            SpawnSparks(new Vector2d(HeroX, HeroY), 6, "gold");
            CarveAt(new Vector2d(HeroX + HeroFacing * 1.6 * s, HeroY), 1.35 * s);
        }

        if (dashTimer > 0) dashTimer -= FixedDt;
        else
        {
            double maxSpd = 9.6 * s;
            double accel = HeroOnGround ? 56.0 * s : 36.0 * s;
            HeroVx = Math.Abs(mv) > 0.05 ? MoveToward(HeroVx, mv * maxSpd, accel * FixedDt) : MoveToward(HeroVx, 0.0, 44.0 * s * FixedDt);
            if (jumpBufferTimer > 0 && (coyoteTimer > 0 || jumpsRemaining > 0))
            {
                bool isDouble = coyoteTimer <= 0 && !HeroOnGround;
                HeroVy = (isDouble ? 13.4 : 14.6) * s;
                HeroOnGround = false; coyoteTimer = 0; jumpBufferTimer = 0;
                jumpsRemaining = Math.Max(0, isDouble ? 0 : jumpsRemaining - 1);
                squashX = 0.76; squashY = 1.28;
                PendingSfx.Add(new PolySfxEvent("jump", isDouble ? 1.0 : 0.0));
                if (isDouble) SpawnSparks(new Vector2d(HeroX, HeroY - 0.9 * s), 7, "teal");
            }
            if (!inp.JumpHeld && HeroVy > 5.0 * s) HeroVy *= 0.82;
            HeroVy = Math.Max(-19.0 * s, HeroVy - (HeroVy < 0 ? 33.0 : 27.0) * s * FixedDt);
        }

        double halfW = 0.45 * s, halfH = 1.12 * s;
        double prevBot = HeroY - halfH;
        HeroX = Math.Clamp(HeroX + HeroVx * FixedDt, 0.8 * s + halfW, 27.2 * s - halfW);
        HeroY += HeroVy * FixedDt;
        bool wasGround = HeroOnGround;
        HeroOnGround = false;

        // Ground & ledge collision against actual polygon Terrain bounds
        for (int i = 0; i < Terrain.Count; i++)
        {
            var b = Terrain[i].ComputeBounds();
            if (HeroX + halfW <= b.Min.x || HeroX - halfW >= b.Max.x) continue;
            if (i == 0 && HeroY - halfH <= b.Max.y) { HeroY = b.Max.y + halfH; HeroVy = 0; HeroOnGround = true; }
            else if (i >= 3 && HeroVy <= 0 && prevBot >= b.Max.y - 0.35 * s && HeroY - halfH <= b.Max.y)
            { HeroY = b.Max.y + halfH; HeroVy = 0; HeroOnGround = true; }
        }
        if (HeroOnGround)
        {
            coyoteTimer = 0.11;
            jumpsRemaining = 2;
            if (!wasGround) { squashX = 1.24; squashY = 0.78; }
        }

        squashX += (1.0 - squashX) * 0.22;
        squashY += (1.0 - squashY) * 0.22;

        // Step Tier B soft blobs & gentle cohesive bounce
        for (int bi = 0; bi < Blobs.Count; bi++)
        {
            var blob = Blobs[bi];
            blob.Step(FixedDt, 1.5 * s, 0.9 * s, 27.1 * s, 18.0);
            if (Tick % 120 == 25)
            {
                double cx = blob.Mesh.ComputeBounds().Center.x;
                double targetX = Blobs.Count > 1 ? 6.25 * s : HeroX;
                blob.Impulse(new Vector2d((targetX > cx ? 1.0 : -1.0) * 0.03 * s, 0.09 * s));
            }
        }

        // Tick down active Salt-Light Seal lifetimes
        for (int si = SealTimers.Count - 1; si >= 0; si--)
        {
            SealTimers[si] -= FixedDt;
            if (SealTimers[si] <= 0.0)
            {
                SealTimers.RemoveAt(si);
                SealMeshes.RemoveAt(si);
            }
        }

        // Update Boss orbit + Phase 2 speedup + spectral orbs
        prevBossX = BossX;
        double spdMul = BossPhase == 2 ? 1.48 : 1.0;
        double baseBx = CurrentAct == PolyAct.Hushmire ? 21.4 : CurrentAct == PolyAct.Frostbell ? 22.0 : 21.6;
        double baseBy = CurrentAct == PolyAct.Hushmire ? 7.8 : CurrentAct == PolyAct.Frostbell ? 7.6 : 7.2;
        BossX = (baseBx + Math.Sin(Time * 1.1 * spdMul) * 2.5) * s;
        BossY = (baseBy + Math.Cos(Time * 1.6 * spdMul) * 1.4) * s;

        bossAttackTimer -= FixedDt;
        if (bossAttackTimer <= 0.0 && Time > 1.8)
        {
            bossAttackTimer = BossPhase == 2 ? 2.1 : 3.2;
            var toHero = new Vector2d(HeroX - BossX, HeroY - BossY);
            if (toHero.Length > 0.1 * s) toHero.Normalize();
            double orbSpd = (BossPhase == 2 ? 7.6 : 5.8) * s;
            Bolts.Add((BossX, BossY, toHero.x * orbSpd, toHero.y * orbSpd, 4.2, false));
            if (BossPhase == 2)
            {
                var up = new Vector2d(toHero.x * 0.94 - toHero.y * 0.34, toHero.x * 0.34 + toHero.y * 0.94);
                Bolts.Add((BossX, BossY, up.x * orbSpd, up.y * orbSpd, 4.2, false));
            }
        }

        StepLanternRing();
        UpdateVisibilityLight();
        // Rebuild carved Hushmire mist polygon smoothly every 4 ticks
        if (CurrentAct == PolyAct.Hushmire && Tick % 4 == 0)
            UpdateMistPolygon();
        UpdateMirrorBeam();

        // Continuous mirror-beam boss damage when unblocked and aimed onto the boss!
        if (LastBeam.HitBoss)
        {
            beamDamageTimer -= FixedDt;
            if (beamDamageTimer <= 0.0)
            {
                beamDamageTimer = 0.95;
                DamageBoss(1, $"Mirror Beam burns {BossName}! -1 HP", hitstop: 0.02, shake: 0.16);
                PendingSfx.Add(new PolySfxEvent("beam_hit"));
            }
        }
        else beamDamageTimer = Math.Min(0.65, beamDamageTimer + FixedDt * 0.5);

        StepBoltsAndOracles();
        StepShards();
        ApplyCharacterDeforms();
    }

    private void UpdateVisibilityLight()
    {
        double s = WorldScale;
        occluderCache.Clear();
        for (int i = 0; i < EctoplasmWall.Count; i++)
            VisibilityLight2d.CollectSegments(EctoplasmWall[i], occluderCache);
        if (!GlassShattered && GlassIntact != null)
            VisibilityLight2d.CollectSegments(GlassIntact, occluderCache);
        HeroLight = VisibilityLight2d.Compute(
            new Vector2d(HeroX + HeroFacing * 0.5 * s, HeroY + 0.15 * s),
            radius: (CurrentAct == PolyAct.Hushmire ? 9.5 : 8.5) * s,
            occluderCache,
            baseSamples: 40);
    }

    /// <summary>Act II signature: Hushmire's mist blanket literally carved open by Hero's lantern visibility polygon via Clipper2.Difference!</summary>
    private void UpdateMistPolygon()
    {
        MistMeshes.Clear();
        MistCoveragePct = 0.0;
        if (CurrentAct != PolyAct.Hushmire || HeroLight == null || HeroLight.Ring.Length < 3) return;
        double s = WorldScale;
        var mistOuter = new Polygon2d(new[]
        {
            new Vector2d(0.8 * s, 1.5 * s),
            new Vector2d(27.2 * s, 1.5 * s),
            new Vector2d(27.2 * s, 14.0 * s),
            new Vector2d(0.8 * s, 14.0 * s)
        });
        double totalMistArea = Math.Abs(mistOuter.SignedArea);
        var mistSubject = new GeneralPolygon2d(mistOuter);
        var lightHole = new GeneralPolygon2d(new Polygon2d(HeroLight.Ring));
        var box = mistOuter.Bounds;
        ClipperFrame.ForBounds(box, margin: 0.0, precisionBits: CutAndUvEngine.PrecisionBits, out ClipperFrame frame);
        var opts = new Clipper2Options { FillRule = FillRule.NonZero, PrecisionBits = CutAndUvEngine.PrecisionBits, Frame = frame };

        var diff = Clipper2Polygons.Difference(new[] { mistSubject }, new[] { lightHole }, opts);
        if (!diff.Ok) return;
        double remArea = 0.0;
        for (int i = 0; i < diff.Polygons.Count; i++)
        {
            var gp = diff.Polygons[i];
            if (Math.Abs(gp.Area) < 0.1 * s * s) continue;
            try
            {
                var mesh = CutAndUvEngine.TriangulateGeneralPolygon(
                    950 + i, PolyMaterial.Mist, gp, worldSpaceUv: true, tileSize: 4.0 * s,
                    destructible: false, hasRimGlow: false, prevMesh: null, cutterEdges: null, prevCutEdges: null);
                if (mesh.CountFlippedTriangles() == 0 && mesh.AllFinite())
                {
                    MistMeshes.Add(mesh);
                    remArea += Math.Abs(mesh.SignedArea());
                }
            }
            catch { }
        }
        MistCoveragePct = totalMistArea > 1e-9 ? Math.Round(remArea / totalMistArea * 100.0, 1) : 0.0;
    }

    private void UpdateMirrorBeam()
    {
        double s = WorldScale;
        LastBeam = MirrorBeamClipper.TraceMultiBounce(
            BeamOrigin, BeamDir, 28.0 * s, EctoplasmWall, ArenaMirrors,
            new Vector2d(BossX, BossY), 1.45 * s, s, maxBounces: 3);
    }

    private void StepLanternRing()
    {
        var c = LanternRing.Mesh.ComputeBounds().Center;
        double pullX = (BossX - c.x) * 0.08, pullY = (BossY - c.y) * 0.08;
        for (int i = 0; i < LanternRing.Mesh.Positions.Length; i++)
        {
            LanternRing.Mesh.Positions[i] = new Vector2d(LanternRing.Mesh.Positions[i].x + pullX, LanternRing.Mesh.Positions[i].y + pullY);
            LanternRing.PrevPos[i] = new Vector2d(LanternRing.PrevPos[i].x + pullX, LanternRing.PrevPos[i].y + pullY);
        }
        LanternRing.Step(FixedDt, 1.6 * WorldScale, 0.8 * WorldScale, 27.2 * WorldScale, 0.0, iterations: 4);
    }

    private void StepBoltsAndOracles()
    {
        double s = WorldScale;
        var glassBox = GlassIntact.ComputeBounds();
        for (int i = Bolts.Count - 1; i >= 0; i--)
        {
            var b = Bolts[i];
            b.Life -= FixedDt; b.X += b.Vx * FixedDt; b.Y += b.Vy * FixedDt;
            if (b.Life <= 0 || b.X < 0.8 * s || b.X > 27.2 * s || b.Y < 1.2 * s || b.Y > 14.0 * s) { Bolts.RemoveAt(i); continue; }
            var bBox = new AxisAlignedBox2d(b.X - 0.3 * s, b.Y - 0.3 * s, b.X + 0.3 * s, b.Y + 0.3 * s);

            // Broadphase vs brute force check on Terrain
            int bfHits = 0, bpHits = 0;
            for (int t = 0; t < Terrain.Count; t++)
            {
                var tb = Terrain[t].ComputeBounds();
                if (tb.Intersects(bBox)) bfHits++;
                if (tb.Max.x >= bBox.Min.x && tb.Min.x <= bBox.Max.x && tb.Max.y >= bBox.Min.y && tb.Min.y <= bBox.Max.y) bpHits++;
            }
            BroadphaseChecks++;
            if (bfHits != bpHits) { BroadphaseOk = false; FirstViolation ??= $"Broadphase mismatch at tick {Tick}"; }

            if (b.Player && !GlassShattered && glassBox.Intersects(bBox))
            { ShatterGlassAt(new Vector2d(b.X, b.Y)); Bolts.RemoveAt(i); continue; }
            if (b.Player && Math.Abs(b.X - BossX) < 1.45 * s && Math.Abs(b.Y - BossY) < 1.45 * s)
            {
                DamageBoss(1, $"Lantern Pulse hit {BossName}! -1 HP", hitstop: 0.025, shake: 0.14);
                PendingSfx.Add(new PolySfxEvent("pulse_hit"));
                Bolts.RemoveAt(i); continue;
            }
            if (!b.Player && invulnTimer <= 0 && Math.Abs(b.X - HeroX) < 0.72 * s && Math.Abs(b.Y - HeroY) < 1.05 * s)
            {
                invulnTimer = 1.0;
                HeroHearts = Math.Max(1, HeroHearts - 1);
                ShakeIntensity = Math.Max(ShakeIntensity, 0.32);
                SpawnSparks(new Vector2d(HeroX, HeroY), 10, "rose");
                PendingSfx.Add(new PolySfxEvent("hurt"));
                if (HeroHearts == 1) LastEvent = "Careful! Dodge the ghost orbs — hearts refill next Act!";
                Bolts.RemoveAt(i); continue;
            }
            Bolts[i] = b;
        }
    }

    private void StepShards()
    {
        double s = WorldScale;
        double floorY = 1.5 * s;
        for (int i = 0; i < GlassShards.Count; i++)
        {
            var sh = GlassShards[i];
            var v = ShardVels[i];
            v = new Vector2d(v.x * 0.992, v.y - 20.0 * s * FixedDt);
            double minY = double.PositiveInfinity;
            for (int k = 0; k < sh.Positions.Length; k++)
            {
                sh.Positions[k] += v * FixedDt;
                minY = Math.Min(minY, sh.Positions[k].y);
            }
            if (minY < floorY)
            {
                double lift = floorY - minY;
                for (int k = 0; k < sh.Positions.Length; k++) sh.Positions[k] = new Vector2d(sh.Positions[k].x, sh.Positions[k].y + lift);
                v = new Vector2d(v.x * 0.65, Math.Abs(v.y) * 0.25);
            }
            ShardVels[i] = v;
        }
    }

    private void SpawnSparks(Vector2d origin, int count, string kind)
    {
        double s = WorldScale;
        for (int i = 0; i < count; i++)
        {
            double ang = ((Tick * 37 + i * 97) % 360) * Math.PI / 180.0;
            double spd = (1.8 + ((i * 53 + Tick * 11) % 35) * 0.12) * s;
            Sparks.Add((origin.x, origin.y, Math.Cos(ang) * spd, Math.Sin(ang) * spd + 1.2 * s, 0.45 + (i % 4) * 0.12, kind));
        }
        if (Sparks.Count > 120) Sparks.RemoveRange(0, Sparks.Count - 120);
    }

    private void StepSparks()
    {
        double s = WorldScale;
        for (int i = Sparks.Count - 1; i >= 0; i--)
        {
            var sp = Sparks[i];
            sp.Life -= FixedDt;
            sp.X += sp.Vx * FixedDt;
            sp.Y += sp.Vy * FixedDt;
            sp.Vy -= 9.5 * s * FixedDt;
            if (sp.Life <= 0) Sparks.RemoveAt(i);
            else Sparks[i] = sp;
        }
    }

    private void ApplyCharacterDeforms()
    {
        double s = WorldScale;
        double shear = Math.Clamp(HeroVx / (19.0 * s), -0.25, 0.25) * 0.35;
        DeformEngine.ApplyTierA(HeroMesh, new Vector2d(HeroX, HeroY), squashX, squashY, shear);

        // Animate Boss using real Floater (2003) 2D Mean Value Coordinates cage!
        double bossVx = (BossX - prevBossX) / FixedDt;
        double lean = Math.Clamp(bossVx / (14.0 * s), -0.24, 0.24);
        double hitPop = bossHitFlash > 0 ? 1.15 : 1.0;
        double breathe = Math.Sin(Time * 3.4);
        double billow = Math.Sin(Time * 5.2);
        var cagePts = new Vector2d[BossCage.ControlCount];
        for (int i = 0; i < cagePts.Length; i++)
        {
            var r = BossCage.RestCage[i];
            double sx = (1.0 + breathe * 0.055) * hitPop;
            double sy = (1.0 - breathe * 0.048) * (bossHitFlash > 0 ? 0.89 : 1.0);
            double x = r.x * sx + r.y * lean * 0.65;
            double y = r.y * sy;
            // Billow lower hem control points (indices 0,1,2) like ghostly cloth trailing in wind!
            if (i <= 2)
            {
                x += Math.Sin(Time * 4.8 + i * 1.4) * 0.22 * s - lean * 0.9 * s;
                y += Math.Cos(Time * 4.1 + i * 1.1) * 0.14 * s;
            }
            // Gently sway side lantern arms (indices 3, 7)
            else if (i == 3 || i == 7)
            {
                y += billow * (i == 3 ? 0.18 : -0.18) * s;
            }
            cagePts[i] = new Vector2d(BossX + x, BossY + y);
        }
        // Apply MVC cage deform with automatic Tier-A fallback if a wild move ever attempted to flip a tri
        if (!BossCage.Apply(BossMesh, cagePts))
            DeformEngine.ApplyTierA(BossMesh, new Vector2d(BossX, BossY), 1.0 + breathe * 0.05, 1.0 - breathe * 0.04, lean * 0.2);
    }

    public OracleReport BuildOracleReport()
    {
        int flipped = 0;
        bool finite = true;
        void Inspect(PolyMesh2d m) { flipped += m.CountFlippedTriangles(); if (!m.AllFinite()) finite = false; }
        foreach (var m in Terrain) Inspect(m);
        foreach (var m in EctoplasmWall) Inspect(m);
        if (!GlassShattered) Inspect(GlassIntact);
        foreach (var m in GlassShards) Inspect(m);
        foreach (var b in Blobs) Inspect(b.Mesh);
        foreach (var sm in SealMeshes) Inspect(sm);
        foreach (var mm in MistMeshes) Inspect(mm);
        Inspect(LanternRing.Mesh);
        Inspect(BossMesh);
        Inspect(HeroMesh);
        double maxDrift = LanternRing.AreaDriftPct;
        foreach (var b in Blobs) maxDrift = Math.Max(maxDrift, b.AreaDriftPct);
        bool blobsOk = maxDrift <= 20.0;
        return new OracleReport(
            CutsPerformed, LastCutRelErr, AllCutsOk,
            GlassShattered, GlassShards.Count, ShatterRelErr, ShatterOk,
            flipped, Blobs.Count, Math.Round(maxDrift, 2), blobsOk,
            BroadphaseChecks, BroadphaseOk, finite,
            $"0x{ComputeCanonicalHash():X16}", FirstViolation,
            MvcCanaryErr,
            HeroLight?.Ring.Length ?? 0,
            HeroLight != null ? Math.Round(HeroLight.Area / (WorldScale * WorldScale), 2) : 0.0,
            MistCoveragePct,
            LastSealCells,
            LastBeam.BounceCount);
    }

    /// <summary>Packs all rendered triangles into [x, y, u, v, matId, cutFlag] for single-upload WebGL2 drawing.</summary>
    public float[] BuildPackedTriangles()
    {
        packedVerts.Clear();
        double invS = 1.0 / WorldScale;
        void Emit(PolyMesh2d m, bool invertU = false, float extraFlag = 0.0f)
        {
            float mat = (float)(int)m.Material;
            float cut = m.HasRimGlow ? 1.0f : extraFlag;
            double ts = m.TileSize;
            for (int i = 0; i < m.Triangles.Length; i++)
            {
                var t = m.Triangles[i];
                for (int c = 0; c < 3; c++)
                {
                    int vi = c == 0 ? t.a : c == 1 ? t.b : t.c;
                    var p = m.Positions[vi];
                    double u = m.WorldSpaceUv ? p.x / ts : (invertU ? 1.0 - m.RestUvs[vi].x : m.RestUvs[vi].x);
                    double v = m.WorldSpaceUv ? p.y / ts : m.RestUvs[vi].y;
                    packedVerts.Add((float)(p.x * invS));
                    packedVerts.Add((float)(p.y * invS));
                    packedVerts.Add((float)u);
                    packedVerts.Add((float)v);
                    packedVerts.Add(mat);
                    packedVerts.Add(cut);
                }
            }
        }
        foreach (var m in Terrain) Emit(m);
        foreach (var m in EctoplasmWall) Emit(m);
        if (!GlassShattered) Emit(GlassIntact);
        foreach (var m in GlassShards) Emit(m);
        foreach (var b in Blobs) Emit(b.Mesh);
        foreach (var mm in MistMeshes) Emit(mm);
        foreach (var sm in SealMeshes) Emit(sm);
        Emit(LanternRing.Mesh);
        Emit(BossMesh, invertU: HeroX < BossX, extraFlag: bossHitFlash > 0 ? 1.0f : 0.0f);
        Emit(HeroMesh, invertU: HeroFacing < 0);
        return packedVerts.ToArray();
    }

    /// <summary>Packs boundary &amp; cut-rim edges into [ax, ay, bx, by, flag] (0=dark, 1=cut rim, 2=gold magic).</summary>
    public float[] BuildPackedEdges()
    {
        packedEdges.Clear();
        double invS = 1.0 / WorldScale;
        void EmitEdges(PolyMesh2d m, float forceFlag = -1.0f)
        {
            for (int i = 0; i < m.BoundaryEdges.Length; i++)
            {
                var e = m.BoundaryEdges[i];
                var a = m.Positions[e.A]; var b = m.Positions[e.B];
                packedEdges.Add((float)(a.x * invS)); packedEdges.Add((float)(a.y * invS));
                packedEdges.Add((float)(b.x * invS)); packedEdges.Add((float)(b.y * invS));
                packedEdges.Add(forceFlag >= 0.0f ? forceFlag : (e.IsCutEdge ? 1.0f : 0.0f));
            }
        }
        foreach (var m in Terrain) EmitEdges(m);
        foreach (var m in EctoplasmWall) EmitEdges(m);
        if (!GlassShattered) EmitEdges(GlassIntact);
        foreach (var m in GlassShards) EmitEdges(m);
        foreach (var b in Blobs) EmitEdges(b.Mesh);
        foreach (var sm in SealMeshes) EmitEdges(sm, 2.0f);
        EmitEdges(LanternRing.Mesh, 2.0f);
        return packedEdges.ToArray();
    }

    public ulong ComputeCanonicalHash()
    {
        double invS = 1.0 / WorldScale;
        ulong h = 14695981039346656037UL;
        void Mix(double v) { long q = (long)Math.Round(v * 1024.0); h ^= (ulong)q; h *= 1099511628211UL; }
        Mix((int)CurrentAct);
        Mix(Tick); Mix(HeroX * invS); Mix(HeroY * invS); Mix(HeroVx * invS); Mix(HeroVy * invS);
        Mix(BossX * invS); Mix(BossY * invS); Mix(BossHp);
        Mix(CutsPerformed); Mix(GlassShards.Count);
        Mix(Blobs.Count); Mix(SealsCast); Mix(LastBeam.BlockedByEctoplasm ? 1 : 0);
        return h;
    }

    private static double MoveToward(double cur, double target, double maxDelta) =>
        Math.Abs(target - cur) <= maxDelta ? target : cur + Math.Sign(target - cur) * maxDelta;
}
