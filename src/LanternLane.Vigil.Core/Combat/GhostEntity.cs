using g3;
using LanternLane.Vigil.Core.Animation;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Combat;

public enum GhostAiState
{
    Patrol,
    InvestigateBell,
    FlankShadow,
    Approach,
    Windup,
    ActiveStrike,
    Recovery,
    Staggered,
    Banished
}

public sealed record GhostAttackPattern(
    string Name,
    double WindupSec,
    double ParryFlashLeadSec,
    double ActiveSec,
    double RecoverySec,
    int Damage,
    double PostureDamage,
    double Range,
    double ArcDeg,
    double LungeSpeed,
    bool IsThrust,
    bool FiresProjectile,
    bool BreaksBrittle);

/// <summary>
/// Ghost adversary with Soulslite Ethereal ↔ Manifested dual state, posture &amp; Voronoi-shatterable
/// armor shell, clear 3-phase attack telegraphs, NavMeshPath2d pathing, and sprite-less
/// Layer 3 deformation (<see cref="CageDeformer2d"/> or <see cref="SoftBlobBody2d"/>) + Verlet tendrils.
/// </summary>
public sealed class GhostEntity
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public GhostArchetype Archetype { get; init; }
    public Vector2d SpawnPos { get; init; }
    public Vector2d Position { get; set; }
    public Vector2d Velocity { get; set; }
    public Vector2d FacingDir { get; set; } = new(-1, 0);
    public double Radius { get; init; }
    public double MoveSpeed { get; init; }
    public double AggroRange { get; init; }

    public int Hp { get; set; }
    public int MaxHp { get; init; }
    public double Posture { get; set; }
    public double MaxPosture { get; init; }
    public bool HasArmorShell { get; set; }
    public bool BossPhase2 { get; set; }

    // Ethereal ↔ Manifested state
    public double ManifestMeter { get; set; } // 0..1 (>= 1 => manifested)
    public double ManifestHoldTimer { get; set; }
    public bool IsManifested => ManifestMeter >= 1.0 || ManifestHoldTimer > 0.0;
    public bool IsInSaltSeal { get; set; }
    public int TetheredAnchorId { get; set; } = -1;

    // AI & Combat State
    public GhostAiState State { get; set; } = GhostAiState.Patrol;
    public double StateTimer { get; set; }
    public double AttackCooldown { get; set; }
    public GhostAttackPattern? CurrentAttack { get; set; }
    public int AttackSeqIndex { get; set; }
    public bool HitPlayerThisAttack { get; set; }
    public bool NearMissAwardedThisAttack { get; set; }
    public bool ProjectileFiredThisAttack { get; set; }
    public Vector2d? BellInvestigateTarget { get; set; }
    public double BellInterestTimer { get; set; }

    // NavMeshPath2d cached corridor path
    public List<Vector2d> NavPath { get; } = new();
    public double RepathTimer { get; set; }

    // Visual & Hitbox Geometry
    public PolygonMesh2d BodyMesh { get; }
    public GeneralPolygon2d BaseBodyPolygon { get; }
    public GeneralPolygon2d? ArmorShellLocalPolygon { get; }
    public PolygonMesh2d? ArmorShellMesh { get; }
    public CageDeformer2d? CageDeformer { get; }
    public SoftBlobBody2d? SoftBlob { get; }
    public VerletChain2d TrailingWisp { get; }
    public WeaponSmearPolygon? ActiveAttackSmear { get; set; }
    public double AnimPhase { get; set; }
    public double FlashWhiteTimer { get; set; }
    public double TeleportCooldown { get; set; }
    public double TeleportBlinkVisualTimer { get; set; }

    public bool IsAlive => State != GhostAiState.Banished && Hp > 0;
    public bool IsInParryFlashWindow =>
        State == GhostAiState.Windup && CurrentAttack != null &&
        (CurrentAttack.WindupSec - StateTimer) <= CurrentAttack.ParryFlashLeadSec;

    public GhostEntity(int id, string name, GhostArchetype archetype, Vector2d spawnPos)
    {
        Id = id;
        Name = name;
        Archetype = archetype;
        SpawnPos = spawnPos;
        Position = spawnPos;
        AnimPhase = id * 1.37;

        var cat = PolygonShapeCatalog.Default;
        switch (archetype)
        {
            case GhostArchetype.LanternStalker:
                Radius = 0.56;
                MoveSpeed = 4.6;
                AggroRange = 11.5;
                MaxHp = 70;
                MaxPosture = 55;
                HasArmorShell = false;
                BaseBodyPolygon = cat.GetPolygon("ghost_stalker");
                BodyMesh = cat.GetMeshClone("ghost_stalker");
                SoftBlob = new SoftBlobBody2d(BodyMesh, spawnPos);
                break;

            case GhostArchetype.ChainWarden:
                Radius = 0.78;
                MoveSpeed = 3.2;
                AggroRange = 12.0;
                MaxHp = 135;
                MaxPosture = 90;
                HasArmorShell = true;
                BaseBodyPolygon = cat.GetPolygon("ghost_warden");
                BodyMesh = cat.GetMeshClone("ghost_warden");
                ArmorShellLocalPolygon = cat.GetPolygon("ghost_warden_shell");
                ArmorShellMesh = cat.GetMeshClone("ghost_warden_shell");
                CageDeformer = new CageDeformer2d(CageDeformer2d.BuildOctagonCage(BodyMesh.ComputeBounds()), BodyMesh.RestPositions);
                break;

            case GhostArchetype.MirrorWraith:
                Radius = 0.60;
                MoveSpeed = 3.8;
                AggroRange = 13.5;
                MaxHp = 85;
                MaxPosture = 60;
                HasArmorShell = false;
                BaseBodyPolygon = cat.GetPolygon("ghost_mirror");
                BodyMesh = cat.GetMeshClone("ghost_mirror");
                CageDeformer = new CageDeformer2d(CageDeformer2d.BuildOctagonCage(BodyMesh.ComputeBounds()), BodyMesh.RestPositions);
                break;

            default: // SextonBoss
                Radius = 1.05;
                MoveSpeed = 3.6;
                AggroRange = 15.5;
                MaxHp = 320;
                MaxPosture = 130;
                HasArmorShell = true;
                BaseBodyPolygon = cat.GetPolygon("ghost_sexton_boss");
                BodyMesh = cat.GetMeshClone("ghost_sexton_boss");
                ArmorShellLocalPolygon = cat.GetPolygon("ghost_sexton_shell");
                ArmorShellMesh = cat.GetMeshClone("ghost_sexton_shell");
                CageDeformer = new CageDeformer2d(CageDeformer2d.BuildOctagonCage(BodyMesh.ComputeBounds()), BodyMesh.RestPositions);
                break;
        }

        Hp = MaxHp;
        TrailingWisp = new VerletChain2d(spawnPos, new Vector2d(0, -1), nodeCount: 6, segmentLength: 0.24) { Damping = 0.88 };
        UpdateAnimation(1.0 / 60.0);
    }

    public GhostAttackPattern PickNextAttack(double distToPlayer)
    {
        AttackSeqIndex++;
        return Archetype switch
        {
            GhostArchetype.LanternStalker =>
                (AttackSeqIndex % 2 == 0)
                    ? new GhostAttackPattern("Schatten-Sprung", 0.42, 0.18, 0.16, 0.42, 16, 20, 2.3, 85, 8.5, true, false, false)
                    : new GhostAttackPattern("Klauenhieb", 0.36, 0.16, 0.14, 0.36, 14, 18, 2.0, 115, 2.8, false, false, false),

            GhostArchetype.ChainWarden =>
                (distToPlayer > 3.2 || AttackSeqIndex % 3 == 0)
                    ? new GhostAttackPattern("Ketten-Ansturm", 0.62, 0.22, 0.20, 0.65, 26, 36, 3.2, 80, 10.5, true, false, true)
                    : new GhostAttackPattern("Schwerer Schwinger", 0.56, 0.20, 0.18, 0.54, 22, 30, 2.9, 140, 2.4, false, false, true),

            GhostArchetype.MirrorWraith =>
                (distToPlayer < 2.6)
                    ? new GhostAttackPattern("Spiegel-Schnitt", 0.44, 0.18, 0.15, 0.48, 16, 20, 2.3, 120, 1.5, false, false, false)
                    : new GhostAttackPattern("Äther-Speer", 0.58, 0.20, 0.15, 0.65, 18, 22, 11.0, 25, 0.0, true, true, false),

            _ => // SextonBoss ("Der Küster von St. Grauen")
                BossPhase2
                    ? (AttackSeqIndex % 3) switch
                    {
                        0 => new GhostAttackPattern("Weihrauch-Bogen", 0.50, 0.20, 0.20, 0.45, 26, 34, 3.6, 175, 4.0, false, false, true),
                        1 => new GhostAttackPattern("Glocken-Sturz", 0.54, 0.22, 0.20, 0.55, 28, 38, 3.8, 95, 11.5, true, false, true),
                        _ => new GhostAttackPattern("Spiegel-Salve", 0.56, 0.20, 0.16, 0.52, 20, 24, 12.0, 30, 0.0, true, true, false)
                    }
                    : (AttackSeqIndex % 2 == 0)
                        ? new GhostAttackPattern("Weihrauch-Schwung", 0.58, 0.22, 0.20, 0.58, 22, 28, 3.3, 155, 3.2, false, false, true)
                        : new GhostAttackPattern("Küster-Stoß", 0.64, 0.22, 0.18, 0.60, 25, 32, 3.5, 85, 9.2, true, false, true)
        };
    }

    public GeneralPolygon2d GetWorldBodyPolygon()
    {
        double ang = Math.Atan2(FacingDir.y, FacingDir.x) - Math.PI * 0.5;
        return TransformPolygon(BaseBodyPolygon, Position, ang);
    }

    public GeneralPolygon2d? GetWorldArmorShellPolygon()
    {
        if (!HasArmorShell || ArmorShellLocalPolygon == null) return null;
        double ang = Math.Atan2(FacingDir.y, FacingDir.x) - Math.PI * 0.5;
        return TransformPolygon(ArmorShellLocalPolygon, Position, ang);
    }

    public void ForceManifest(double holdSeconds = 5.0)
    {
        ManifestMeter = 1.0;
        ManifestHoldTimer = Math.Max(ManifestHoldTimer, holdSeconds);
    }

    public void ResetToSpawn()
    {
        Position = SpawnPos;
        Velocity = Vector2d.Zero;
        Hp = MaxHp;
        Posture = 0.0;
        HasArmorShell = ArmorShellLocalPolygon != null;
        BossPhase2 = false;
        ManifestMeter = 0.0;
        ManifestHoldTimer = 0.0;
        IsInSaltSeal = false;
        TetheredAnchorId = -1;
        State = GhostAiState.Patrol;
        StateTimer = 0.0;
        AttackCooldown = 0.8;
        TeleportCooldown = 0.0;
        TeleportBlinkVisualTimer = 0.0;
        CurrentAttack = null;
        ActiveAttackSmear = null;
        NavPath.Clear();
        TrailingWisp.Reset(SpawnPos, new Vector2d(0, -1));
        UpdateAnimation(1.0 / 60.0);
    }

    public void UpdateAnimation(double dt)
    {
        AnimPhase += dt;
        if (FlashWhiteTimer > 0.0) FlashWhiteTimer = Math.Max(0.0, FlashWhiteTimer - dt);
        if (TeleportBlinkVisualTimer > 0.0) TeleportBlinkVisualTimer = Math.Max(0.0, TeleportBlinkVisualTimer - dt);

        double facingAngle = Math.Atan2(FacingDir.y, FacingDir.x) - Math.PI * 0.5;
        double windup = State == GhostAiState.Windup && CurrentAttack != null
            ? Math.Clamp(StateTimer / Math.Max(0.05, CurrentAttack.WindupSec), 0.0, 1.0)
            : 0.0;
        double strike = State == GhostAiState.ActiveStrike ? 1.0 : 0.0;
        double stagger = State == GhostAiState.Staggered ? 1.0 : 0.0;
        double speed = Velocity.Length;

        if (CageDeformer != null)
        {
            var localCage = CageDeformer.BuildGhostPoseCage(AnimPhase, windup, strike, stagger, speed);
            CageDeformer.ApplyWorld(BodyMesh, localCage, Position, facingAngle);
        }
        else if (SoftBlob != null)
        {
            double squash = strike * 0.7 - windup * 0.5 - stagger * 0.4;
            SoftBlob.Step(dt, Position, facingAngle, squash);
        }

        if (HasArmorShell && ArmorShellMesh != null)
        {
            double cos = Math.Cos(facingAngle);
            double sin = Math.Sin(facingAngle);
            double scale = 1.0 + Math.Sin(AnimPhase * 3.1) * 0.03 - windup * 0.05 + strike * 0.08;
            for (int i = 0; i < ArmorShellMesh.RestPositions.Length; i++)
            {
                var r = ArmorShellMesh.RestPositions[i] * scale;
                ArmorShellMesh.Positions[i] = new Vector2d(
                    Position.x + r.x * cos - r.y * sin,
                    Position.y + r.x * sin + r.y * cos);
            }
        }

        var tailAccel = new Vector2d(Math.Sin(AnimPhase * 2.8) * 1.5, -2.5) - Velocity * 2.0 - FacingDir * 1.8;
        TrailingWisp.Step(dt, Position - FacingDir * (Radius * 0.35), tailAccel);
    }

    private static GeneralPolygon2d TransformPolygon(GeneralPolygon2d local, Vector2d offset, double angle)
    {
        double cos = Math.Cos(angle);
        double sin = Math.Sin(angle);
        var pts = new Vector2d[local.Outer.VertexCount];
        for (int i = 0; i < pts.Length; i++)
        {
            var r = local.Outer[i];
            pts[i] = new Vector2d(offset.x + r.x * cos - r.y * sin, offset.y + r.x * sin + r.y * cos);
        }
        var poly = new Polygon2d(pts);
        if (poly.SignedArea < 0.0) poly.Reverse();
        return new GeneralPolygon2d(poly);
    }
}
