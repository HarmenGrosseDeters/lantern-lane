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
    public string EnemyId { get; init; } = "";
    public string Name { get; init; } = "";
    public GhostArchetype Archetype { get; init; }
    public bool IsBoss { get; init; }
    public EnemyDefinition Definition { get; }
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
        : this(id, name, EnemyCatalog.Default.GetDefaultForArchetype(archetype), spawnPos)
    {
    }

    public GhostEntity(int id, string? nameOverride, EnemyDefinition definition, Vector2d spawnPos)
    {
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        Id = id;
        EnemyId = definition.Id;
        Name = string.IsNullOrWhiteSpace(nameOverride) ? definition.DisplayName : nameOverride;
        Archetype = definition.Archetype;
        IsBoss = definition.IsBoss || definition.Archetype == GhostArchetype.SextonBoss;
        SpawnPos = spawnPos;
        Position = spawnPos;
        AnimPhase = id * 1.37;

        Radius = definition.Radius;
        MoveSpeed = definition.Speed;
        AggroRange = definition.Senses.AggroRange;
        MaxHp = definition.Health;
        MaxPosture = definition.Posture;
        HasArmorShell = definition.Armour.HasShell;

        var cat = PolygonShapeCatalog.Default;
        BaseBodyPolygon = cat.GetPolygon(definition.Visual.BodyShape);
        BodyMesh = cat.GetMeshClone(definition.Visual.BodyShape);

        if (definition.Armour.HasShell && !string.IsNullOrWhiteSpace(definition.Armour.ShellShape))
        {
            ArmorShellLocalPolygon = cat.GetPolygon(definition.Armour.ShellShape);
            ArmorShellMesh = cat.GetMeshClone(definition.Armour.ShellShape);
        }

        if (definition.Visual.Deformer == EnemyDeformerKind.SoftBlob)
        {
            SoftBlob = new SoftBlobBody2d(BodyMesh, spawnPos);
        }
        else
        {
            CageDeformer = new CageDeformer2d(CageDeformer2d.BuildOctagonCage(BodyMesh.ComputeBounds()), BodyMesh.RestPositions);
        }

        Hp = MaxHp;
        TrailingWisp = new VerletChain2d(spawnPos, new Vector2d(0, -1), nodeCount: 6, segmentLength: 0.24) { Damping = 0.88 };
        UpdateAnimation(1.0 / 60.0);
    }

    public GhostAttackPattern PickNextAttack(double distToPlayer)
    {
        AttackSeqIndex++;
        return Definition.PickAttack(distToPlayer, AttackSeqIndex, BossPhase2);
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
