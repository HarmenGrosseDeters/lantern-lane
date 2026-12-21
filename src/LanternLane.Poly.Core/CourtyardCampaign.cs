using g3;

namespace LanternLane.Poly.Core;

public enum CourtyardRoomId
{
    Gatehouse = 0,     // 1.1: Movement, jump, double-jump, lantern shards
    CarvedCloister = 1,// 1.2: Carve anchored ectoplasm curtain to flood light & pass
    MirrorTerrace = 2, // 1.3: Rotate antique brass mirror to burn Door Rune Lock
    BouncyCellar = 3,  // 1.4: Split/merge Ecto-Spring blob bounce pads to reach high rune
    DustwickDuel = 4   // 1.5: Boss exam — Carve -> Mirror Shield Break -> Freehand Salt Seal
}

public readonly record struct CourtyardInput(
    double MoveX,
    bool JumpHeld,
    bool JumpPressed,
    bool DashPressed,
    bool PulsePressed,
    bool RotateMirrorPressed = false,
    bool RotateMirrorReverse = false,
    bool SplitMergeBlobPressed = false,
    bool SealPressed = false);

public sealed record CourtyardPlatform(double MinX, double MinY, double MaxX, double MaxY, bool Grounded = false);
public sealed record CourtyardCollectible(int Id, double X, double Y, bool Collected);
public sealed record CourtyardRuneLock(double X, double Y, double Radius, double Charge, bool Unlocked);

public sealed class CourtyardMirror
{
    public Vector2d Center { get; init; }
    public double HalfLen { get; init; } = 1.25;
    public double AngleRad { get; set; }
    public bool Hanging { get; init; }
    public bool Rotatable { get; init; } = true;

    public (Vector2d A, Vector2d B, Vector2d Normal) ToSegment()
    {
        var n = new Vector2d(Math.Cos(AngleRad), Math.Sin(AngleRad));
        var t = new Vector2d(-n.y, n.x);
        return (Center - t * HalfLen, Center + t * HalfLen, n);
    }
}

public sealed record CourtyardShard(double X, double Y, double Vx, double Vy, double Angle, double AngVel, double Size, double Alpha, int Sides);

/// <summary>
/// Headless, deterministic 5-room flagship campaign core for Lantern Lane: Moonlit Courtyard (Phase 1).
/// Teaches 4 deeply interlocking verbs progressively:
///   1.1 Gatehouse       -> Run, Jump, Double-Jump, Lantern Shards
///   1.2 Carved Cloister -> Slash/Dash Ectoplasm Curtain (Clipper2) to flood light &amp; open gate
///   1.3 Mirror Terrace  -> Rotate Antique Brass Mirror to bounce sconce beam onto Door Rune Lock
///   1.4 Bouncy Cellar   -> Ecto-Spring Bounce Blob (Union/Difference) to reach high mirror &amp; shard
///   1.5 Dustwick Duel   -> Telegraph -> Carve -> Mirror Shield Break -> Stunned -> Draw Salt Seal!
/// </summary>
public sealed class CourtyardCampaign
{
    public const double FixedDt = 1.0 / 60.0;
    public const double Width = 28.0;
    public const double Height = 14.0;
    public const double FloorY = 1.6;

    public CourtyardRoomId Room { get; private set; } = CourtyardRoomId.Gatehouse;
    public string RoomTitle => Room switch
    {
        CourtyardRoomId.Gatehouse => "1.1 · Gatehouse",
        CourtyardRoomId.CarvedCloister => "1.2 · Carved Cloister",
        CourtyardRoomId.MirrorTerrace => "1.3 · Mirror Terrace",
        CourtyardRoomId.BouncyCellar => "1.4 · Bouncy Cellar",
        _ => "1.5 · Dustwick Duel"
    };
    public string RoomHint => Room switch
    {
        CourtyardRoomId.Gatehouse => "Walk right · [Space×2] Double-jump · Collect Lantern Shards",
        CourtyardRoomId.CarvedCloister => "Dash [Shift] or Right-Drag to carve the ectoplasm curtain!",
        CourtyardRoomId.MirrorTerrace => "Stand near the mirror & press [E] to tilt the beam onto the Rune!",
        CourtyardRoomId.BouncyCellar => "Bounce on the Ecto-Spring! Press [V] to Split/Merge springs.",
        _ => BossStunned ? "STUNNED! Circle Dustwick (Left-Drag) or [Q] for a Salt Seal!"
           : BossShielded ? "Carve curtain & aim mirror [E] to shatter Dustwick's Shield!"
           : "Dodge the wisps — fire Lantern Pulses [F] or aim the beam!"
    };

    public double Time { get; private set; }
    public int Tick { get; private set; }
    public double TotalShards { get; private set; }
    public int TotalCollected => collectedIds.Count;
    public int SealsCast { get; private set; }
    public bool CampaignVictory { get; private set; }
    public bool RoomExitOpen { get; private set; } = true;
    public bool JustTransitioned { get; set; }
    public double HitstopTimer { get; private set; }
    public double Shake { get; private set; }

    // Hero physics & animation state
    public double HeroX { get; set; }
    public double HeroY { get; set; }
    public double HeroVx { get; private set; }
    public double HeroVy { get; private set; }
    public int HeroFacing { get; private set; } = 1;
    public bool HeroOnGround { get; private set; }
    public bool HeroJustLanded { get; private set; }
    public bool HeroJustBounced { get; private set; }
    public bool HeroSlashing { get; private set; }
    public double SquashX { get; private set; } = 1.0;
    public double SquashY { get; private set; } = 1.0;
    public int HeroHearts { get; private set; } = 4;
    public double InvulnTimer { get; private set; }
    private int jumpsLeft = 2;
    private double coyoteTimer;
    private double jumpBufferTimer;
    private double dashTimer;
    private double dashCooldown;
    private double pulseCooldown;
    private double slashAnimTimer;
    private double spawnX = 2.6, spawnY = FloorY + 1.05;

    // Room geometry & props
    public List<CourtyardPlatform> Platforms { get; } = new();
    public List<PolyMesh2d> Curtains { get; } = new();
    public Vector2d? CurtainAnchorTop { get; private set; }
    public Vector2d? CurtainAnchorBot { get; private set; }
    public Vector2d? SconcePos { get; private set; }
    public Vector2d SconceDir { get; private set; } = new(1, 0);
    public List<CourtyardMirror> Mirrors { get; } = new();
    public ClippedBeamResult LastBeam { get; private set; } = new(new List<PolyLine2d>(), false, false, false, 0);
    public bool BeamStoppedByWall { get; private set; }
    public Vector2d? BeamEndPoint { get; private set; }
    public CourtyardRuneLock? RuneLock { get; private set; }
    public bool RuneHitThisTick { get; private set; }
    public List<DeformEngine.SoftBlobBody> SpringBlobs { get; } = new();
    public List<CourtyardCollectible> Shards { get; } = new();
    public double ExitGateX { get; private set; } = 25.4;
    public double ExitGateY { get; private set; } = FloorY;
    public VisibilityFanResult HeroLight { get; private set; } = null!;

    // Contained Gothic stained-glass window (shatters delicately inside its arch on boss victory!)
    public Rect2d? WindowRect { get; private set; }
    public bool WindowShattered { get; private set; }
    public List<CourtyardShard> GlassParticles { get; } = new();

    // Boss Dustwick (Room 1.5)
    public bool BossActive => Room == CourtyardRoomId.DustwickDuel && !CampaignVictory;
    public double BossX { get; private set; } = 21.8;
    public double BossY { get; private set; } = 6.8;
    public int BossHp { get; private set; } = 12;
    public int BossMaxHp => 12;
    public bool BossShielded { get; private set; } = true;
    public bool BossStunned { get; private set; }
    public double BossStunTimer { get; private set; }
    public double BossTelegraphTimer { get; private set; }
    public double BossHitFlash { get; private set; }
    private double bossAttackTimer = 2.4;
    private double bossBeamBurnTimer = 0.7;

    // Projectiles, Salt Seals, Dust & SFX
    public List<(double X, double Y, double Vx, double Vy, double Life, bool Player)> Bolts { get; } = new();
    public List<(Vector2d Center, double Radius, double Life)> SealRings { get; } = new();
    public List<PolyMesh2d> SealMeshes { get; } = new();
    public List<(double X, double Y, double Vx, double Vy, double Life, string Kind)> Dust { get; } = new();
    public List<PolySfxEvent> PendingSfx { get; } = new();
    public List<(double X, double Y, double Radius, double Life)> DripParticles { get; } = new();

    // Engineering stats ([F3])
    public int CutsPerformed { get; private set; }
    public double LastCutRelErr { get; private set; }
    public int TotalFlippedTris { get; private set; }

    private int nextMeshId = 200;
    private readonly HashSet<int> collectedIds = new();
    private readonly List<(Vector2d A, Vector2d B)> occluders = new(128);

    public CourtyardCampaign(CourtyardRoomId startRoom = CourtyardRoomId.Gatehouse)
    {
        LoadRoom(startRoom);
    }

    public readonly record struct Rect2d(double MinX, double MinY, double MaxX, double MaxY)
    {
        public double CenterX => (MinX + MaxX) * 0.5;
        public double CenterY => (MinY + MaxY) * 0.5;
        public double Width => MaxX - MinX;
        public double Height => MaxY - MinY;
    }

    public void RestartCampaign()
    {
        collectedIds.Clear();
        SealsCast = 0;
        TotalShards = 0;
        CampaignVictory = false;
        LoadRoom(CourtyardRoomId.Gatehouse);
    }

    public void LoadRoom(CourtyardRoomId id)
    {
        Room = id;
        Platforms.Clear(); Curtains.Clear(); Mirrors.Clear(); SpringBlobs.Clear();
        Shards.Clear(); Bolts.Clear(); SealRings.Clear(); SealMeshes.Clear();
        GlassParticles.Clear(); Dust.Clear(); DripParticles.Clear();
        CurtainAnchorTop = CurtainAnchorBot = SconcePos = null;
        RuneLock = null; WindowRect = null; WindowShattered = false;
        LastBeam = new ClippedBeamResult(new List<PolyLine2d>(), false, false, false, 0);
        BeamEndPoint = null; BeamStoppedByWall = false;
        BossShielded = true; BossStunned = false; BossStunTimer = 0; BossTelegraphTimer = 0;
        BossHitFlash = 0; bossAttackTimer = 2.4; bossBeamBurnTimer = 0.7;
        HeroHearts = 4; InvulnTimer = 0; HitstopTimer = 0; Shake = 0;
        CutsPerformed = 0; LastCutRelErr = 0;

        // Ground floor across every room
        Platforms.Add(new CourtyardPlatform(0, 0, Width, FloorY, Grounded: true));

        switch (id)
        {
            case CourtyardRoomId.Gatehouse:
                Platforms.Add(new CourtyardPlatform(6.4, 3.3, 11.4, 3.9));
                Platforms.Add(new CourtyardPlatform(13.8, 5.2, 18.8, 5.8));
                Platforms.Add(new CourtyardPlatform(20.6, 3.4, 24.4, 4.0));
                WindowRect = new Rect2d(14.5, 5.8, 18.1, 11.8);
                Shards.Add(new CourtyardCollectible(101, 8.9, 4.7, collectedIds.Contains(101)));
                Shards.Add(new CourtyardCollectible(102, 16.3, 6.7, collectedIds.Contains(102)));
                Shards.Add(new CourtyardCollectible(103, 22.5, 4.9, collectedIds.Contains(103)));
                ExitGateX = 25.6; ExitGateY = FloorY;
                RoomExitOpen = true;
                spawnX = 2.4; spawnY = FloorY + 1.05;
                break;

            case CourtyardRoomId.CarvedCloister:
                Platforms.Add(new CourtyardPlatform(4.8, 3.8, 9.2, 4.4));
                Platforms.Add(new CourtyardPlatform(16.6, 3.8, 21.8, 4.4));
                WindowRect = new Rect2d(17.6, 4.4, 20.8, 10.6);
                // Floor-to-arch ectoplasm curtain sealed inside iron brackets!
                Curtains.Add(CutAndUvEngine.BuildWorldRect(nextMeshId++, PolyMaterial.Ectoplasm, 11.8, FloorY, 13.7, 9.8, 2.5, destructible: true));
                CurtainAnchorBot = new Vector2d(12.75, FloorY);
                CurtainAnchorTop = new Vector2d(12.75, 9.8);
                SconcePos = new Vector2d(3.6, 4.1);
                SconceDir = new Vector2d(1, 0);
                Shards.Add(new CourtyardCollectible(201, 7.0, 5.3, collectedIds.Contains(201)));
                Shards.Add(new CourtyardCollectible(202, 19.2, 5.3, collectedIds.Contains(202)));
                ExitGateX = 25.6; ExitGateY = FloorY;
                RoomExitOpen = false; // Opens once curtain is carved!
                spawnX = 2.4; spawnY = FloorY + 1.05;
                break;

            case CourtyardRoomId.MirrorTerrace:
                Platforms.Add(new CourtyardPlatform(4.2, 3.8, 8.6, 4.4));
                Platforms.Add(new CourtyardPlatform(19.0, 4.6, 24.0, 5.2));
                SconcePos = new Vector2d(4.0, 3.5);
                SconceDir = new Vector2d(1, 0);
                // Starts tilted low so pressing [E] smoothly lifts the beam onto the high Door Rune Lock!
                Mirrors.Add(new CourtyardMirror { Center = new Vector2d(13.8, 3.5), AngleRad = 1.62, Hanging = false, Rotatable = true });
                RuneLock = new CourtyardRuneLock(20.8, 8.9, 1.35, 0.0, Unlocked: false);
                Shards.Add(new CourtyardCollectible(301, 6.4, 5.3, collectedIds.Contains(301)));
                Shards.Add(new CourtyardCollectible(302, 21.5, 6.1, collectedIds.Contains(302)));
                ExitGateX = 25.6; ExitGateY = FloorY;
                RoomExitOpen = false;
                spawnX = 2.2; spawnY = FloorY + 1.05;
                break;

            case CourtyardRoomId.BouncyCellar:
                Platforms.Add(new CourtyardPlatform(11.2, 5.8, 16.4, 6.4));
                Platforms.Add(new CourtyardPlatform(19.8, 4.2, 24.6, 4.8));
                // Real gameplay Ecto-Spring blob! Launches Hero onto high ledges; [V] splits into 2 stepping pads!
                var sb = CutAndUvEngine.BuildRegularPolygon(nextMeshId++, PolyMaterial.Ectoplasm, new Vector2d(7.8, 2.75), 1.02, 12, 2.2, worldSpaceUv: true);
                SpringBlobs.Add(new DeformEngine.SoftBlobBody(sb, 1.0));
                WindowRect = new Rect2d(12.2, 6.4, 15.4, 12.2);
                Shards.Add(new CourtyardCollectible(401, 13.8, 7.3, collectedIds.Contains(401)));
                Shards.Add(new CourtyardCollectible(402, 17.8, 9.2, collectedIds.Contains(402)));
                Shards.Add(new CourtyardCollectible(403, 22.2, 5.7, collectedIds.Contains(403)));
                ExitGateX = 25.6; ExitGateY = FloorY;
                RoomExitOpen = true;
                spawnX = 2.4; spawnY = FloorY + 1.05;
                break;

            case CourtyardRoomId.DustwickDuel:
                Platforms.Add(new CourtyardPlatform(2.0, 4.0, 6.2, 4.6));
                Platforms.Add(new CourtyardPlatform(11.8, 5.4, 16.4, 6.0));
                Platforms.Add(new CourtyardPlatform(19.8, 3.9, 24.6, 4.5));
                WindowRect = new Rect2d(12.5, 6.0, 15.7, 12.1);
                Curtains.Add(CutAndUvEngine.BuildWorldRect(nextMeshId++, PolyMaterial.Ectoplasm, 8.2, FloorY, 9.9, 9.4, 2.5, destructible: true));
                CurtainAnchorBot = new Vector2d(9.05, FloorY);
                CurtainAnchorTop = new Vector2d(9.05, 9.4);
                SconcePos = new Vector2d(4.4, 3.5);
                SconceDir = new Vector2d(1, 0);
                // Starts tilted low; rotating [E] aims straight up at Dustwick once curtain is carved!
                Mirrors.Add(new CourtyardMirror { Center = new Vector2d(15.6, 3.5), AngleRad = 1.58, Hanging = false, Rotatable = true });
                var bossBlob = CutAndUvEngine.BuildRegularPolygon(nextMeshId++, PolyMaterial.Ectoplasm, new Vector2d(6.2, 2.55), 0.78, 12, 2.2, worldSpaceUv: true);
                SpringBlobs.Add(new DeformEngine.SoftBlobBody(bossBlob, 1.0));
                BossX = 21.8; BossY = 7.4; BossHp = BossMaxHp;
                BossShielded = true; BossStunned = false;
                ExitGateX = 26.2; ExitGateY = FloorY;
                RoomExitOpen = false;
                spawnX = 2.6; spawnY = FloorY + 1.05;
                break;
        }

        HeroX = spawnX; HeroY = spawnY; HeroVx = 0; HeroVy = 0; HeroFacing = 1;
        HeroOnGround = true; jumpsLeft = 2; SquashX = SquashY = 1.0;
        UpdateVisibilityLight();
        UpdateBeam();
    }

    public void CarveAt(Vector2d center, double radius = 1.45)
    {
        if (Curtains.Count == 0) return;
        var pts = new Vector2d[12];
        for (int i = 0; i < 12; i++)
        {
            double a = (Math.PI * 2.0 * i) / 12.0;
            pts[i] = new Vector2d(center.x + Math.Cos(a) * radius, center.y + Math.Sin(a) * radius);
        }
        var res = CutAndUvEngine.CutPieces(Curtains, new Polygon2d(pts), 1.0, nextMeshId);
        nextMeshId += Math.Max(4, res.Pieces.Count + 2);
        if (res.AreaRemoved > 1e-4)
        {
            Curtains.Clear();
            Curtains.AddRange(res.Pieces);
            CutsPerformed++;
            LastCutRelErr = res.Oracle.RelativeAreaError;
            Shake = Math.Max(Shake, 0.24);
            SpawnDust(center, 10, "teal");
            PendingSfx.Add(new PolySfxEvent("carve"));
            if (Room == CourtyardRoomId.CarvedCloister)
                RoomExitOpen = true;
            UpdateVisibilityLight();
            UpdateBeam();
        }
    }

    public void SlashSegment(Vector2d a, Vector2d b, double radius = 1.05)
    {
        HeroSlashing = true;
        slashAnimTimer = 0.22;
        var mid = (a + b) * 0.5;
        CarveAt(mid, radius);
    }

    public void ToggleSpringBlobs()
    {
        if (SpringBlobs.Count == 1)
        {
            var bounds = SpringBlobs[0].Mesh.ComputeBounds();
            var res = BlobMergeSplit.SplitBlobVertical(SpringBlobs[0], bounds.Center.x, 0.14, 1.0, nextMeshId);
            nextMeshId += 6;
            if (res.Ok && res.Blobs.Count >= 2)
            {
                // Push the 2 split pads apart and re-seed as plump 12-gon jelly stepping cushions
                // while preserving Clipper2.Difference area & component validity.
                ShiftBlob(res.Blobs[0], -1.85);
                ShiftBlob(res.Blobs[1], +2.15);
                var plumpPads = new List<DeformEngine.SoftBlobBody>(2);
                foreach (var b in res.Blobs.Take(2))
                {
                    var c = b.Mesh.ComputeBounds().Center;
                    double padR = 0.76;
                    var padMesh = CutAndUvEngine.BuildRegularPolygon(
                        nextMeshId++, PolyMaterial.Ectoplasm,
                        new Vector2d(c.x, FloorY + padR + 0.04),
                        padR, 12, 2.2, worldSpaceUv: true);
                    plumpPads.Add(new DeformEngine.SoftBlobBody(padMesh, 1.0));
                }
                SpringBlobs.Clear();
                SpringBlobs.AddRange(plumpPads);
                SpawnDust(bounds.Center, 12, "teal");
                PendingSfx.Add(new PolySfxEvent("blob_split"));
            }
        }
        else if (SpringBlobs.Count >= 2)
        {
            double midX = SpringBlobs.Average(b => b.Mesh.ComputeBounds().Center.x);
            double midY = SpringBlobs.Average(b => b.Mesh.ComputeBounds().Center.y);
            for (int i = 0; i < SpringBlobs.Count; i++)
            {
                var cb = SpringBlobs[i].Mesh.ComputeBounds();
                double targetX = midX + (i == 0 ? -0.25 : 0.25);
                ShiftBlob(SpringBlobs[i], targetX - cb.Center.x);
                double dy = midY - cb.Center.y;
                if (Math.Abs(dy) > 1e-4)
                {
                    for (int v = 0; v < SpringBlobs[i].Mesh.Positions.Length; v++)
                    {
                        var p = SpringBlobs[i].Mesh.Positions[v];
                        SpringBlobs[i].Mesh.Positions[v] = new Vector2d(p.x, p.y + dy);
                        SpringBlobs[i].PrevPos[v] = SpringBlobs[i].Mesh.Positions[v];
                    }
                }
            }
            var res = BlobMergeSplit.MergeBlobs(SpringBlobs, 1.0, nextMeshId);
            nextMeshId += 6;
            if (res.Ok && res.Blobs.Count >= 1)
            {
                SpringBlobs.Clear();
                SpringBlobs.AddRange(res.Blobs);
                SpawnDust(SpringBlobs[0].Mesh.ComputeBounds().Center, 12, "teal");
                PendingSfx.Add(new PolySfxEvent("blob_merge"));
            }
        }
    }

    private static void ShiftBlob(DeformEngine.SoftBlobBody b, double dx)
    {
        for (int i = 0; i < b.Mesh.Positions.Length; i++)
        {
            b.Mesh.Positions[i] = new Vector2d(Math.Clamp(b.Mesh.Positions[i].x + dx, 1.6, Width - 1.6), b.Mesh.Positions[i].y);
            b.PrevPos[i] = b.Mesh.Positions[i];
        }
    }

    public void RotateNearestMirror(double deltaRad)
    {
        CourtyardMirror? best = null;
        double bestDist = double.PositiveInfinity;
        foreach (var m in Mirrors)
        {
            if (!m.Rotatable) continue;
            double d = Math.Abs(m.Center.x - HeroX);
            if (d < bestDist) { bestDist = d; best = m; }
        }
        if (best != null && bestDist < 8.5)
        {
            best.AngleRad = Math.Clamp(best.AngleRad + deltaRad, 1.35, 2.85);
            PendingSfx.Add(new PolySfxEvent("door"));
            UpdateBeam();
        }
    }

    /// <summary>Feeds a hand-drawn chalk loop straight into geometry3Sharp Arrangement2d + GraphCells2d!</summary>
    public int DrawSealStroke(IReadOnlyList<Vector2d> pts)
    {
        if (pts.Count < 3) return 0;
        var segs = new List<(Vector2d, Vector2d)>();
        for (int i = 0; i < pts.Count - 1; i++) segs.Add((pts[i], pts[i + 1]));
        if ((pts[0] - pts[^1]).Length <= 5.5) segs.Add((pts[^1], pts[0]));

        var meshes = SaltSealEngine.BuildSealMeshes(segs, new AxisAlignedBox2d(0, 0, Width, Height), 0.45, 1e-3, nextMeshId);
        nextMeshId += Math.Max(2, meshes.Count + 1);
        if (meshes.Count == 0) return 0;

        bool hitBoss = false;
        var bPt = new Vector2d(BossX, BossY);
        foreach (var m in meshes)
        {
            SealMeshes.Add(m);
            var b = m.ComputeBounds();
            SealRings.Add((b.Center, Math.Max(1.4, Math.Max(b.Width, b.Height) * 0.52), 1.3));
            SpawnDust(b.Center, 12, "gold");
            if (BossActive && (b.Contains(bPt) || (b.Center - bPt).Length <= 2.6)) hitBoss = true;
        }
        SealsCast++;
        if (hitBoss)
        {
            int dmg = BossStunned ? 4 : (BossShielded ? 1 : 3);
            DamageBoss(dmg, hitstop: 0.08, shake: 0.48);
            PendingSfx.Add(new PolySfxEvent("seal_hit"));
        }
        else PendingSfx.Add(new PolySfxEvent("pulse"));
        return meshes.Count;
    }

    public void CastQuickSealAtBoss()
    {
        if (!BossActive) return;
        var segs = SaltSealEngine.MakeHexLoop(new Vector2d(BossX, BossY), 2.15, 0.0, Tick + 1);
        var pts = segs.Select(s => s.A).ToList();
        DrawSealStroke(pts);
    }

    public void ShatterWindow()
    {
        if (WindowShattered || WindowRect == null) return;
        var w = WindowRect.Value;
        WindowShattered = true;
        for (int i = 0; i < 16; i++)
        {
            double fx = w.MinX + 0.35 + ((i * 0.71) % Math.Max(0.4, w.Width - 0.7));
            double fy = w.MinY + 0.5 + ((i * 1.13) % Math.Max(0.5, w.Height - 1.4));
            double vx = ((i % 2 == 0) ? 1 : -1) * (0.8 + (i % 4) * 0.45);
            double vy = 1.4 + (i % 3) * 0.9;
            GlassParticles.Add(new CourtyardShard(fx, fy, vx, vy, i * 0.6, (i % 2 == 0 ? 1 : -1) * 3.5, 0.22 + (i % 3) * 0.09, 0.85, 3 + (i % 2)));
        }
        PendingSfx.Add(new PolySfxEvent("shatter"));
        Shake = Math.Max(Shake, 0.34);
    }

    public void Step(CourtyardInput inp)
    {
        Tick++;
        if (Shake > 0) Shake = Math.Max(0, Shake - FixedDt * 1.6);
        StepParticles();
        if (HitstopTimer > 0) { HitstopTimer = Math.Max(0, HitstopTimer - FixedDt); return; }

        Time += FixedDt;
        HeroJustLanded = false;
        HeroJustBounced = false;
        RuneHitThisTick = false;

        if (coyoteTimer > 0) coyoteTimer -= FixedDt;
        if (jumpBufferTimer > 0) jumpBufferTimer -= FixedDt;
        if (dashCooldown > 0) dashCooldown -= FixedDt;
        if (pulseCooldown > 0) pulseCooldown -= FixedDt;
        if (InvulnTimer > 0) InvulnTimer -= FixedDt;
        if (BossHitFlash > 0) BossHitFlash -= FixedDt;
        if (slashAnimTimer > 0) { slashAnimTimer -= FixedDt; HeroSlashing = slashAnimTimer > 0; }

        if (inp.JumpPressed) jumpBufferTimer = 0.12;
        if (inp.SplitMergeBlobPressed) ToggleSpringBlobs();
        if (inp.RotateMirrorPressed) RotateNearestMirror(inp.RotateMirrorReverse ? -0.09 : 0.09);
        if (inp.SealPressed && BossActive) CastQuickSealAtBoss();

        double mv = Math.Clamp(inp.MoveX, -1.0, 1.0);
        if (Math.Abs(mv) > 0.08) HeroFacing = mv > 0 ? 1 : -1;

        if (inp.PulsePressed && pulseCooldown <= 0)
        {
            pulseCooldown = 0.22;
            HeroSlashing = true; slashAnimTimer = 0.18;
            Bolts.Add((HeroX + HeroFacing * 0.85, HeroY + 0.15, HeroFacing * 19.0, 0, 1.4, true));
            SquashX = 1.18; SquashY = 0.86;
            PendingSfx.Add(new PolySfxEvent("pulse"));
        }

        if (inp.DashPressed && dashCooldown <= 0)
        {
            dashTimer = 0.19; dashCooldown = 0.42; HeroSlashing = true; slashAnimTimer = 0.22;
            HeroVx = HeroFacing * 18.5; HeroVy = 0;
            SquashX = 1.32; SquashY = 0.74;
            SpawnDust(new Vector2d(HeroX, HeroY - 0.5), 7, "gold");
            PendingSfx.Add(new PolySfxEvent("dash"));
            CarveAt(new Vector2d(HeroX + HeroFacing * 1.6, HeroY), 1.55);
        }

        if (dashTimer > 0)
        {
            dashTimer -= FixedDt;
            CarveAt(new Vector2d(HeroX + HeroFacing * 1.1, HeroY), 1.45);
        }
        else
        {
            double maxSpd = 9.4;
            double accel = HeroOnGround ? 56.0 : 36.0;
            HeroVx = Math.Abs(mv) > 0.05 ? MoveToward(HeroVx, mv * maxSpd, accel * FixedDt) : MoveToward(HeroVx, 0, 44.0 * FixedDt);
            if (jumpBufferTimer > 0 && (coyoteTimer > 0 || jumpsLeft > 0))
            {
                bool dbl = coyoteTimer <= 0 && !HeroOnGround;
                HeroVy = dbl ? 13.6 : 14.8;
                HeroOnGround = false; coyoteTimer = 0; jumpBufferTimer = 0;
                jumpsLeft = dbl ? 0 : jumpsLeft - 1;
                SquashX = 0.76; SquashY = 1.28;
                SpawnDust(new Vector2d(HeroX, HeroY - 0.95), 5, "dust");
                PendingSfx.Add(new PolySfxEvent("jump"));
            }
            if (!inp.JumpHeld && HeroVy > 5.0) HeroVy *= 0.84;
            HeroVy = Math.Max(-19.0, HeroVy - (HeroVy < 0 ? 33.0 : 27.0) * FixedDt);
        }

        const double halfW = 0.44, halfH = 1.05;
        double prevBot = HeroY - halfH;
        double prevX = HeroX;
        HeroX = Math.Clamp(HeroX + HeroVx * FixedDt, 0.8 + halfW, Width - 0.8 - halfW);
        HeroY += HeroVy * FixedDt;

        // Solid collision against actual remaining ectoplasm curtain triangles so carved gaps are truly walkable!
        foreach (var cm in Curtains)
        {
            var cb = cm.ComputeBounds();
            if (cb.Width < 0.25 || cb.Height < 0.5) continue;
            if (HeroY + halfH <= cb.Min.y + 0.15 || HeroY - halfH >= cb.Max.y - 0.15 ||
                HeroX + halfW <= cb.Min.x || HeroX - halfW >= cb.Max.x) continue;

            if (HitsMeshSolid(cm, HeroX, HeroY, halfW * 0.85, halfH * 0.8))
            {
                HeroX = prevX;
                HeroVx = 0;
            }
        }

        bool wasGround = HeroOnGround;
        HeroOnGround = false;
        foreach (var p in Platforms)
        {
            if (HeroX + halfW <= p.MinX || HeroX - halfW >= p.MaxX) continue;
            if (p.Grounded && HeroY - halfH <= p.MaxY) { HeroY = p.MaxY + halfH; HeroVy = 0; HeroOnGround = true; }
            else if (!p.Grounded && HeroVy <= 0 && prevBot >= p.MaxY - 0.38 && HeroY - halfH <= p.MaxY)
            { HeroY = p.MaxY + halfH; HeroVy = 0; HeroOnGround = true; }
        }
        if (HeroOnGround)
        {
            coyoteTimer = 0.11; jumpsLeft = 2;
            if (!wasGround) { HeroJustLanded = true; SquashX = 1.24; SquashY = 0.78; SpawnDust(new Vector2d(HeroX, HeroY - 1.0), 6, "dust"); }
        }

        // Ecto-Spring bounce pads! Stepping/falling onto a soft blob launches Hero skyward!
        for (int bi = 0; bi < SpringBlobs.Count; bi++)
        {
            var b = SpringBlobs[bi];
            b.Step(FixedDt, FloorY, 0.9, Width - 0.9, 18.0);
            var bb = b.Mesh.ComputeBounds();
            if (HeroVy <= 0.5 && HeroX + halfW > bb.Min.x && HeroX - halfW < bb.Max.x &&
                HeroY - halfH <= bb.Max.y + 0.15 && HeroY - halfH >= bb.Min.y)
            {
                HeroVy = SpringBlobs.Count == 1 ? 18.8 : 15.6;
                HeroOnGround = false; jumpsLeft = 1; HeroJustBounced = true;
                SquashX = 0.70; SquashY = 1.36;
                b.Impulse(new Vector2d(0, -0.22));
                SpawnDust(bb.Center, 10, "teal");
                PendingSfx.Add(new PolySfxEvent("blob_merge"));
            }
        }

        SquashX += (1.0 - SquashX) * 0.22;
        SquashY += (1.0 - SquashY) * 0.22;

        // Collect Lantern Shards
        for (int i = 0; i < Shards.Count; i++)
        {
            var sh = Shards[i];
            if (sh.Collected) continue;
            if (Math.Abs(HeroX - sh.X) < 1.05 && Math.Abs(HeroY - sh.Y) < 1.25)
            {
                Shards[i] = sh with { Collected = true };
                collectedIds.Add(sh.Id);
                TotalShards++;
                SpawnDust(new Vector2d(sh.X, sh.Y), 10, "gold");
                PendingSfx.Add(new PolySfxEvent("clue"));
            }
        }

        // Ambient ectoplasm curtain drips
        if (Curtains.Count > 0 && Tick % 18 == 0 && CurtainAnchorTop.HasValue)
        {
            double dx = ((Tick * 37) % 100) / 100.0 * 1.4 - 0.7;
            DripParticles.Add((CurtainAnchorTop.Value.x + dx, CurtainAnchorTop.Value.y - 0.3, 0.06, 1.8));
        }

        UpdateBoss();
        StepBolts();
        UpdateVisibilityLight();
        UpdateBeam();
        StepGlass();

        // Exit gate progression when unlocked!
        if (RoomExitOpen && Room != CourtyardRoomId.DustwickDuel &&
            Math.Abs(HeroX - ExitGateX) < 1.35 && Math.Abs(HeroY - (FloorY + 1.05)) < 2.2)
        {
            JustTransitioned = true;
            LoadRoom(Room + 1);
            return;
        }

        TotalFlippedTris = 0;
        foreach (var c in Curtains) TotalFlippedTris += c.CountFlippedTriangles();
        foreach (var b in SpringBlobs) TotalFlippedTris += b.Mesh.CountFlippedTriangles();
    }

    private void UpdateBoss()
    {
        if (!BossActive) return;
        double spd = BossStunned ? 0.25 : (BossHp <= 6 ? 1.4 : 1.0);
        if (BossStunned)
        {
            BossY = MoveToward(BossY, FloorY + 2.6, 3.8 * FixedDt);
            BossStunTimer -= FixedDt;
            if (BossStunTimer <= 0) { BossStunned = false; BossShielded = true; }
            return;
        }

        BossX = 21.4 + Math.Sin(Time * 1.0 * spd) * 2.1;
        BossY = 6.9 + Math.Cos(Time * 1.5 * spd) * 1.15;

        bossAttackTimer -= FixedDt;
        if (bossAttackTimer <= 0.65 && bossAttackTimer > 0) BossTelegraphTimer = 0.65;
        else BossTelegraphTimer = Math.Max(0, BossTelegraphTimer - FixedDt);
        if (bossAttackTimer <= 0)
        {
            bossAttackTimer = BossHp <= 6 ? 2.2 : 3.2;
            var d = new Vector2d(HeroX - BossX, HeroY - BossY);
            if (d.Length > 0.1) d.Normalize();
            double bSpd = BossHp <= 6 ? 7.8 : 6.0;
            Bolts.Add((BossX, BossY, d.x * bSpd, d.y * bSpd, 4.0, false));
        }

        if (LastBeam.HitBoss)
        {
            if (BossShielded)
            {
                BossShielded = false; BossStunned = true; BossStunTimer = 4.6;
                HitstopTimer = 0.08; Shake = 0.52;
                SpawnDust(new Vector2d(BossX, BossY), 20, "gold");
                PendingSfx.Add(new PolySfxEvent("shatter"));
            }
            else
            {
                bossBeamBurnTimer -= FixedDt;
                if (bossBeamBurnTimer <= 0) { bossBeamBurnTimer = 0.95; DamageBoss(1, 0.02, 0.16); }
            }
        }
    }

    private void DamageBoss(int amount, double hitstop, double shake)
    {
        if (!BossActive) return;
        BossHp = Math.Max(0, BossHp - amount);
        BossHitFlash = 0.22;
        HitstopTimer = Math.Max(HitstopTimer, hitstop);
        Shake = Math.Max(Shake, shake);
        SpawnDust(new Vector2d(BossX, BossY), 10 + amount * 2, "gold");
        if (BossHp == 0)
        {
            CampaignVictory = true;
            RoomExitOpen = true;
            ShatterWindow();
            PendingSfx.Add(new PolySfxEvent("victory"));
        }
    }

    private void StepBolts()
    {
        for (int i = Bolts.Count - 1; i >= 0; i--)
        {
            var b = Bolts[i];
            b.Life -= FixedDt; b.X += b.Vx * FixedDt; b.Y += b.Vy * FixedDt;
            if (b.Life <= 0 || b.X < 0.6 || b.X > Width - 0.6 || b.Y < 1.2 || b.Y > Height)
            { Bolts.RemoveAt(i); continue; }

            if (b.Player && BossActive && Math.Abs(b.X - BossX) < 1.45 && Math.Abs(b.Y - BossY) < 1.45)
            {
                DamageBoss(BossShielded ? 0 : 1, 0.02, 0.12);
                PendingSfx.Add(new PolySfxEvent("beam_hit"));
                Bolts.RemoveAt(i); continue;
            }
            if (!b.Player && InvulnTimer <= 0 && Math.Abs(b.X - HeroX) < 0.7 && Math.Abs(b.Y - HeroY) < 1.05)
            {
                InvulnTimer = 1.1; HeroHearts = Math.Max(1, HeroHearts - 1); Shake = Math.Max(Shake, 0.3);
                SpawnDust(new Vector2d(HeroX, HeroY), 10, "rose");
                PendingSfx.Add(new PolySfxEvent("hurt"));
                if (HeroHearts == 1) { HeroX = spawnX; HeroY = spawnY; HeroHearts = 4; }
                Bolts.RemoveAt(i); continue;
            }
            Bolts[i] = b;
        }
    }

    private void UpdateVisibilityLight()
    {
        occluders.Clear();
        foreach (var c in Curtains) VisibilityLight2d.CollectSegments(c, occluders);
        HeroLight = VisibilityLight2d.Compute(new Vector2d(HeroX + HeroFacing * 0.45, HeroY + 0.15), 9.2, occluders, baseSamples: 40);
    }

    private void UpdateBeam()
    {
        if (!SconcePos.HasValue)
        {
            LastBeam = new ClippedBeamResult(new List<PolyLine2d>(), false, false, false, 0);
            BeamEndPoint = null;
            return;
        }
        var mSegs = Mirrors.Select(m => m.ToSegment()).ToList();
        var bossPt = BossActive ? new Vector2d(BossX, BossY) : new Vector2d(-99, -99);
        LastBeam = MirrorBeamClipper.TraceMultiBounce(SconcePos.Value, SconceDir, 24.0, Curtains, mSegs, bossPt, 1.45, 1.0, maxBounces: 2);
        BeamStoppedByWall = LastBeam.BlockedByEctoplasm;
        if (LastBeam.Segments.Count > 0)
        {
            var lastPl = LastBeam.Segments[^1];
            var ep = lastPl[lastPl.VertexCount - 1];
            BeamEndPoint = new Vector2d(Math.Clamp(ep.x, 0.8, Width - 0.8), Math.Clamp(ep.y, FloorY, Height - 0.4));
        }
        else BeamEndPoint = null;

        if (RuneLock != null && !RuneLock.Unlocked)
        {
            bool hit = false;
            var rc = new Vector2d(RuneLock.X, RuneLock.Y);
            foreach (var pl in LastBeam.Segments)
            {
                for (int i = 0; i < pl.VertexCount - 1; i++)
                {
                    if (new Segment2d(pl[i], pl[i + 1]).DistanceSquared(rc) <= RuneLock.Radius * RuneLock.Radius)
                        hit = true;
                }
            }
            RuneHitThisTick = hit;
            if (hit)
            {
                double ch = Math.Min(1.0, RuneLock.Charge + FixedDt * 1.15);
                bool done = ch >= 1.0;
                RuneLock = RuneLock with { Charge = ch, Unlocked = done };
                if (done) { RoomExitOpen = true; SpawnDust(rc, 18, "gold"); PendingSfx.Add(new PolySfxEvent("seal_hit")); }
            }
        }
    }

    private void StepGlass()
    {
        for (int i = 0; i < GlassParticles.Count; i++)
        {
            var g = GlassParticles[i];
            double vy = g.Vy - 16.0 * FixedDt;
            double x = Math.Clamp(g.X + g.Vx * FixedDt, 1.0, Width - 1.0);
            double y = g.Y + vy * FixedDt;
            double vx = g.Vx, alpha = g.Alpha, ang = g.Angle + g.AngVel * FixedDt;
            if (y < FloorY + 0.14)
            {
                y = FloorY + 0.14;
                vy = Math.Abs(vy) * 0.22;
                vx *= 0.65;
                alpha = Math.Max(0.18, alpha - FixedDt * 0.25);
            }
            GlassParticles[i] = g with { X = x, Y = y, Vx = vx, Vy = vy, Angle = ang, Alpha = alpha };
        }
    }

    private void StepParticles()
    {
        for (int i = Dust.Count - 1; i >= 0; i--)
        {
            var d = Dust[i];
            d.Life -= FixedDt; d.X += d.Vx * FixedDt; d.Y += d.Vy * FixedDt;
            if (d.Kind == "dust") d.Vx *= 0.92;
            else d.Vy -= 7.5 * FixedDt;
            if (d.Life <= 0) Dust.RemoveAt(i); else Dust[i] = d;
        }
        for (int i = DripParticles.Count - 1; i >= 0; i--)
        {
            var d = DripParticles[i];
            d.Life -= FixedDt; d.Y -= 4.2 * FixedDt;
            if (d.Life <= 0 || d.Y <= FloorY) DripParticles.RemoveAt(i); else DripParticles[i] = d;
        }
        for (int i = SealRings.Count - 1; i >= 0; i--)
        {
            var sr = SealRings[i];
            sr.Life -= FixedDt;
            if (sr.Life <= 0)
            {
                SealRings.RemoveAt(i);
                if (i < SealMeshes.Count) SealMeshes.RemoveAt(i);
            }
            else SealRings[i] = sr;
        }
    }

    private void SpawnDust(Vector2d origin, int count, string kind)
    {
        for (int i = 0; i < count; i++)
        {
            double ang = ((Tick * 31 + i * 73) % 360) * Math.PI / 180.0;
            double spd = kind == "dust" ? 0.6 + (i % 3) * 0.5 : 1.5 + (i % 4) * 0.85;
            Dust.Add((origin.x, origin.y, Math.Cos(ang) * spd, Math.Abs(Math.Sin(ang)) * spd + (kind == "dust" ? 0.3 : 1.1), 0.38 + (i % 3) * 0.14, kind));
        }
        if (Dust.Count > 110) Dust.RemoveRange(0, Dust.Count - 110);
    }

    private static bool HitsMeshSolid(PolyMesh2d mesh, double cx, double cy, double hw, double hh)
    {
        Span<Vector2d> probes = stackalloc Vector2d[6]
        {
            new(cx - hw, cy - hh * 0.5),
            new(cx + hw, cy - hh * 0.5),
            new(cx - hw, cy),
            new(cx + hw, cy),
            new(cx - hw, cy + hh * 0.5),
            new(cx + hw, cy + hh * 0.5),
        };
        var pos = mesh.Positions;
        var tris = mesh.Triangles;
        for (int t = 0; t < tris.Length; t++)
        {
            var tri = tris[t];
            var a = pos[tri.a];
            var b = pos[tri.b];
            var c = pos[tri.c];
            for (int p = 0; p < probes.Length; p++)
            {
                if (PointInTriangle(probes[p], a, b, c)) return true;
            }
        }
        return false;
    }

    private static bool PointInTriangle(Vector2d p, Vector2d a, Vector2d b, Vector2d c)
    {
        double s1 = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
        double s2 = (c.x - b.x) * (p.y - b.y) - (c.y - b.y) * (p.x - b.x);
        double s3 = (a.x - c.x) * (p.y - c.y) - (a.y - c.y) * (p.x - c.x);
        bool hasNeg = s1 < -1e-6 || s2 < -1e-6 || s3 < -1e-6;
        bool hasPos = s1 > 1e-6 || s2 > 1e-6 || s3 > 1e-6;
        return !(hasNeg && hasPos);
    }

    private static double MoveToward(double cur, double target, double maxDelta) =>
        Math.Abs(target - cur) <= maxDelta ? target : cur + Math.Sign(target - cur) * maxDelta;
}
