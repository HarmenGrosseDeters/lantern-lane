using g3;

namespace LanternLane.Vigil.Core.Siege;

public enum SiegePhase { Build, WaveActive, Victory, Defeat }
public enum EnemyKind
{
    Raider, Sapper, PowderRunner, ShieldBearer, Grappler, WarShaman,
    BatteringRam, Breaker, SiegeTower,
    BossBreaker, BossWarlord, BossTitan
}
public enum DistrictOwner { Defender, Contested, Enemy }

public sealed record ArrowShot(Vector3d From, Vector3d To, double Speed);
public sealed record SapperDigEvent(Vector3d Pos);
public sealed record SplashEvent(Vector3d Pos, double Strength);
public sealed record EnemyShotRequest(Vector3d Origin, Vector3d Target, double Radius, bool IsDirectKeepShot = false);
public sealed record WallImpactRequest(
    Vector3d Target,
    double Radius,
    bool FromBreaker = false,
    bool FromBoss = false,
    bool IsSweptTunnel = false,
    Vector3d SweepStart = default,
    Vector3d SweepEnd = default,
    double HalfWidth = 2.4,
    double HalfHeight = 2.6);
public sealed record StaffParryEvent(Vector3d Pos, int Charge);
public sealed record StaffLaunchEvent(Vector3d From, Vector3d Velocity, int Charge);
public sealed record FriendlyFireEvent(Vector3d Pos, int Combo);
public sealed record BossSlamEvent(Vector3d Pos, double Radius, EnemyKind Kind);
public sealed record PowderExplosionEvent(Vector3d Pos, double Radius, bool FriendlyFire);
public sealed record CommanderShotRequest(Vector3d Origin, Vector3d Target, double Radius, bool HitsWall, bool IsTowerTrap = false);

public sealed class SiegeStepEvents
{
    public readonly List<ArrowShot> Arrows = new();
    public readonly List<SapperDigEvent> SapperDigs = new();
    public readonly List<SplashEvent> Splashes = new();
    public readonly List<EnemyShotRequest> EnemyShots = new();
    public readonly List<WallImpactRequest> RamHits = new();
    public readonly List<StaffParryEvent> StaffParries = new();
    public readonly List<StaffLaunchEvent> StaffLaunches = new();
    public readonly List<FriendlyFireEvent> FriendlyFireHits = new();
    public readonly List<BossSlamEvent> BossSlams = new();
    public readonly List<PowderExplosionEvent> PowderExplosions = new();
    public readonly List<EnemyShotRequest> AutoTrebuchetShots = new();
    public readonly List<CommanderShotRequest> CommanderShots = new();
    public readonly List<WallBlock> PlacedBlocks = new();
    public readonly List<WallImpactResult> CommittedWallImpacts = new();
    public readonly List<Vector3d> CrushImpacts = new();
    public readonly List<(Vector3d Pos, Vector2d Dir)> SpillwaySurges = new();
    public readonly List<string> Toasts = new();
    public bool KeepDamaged;
    public bool TerrainChanged;
    public bool CitadelIntrusionAlarm;
}

public sealed record WaveReconInfo(
    int WaveNumber,
    FlankDir[] Flanks,
    EnemyKind[] KeyThreats,
    EnemyKind? Boss,
    int TotalEnemies,
    int Catapults);

public sealed class SiegeDistrict
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public FlankDir Flank { get; init; }
    public int Tier { get; init; }
    public DistrictPerk Perk { get; init; }
    public Vector3d Center { get; init; }
    public double CaptureRadius { get; init; } = 22.0;
    public bool IsOutpost => Tier == 0;

    /// <summary>+1 = full Defender control, 0 = neutral, -1 = full Enemy control.</summary>
    public double Control { get; set; } = 1.0;
    public DistrictOwner Owner { get; set; } = DistrictOwner.Defender;
    public int DefendersInside { get; set; }
    public int EnemiesInside { get; set; }
    public double AutoSpawnTimer { get; set; } = 18.0;
}

public sealed class SiegeEnemy
{
    public int Id { get; init; }
    public EnemyKind Kind { get; init; }
    public FlankDir Flank { get; set; }
    public Vector3d Pos { get; set; }
    public double FacingYaw { get; set; }
    public double Hp { get; set; }
    public double MaxHp { get; set; }
    public bool Alive { get; set; } = true;
    public bool Drowned { get; set; }
    public bool Attacking { get; set; }
    public bool SweptByWater { get; set; }
    public double SweptTime { get; set; }
    public double SubmergedTime { get; set; }
    public double ActionTimer { get; set; }
    public double SpecialTimer { get; set; } = 10.0;
    public double ExposedTimer { get; set; }
    public double ExposeCooldown { get; set; }
    public double WalkPhase { get; set; }
    public bool Launched { get; set; }
    public Vector3d Vel { get; set; }
    public double LaunchTime { get; set; }
    public double LaunchStartZ { get; set; }
    public int LaunchCombo { get; set; }
    public int LastFfHitId { get; set; }
    public bool WarlordBuffed { get; set; }
    public double AssaultDamageMultiplier { get; set; } = 1.0;
    public bool FuseWet { get; set; }
    public bool Detonated { get; set; }
    public bool Scaling { get; set; }
    public double ScaleProgress { get; set; }
    public bool BridgeDeployed { get; set; }
    public bool ShamanHealed { get; set; }
    public Vector2d LastMoveAnchorPos { get; set; }
    public bool HasMoveAnchor { get; set; }
    public double StuckTimer { get; set; }
    public double SapperDigTime { get; set; }
    public int WallHackCount { get; set; }
    public List<Vector2d>? NavWaypoints { get; set; }
    public int NavWaypointIdx { get; set; }
    public double NavPathRefreshTimer { get; set; }
    public int NavPathWallVersion { get; set; } = -1;

    public bool IsBoss => SiegeWaveDirector.IsBoss(Kind);
}

public sealed class SiegeStaffDefender
{
    public int Id { get; init; }
    public Vector3d Pos { get; set; }
    public Vector3d HomePos { get; set; }
    public double FacingYaw { get; set; }
    public double Hp { get; set; } = 130.0;
    public double MaxHp { get; set; } = 130.0;
    public bool Alive { get; set; } = true;
    public int Charge { get; set; } = 1;
    public double ParryCooldown { get; set; }
    public double ParryFlashTimer { get; set; }
    public double AttackCooldown { get; set; }
    public double StaffSpin { get; set; }
    public double WalkPhase { get; set; }
    public double RespawnTimer { get; set; }
}

public sealed class EnemyCatapult
{
    public int Id { get; init; }
    public FlankDir Flank { get; init; }
    public Vector3d Pos { get; set; }
    public double Hp { get; set; } = 260.0;
    public double MaxHp { get; set; } = 260.0;
    public bool Alive { get; set; } = true;
    public double Cooldown { get; set; } = 4.0;
    public double AimTimer { get; set; }
    public Vector3d CurrentTarget { get; set; }
}

public sealed class ArcherSlot
{
    public int BlockId { get; set; }
    public int Tier { get; init; }
    public FlankDir Flank { get; init; }
    public Vector3d Pos { get; set; }
    public double Cooldown { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>
/// 512x512 m 360-degree Attack-on-Titan Wave Director with:
///   - 5 capturable/recapturable districts (N/E/S/W Outer Wards + Central High Citadel)
///   - Tactical flank evaluation (flood/defender-avoidant re-routing + active breach exploitation)
///   - 9 distinct non-boss enemy archetypes + 3 colossal Bosses
///   - Up to 24 autonomous Kampfstab friendly-fire defenders + 12 wall-bound archers
/// </summary>
public sealed class SiegeWaveDirector
{
    public const int MaxWaves = 5;
    public const int MaxStaffDefenders = 24;
    public const double StaffDefenderCost = 50.0;
    public const double CounterAttackCost = 150.0;

    public static bool IsBoss(EnemyKind k) =>
        k == EnemyKind.BossBreaker || k == EnemyKind.BossWarlord || k == EnemyKind.BossTitan;

    public static bool IsHeavyUnit(EnemyKind k) =>
        IsBoss(k) || k == EnemyKind.BatteringRam || k == EnemyKind.Breaker || k == EnemyKind.SiegeTower;

    public static string BossName(EnemyKind k) => k switch
    {
        EnemyKind.BossBreaker => "Ramm-Koloss",
        EnemyKind.BossWarlord => "Belagerungs-Kriegsherr",
        EnemyKind.BossTitan => "Titan-Erschütterer",
        _ => ""
    };

    public readonly SiegeProgression Progression;
    public readonly List<SiegeDistrict> Districts = new();
    public readonly List<SiegeEnemy> Enemies = new();
    public readonly List<SiegeStaffDefender> Defenders = new();
    public readonly List<EnemyCatapult> Catapults = new();
    public readonly List<ArcherSlot> Archers = new();

    /// <summary>Live tactical threat score per cardinal flank (higher = better target for enemy AI).</summary>
    public readonly double[] FlankScore = new double[4];
    public FlankDir PrimaryFlank { get; private set; } = FlankDir.North;

    public SiegePhase Phase { get; private set; } = SiegePhase.Build;
    public int WaveNumber { get; private set; }
    public bool EndlessMode { get; private set; }
    public bool SandboxMode { get; set; }
    public double KeepHp { get; set; } = 100.0;
    public double KeepMaxHp { get; init; } = 100.0;
    public double StoneBudget { get; set; } = 80.0;
    public double EarthBudget { get; set; } = 220.0;

    public int EnemiesDefeated { get; private set; }
    public int EnemiesDrowned { get; private set; }
    public int SappersStopped { get; private set; }
    public int CatapultsDestroyed { get; private set; }
    public int BossesDefeated { get; private set; }
    public int DistrictsRecaptured { get; private set; }
    public int DistrictsLost { get; private set; }
    public int StaffParriesCount { get; private set; }
    public int StaffLaunchesCount { get; private set; }
    public int FriendlyFireHitsCount { get; private set; }
    public int FriendlyFireKills { get; private set; }
    public int TotalCrushKills { get; private set; }
    public int TrebuchetKills { get; private set; }
    public int ArcherKills { get; private set; }
    public int DefenderMeleeKills { get; private set; }
    public int FireKills { get; private set; }
    public double ArcherCooldownScale { get; set; } = 1.0;
    public double ArcherShieldPierce { get; set; }
    public int ArcherExtraArrows { get; set; }
    public bool ArcherFlamingArrows { get; set; }
    public double DrownSpeedMultiplier { get; set; } = 1.0;
    public double CrushDamageMultiplier { get; set; } = 1.0;
    public double EnemyKeepDamageMultiplier { get; set; } = 1.0;
    public double TotalRubbleSalvaged { get; private set; }
    public double WaveRubbleSalvaged { get; private set; }
    public int PowderChainExplosions { get; private set; }
    public int SiegeTowersDestroyed { get; private set; }
    public int ShamansEliminated { get; private set; }
    public bool CitadelUnderThreat { get; private set; }
    public int CitadelEnemiesInside { get; private set; }
    public double CitadelControl { get; private set; } = 1.0;
    private double citadelAlarmCooldown;

    public int AliveEnemyCount => Enemies.Count(e => e.Alive);
    public int AliveDefenderCount => Defenders.Count(d => d.Alive);
    public int AliveCatapultCount => Catapults.Count(c => c.Alive);
    public int AliveArcherCount => Archers.Count(a => a.Active);
    public SiegeEnemy? ActiveBoss => Enemies.FirstOrDefault(e => e.Alive && e.IsBoss);

    public bool HasDistrictPerk(DistrictPerk perk) =>
        perk != DistrictPerk.None && Districts.Any(d => d.Perk == perk && d.Owner == DistrictOwner.Defender);

    public void RecordRubbleSalvage(double volume)
    {
        TotalRubbleSalvaged += volume;
        WaveRubbleSalvaged += volume;
    }

    private readonly Random rng;
    private int nextEnemyId = 1;
    private int nextDefenderId = 1;
    private int nextCatapultId = 1;
    private double waveElapsed;
    private int pendingPulses;
    private double ffToastCooldown;
    private double flankEvalTimer;
    private double quarryTimer = 15.0;
    private double timberTimer = 15.0;
    private double autoBastionTimer = 6.5;
    private int floodStreakCount;
    private double floodStreakTimer;

    private PointHashGrid2d<int>? enemyHashGrid;
    private LooseQuadtree2d? enemyQuadtree;
    private List<int> enemyQuadtreeMap = new();
    private bool enemyQuadtreeDirty = true;
    private SiegeWall? lastSyncedWall;
    private int lastSyncedWallVersion = -1;
    private int lastSyncedArcherCount = -1;
    private ulong lastSyncedOutpostHash;
    private readonly List<int> queryScratch = new();

    internal void RebuildEnemySpatialIndex()
    {
        var grid = new PointHashGrid2d<int>(cellSize: 12.0, invalidValue: -1);
        for (int i = 0; i < Enemies.Count; i++)
        {
            var e = Enemies[i];
            if (!e.Alive) continue;
            var p = e.Pos.xy;
            if (!p.IsFinite) continue;
            grid.InsertPointUnsafe(i, p);
        }
        enemyHashGrid = grid;
        enemyQuadtree = null;
        enemyQuadtreeDirty = true;
    }

    private void EnsureEnemyQuadtree()
    {
        if (!enemyQuadtreeDirty) return;
        var boxes = new List<AxisAlignedBox2d>(Enemies.Count);
        var map = new List<int>(Enemies.Count);
        for (int i = 0; i < Enemies.Count; i++)
        {
            var e = Enemies[i];
            if (!e.Alive) continue;
            var p = e.Pos.xy;
            if (!p.IsFinite) continue;
            boxes.Add(new AxisAlignedBox2d(p, 0.25));
            map.Add(i);
        }
        enemyQuadtreeMap = map;
        enemyQuadtree = boxes.Count > 0 ? new LooseQuadtree2d(boxes, parallelBuild: false) : null;
        enemyQuadtreeDirty = false;
    }

    internal SiegeEnemy? QueryNearestEnemyInRadius(Vector2d center, double radius, Func<SiegeEnemy, bool>? filter = null)
    {
        if (enemyHashGrid == null) RebuildEnemySpatialIndex();
        var hit = enemyHashGrid!.FindNearestInRadius(
            center,
            radius,
            idx => Enemies[idx].Pos.xy.Distance(center),
            idx => !Enemies[idx].Alive || (filter != null && !filter(Enemies[idx])));
        return hit.Key >= 0 ? Enemies[hit.Key] : null;
    }

    internal List<SiegeEnemy> QueryEnemiesInRadius(Vector2d center, double radius)
    {
        if (enemyHashGrid == null || (enemyQuadtree == null && Enemies.Count > 0)) RebuildEnemySpatialIndex();
        EnsureEnemyQuadtree();
        var result = new List<SiegeEnemy>();
        if (enemyQuadtree == null) return result;
        var box = new AxisAlignedBox2d(center, radius);
        enemyQuadtree.QueryRectangle(box, queryScratch);
        var indices = new List<int>(queryScratch.Count);
        double r2 = radius * radius;
        for (int i = 0; i < queryScratch.Count; i++)
        {
            int qIdx = queryScratch[i];
            if (qIdx < 0 || qIdx >= enemyQuadtreeMap.Count) continue;
            int enemyIdx = enemyQuadtreeMap[qIdx];
            var e = Enemies[enemyIdx];
            if (e.Alive && e.Pos.xy.DistanceSquared(center) <= r2)
                indices.Add(enemyIdx);
        }
        // Sort ascending so iteration order matches list order deterministically
        indices.Sort();
        for (int i = 0; i < indices.Count; i++)
            result.Add(Enemies[indices[i]]);
        return result;
    }

    public SiegeMode Mode { get; }

    public SiegeWaveDirector(uint seed, SiegeMode mode = SiegeMode.Citadel)
    {
        Mode = mode;
        Progression = new SiegeProgression(seed, mode)
        {
            SuppressDrafts = mode is SiegeMode.Toybox or SiegeMode.SiegeWorks,
            SuppressXpLevelUps = mode == SiegeMode.SiegeWorks
        };
        rng = new Random(unchecked((int)(seed * 48611u + 97)));
        if (mode == SiegeMode.Toybox)
            StoneBudget = 90.0;
        else if (mode.IsGrandLayout())
            StoneBudget = 95.0;
        InitDistricts();
    }

    private void InitDistricts()
    {
        Districts.Clear();
        if (Mode == SiegeMode.Toybox)
        {
            Districts.Add(new SiegeDistrict { Id = 5, Name = "Zitadelle", Flank = FlankDir.North, Tier = 1, Perk = DistrictPerk.None, Center = new Vector3d(0.0, 0.0, SiegeTerrain.ToyboxKeepZ), CaptureRadius = 18.0 });
            return;
        }
        if (Mode.IsGrandLayout())
        {
            const double wr = 126.0;
            const double wz = SiegeTerrain.CommanderTier1Z;
            Districts.Add(new SiegeDistrict { Id = 1, Name = "I Nord-Steinbruch", Flank = FlankDir.North, Tier = 1, Perk = DistrictPerk.Quarry, Center = new Vector3d(0.0, wr, wz), CaptureRadius = 24.0 });
            Districts.Add(new SiegeDistrict { Id = 2, Name = "II Ost-Wasserwerk", Flank = FlankDir.East, Tier = 1, Perk = DistrictPerk.Waterworks, Center = new Vector3d(wr, 0.0, wz), CaptureRadius = 24.0 });
            Districts.Add(new SiegeDistrict { Id = 3, Name = "III Süd-Waffenkammer", Flank = FlankDir.South, Tier = 1, Perk = DistrictPerk.Armory, Center = new Vector3d(0.0, -wr, wz), CaptureRadius = 24.0 });
            Districts.Add(new SiegeDistrict { Id = 4, Name = "IV West-Gießerei", Flank = FlankDir.West, Tier = 1, Perk = DistrictPerk.Foundry, Center = new Vector3d(-wr, 0.0, wz), CaptureRadius = 24.0 });
            Districts.Add(new SiegeDistrict { Id = 5, Name = "V Hochburg", Flank = FlankDir.North, Tier = 3, Perk = DistrictPerk.None, Center = new Vector3d(0.0, 0.0, SiegeTerrain.CommanderTier3Z), CaptureRadius = 30.0 });

            // 4 Foreland Outposts across the surrounding countryside (R = 268 m, offset 24 m beside highway)
            const double orad = SiegeTerrain.CommanderOutpostRadius;
            const double oz = 4.65;
            Districts.Add(new SiegeDistrict { Id = 6, Name = "VI Nord-Sägewerk", Flank = FlankDir.North, Tier = 0, Perk = DistrictPerk.TimberMill, Center = new Vector3d(-24.0, orad, oz), CaptureRadius = 24.0 });
            Districts.Add(new SiegeDistrict { Id = 7, Name = "VII Ost-Wehrbrücke", Flank = FlankDir.East, Tier = 0, Perk = DistrictPerk.RiverWeir, Center = new Vector3d(orad, 24.0, oz), CaptureRadius = 24.0 });
            Districts.Add(new SiegeDistrict { Id = 8, Name = "VIII Süd-Wachturm", Flank = FlankDir.South, Tier = 0, Perk = DistrictPerk.WatchBeacon, Center = new Vector3d(24.0, -orad, oz), CaptureRadius = 24.0 });
            Districts.Add(new SiegeDistrict { Id = 9, Name = "IX West-Vorwerk", Flank = FlankDir.West, Tier = 0, Perk = DistrictPerk.ForwardRedoubt, Center = new Vector3d(-orad, -24.0, oz), CaptureRadius = 24.0 });
            return;
        }
        Districts.Add(new SiegeDistrict { Id = 1, Name = "I Nord-Bezirk", Flank = FlankDir.North, Tier = 1, Perk = DistrictPerk.Quarry, Center = new Vector3d(0.0, 90.0, SiegeTerrain.Tier1Z), CaptureRadius = 22.0 });
        Districts.Add(new SiegeDistrict { Id = 2, Name = "II Ost-Bezirk", Flank = FlankDir.East, Tier = 1, Perk = DistrictPerk.Waterworks, Center = new Vector3d(90.0, 0.0, SiegeTerrain.Tier1Z), CaptureRadius = 22.0 });
        Districts.Add(new SiegeDistrict { Id = 3, Name = "III Süd-Bezirk", Flank = FlankDir.South, Tier = 1, Perk = DistrictPerk.Armory, Center = new Vector3d(0.0, -90.0, SiegeTerrain.Tier1Z), CaptureRadius = 22.0 });
        Districts.Add(new SiegeDistrict { Id = 4, Name = "IV West-Bezirk", Flank = FlankDir.West, Tier = 1, Perk = DistrictPerk.Foundry, Center = new Vector3d(-90.0, 0.0, SiegeTerrain.Tier1Z), CaptureRadius = 22.0 });
        Districts.Add(new SiegeDistrict { Id = 5, Name = "V Zitadelle", Flank = FlankDir.North, Tier = 3, Perk = DistrictPerk.None, Center = new Vector3d(0.0, 0.0, SiegeTerrain.Tier3Z), CaptureRadius = 24.0 });
    }

    public void InitDefenders(SiegeTerrain terrain)
    {
        Defenders.Clear();
        if (Mode == SiegeMode.Toybox) return;
        double outerPostR = Mode.IsGrandLayout() ? 136.0 : 94.0;
        foreach (FlankDir f in Enum.GetValues<FlankDir>())
        {
            var p = SiegeTerrain.FlankUnit(f) * outerPostR;
            var pos = new Vector3d(p.x, p.y, terrain.SampleHeight(p.x, p.y));
            Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = pos, HomePos = pos });
        }
        if (Mode.IsGrandLayout())
        {
            foreach (var f in new[] { FlankDir.West, FlankDir.North })
            {
                var p = terrain.ForelandOutpostCenter(f);
                var pos = new Vector3d(p.x, p.y, terrain.SampleHeight(p.x, p.y));
                Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = pos, HomePos = pos });
            }
        }
    }

    public bool SpawnOrRallyDefender(Vector3d pos, SiegeTerrain terrain)
    {
        double lim = terrain.WorldHalfExtent - 8.0;
        var clamped = new Vector3d(
            Math.Clamp(pos.x, -lim, lim),
            Math.Clamp(pos.y, -lim, lim),
            terrain.SampleHeight(pos.x, pos.y));
        int cap = Mode.IsGrandLayout() ? 20 : MaxStaffDefenders;
        if (AliveDefenderCount < cap)
        {
            Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = clamped, HomePos = clamped });
            return true;
        }
        double rallyRadius = Mode.IsGrandLayout() ? 160.0 : 120.0;
        foreach (var d in Defenders)
            if (d.Alive && d.Pos.xy.Distance(clamped.xy) < rallyRadius) d.HomePos = clamped;
        return false;
    }

    public SiegeDistrict LaunchCounterAttack(SiegeTerrain terrain, SiegeStepEvents? events = null, SiegeDistrict? preferredTarget = null)
    {
        var target = (preferredTarget != null && preferredTarget.Owner != DistrictOwner.Defender ? preferredTarget : null)
                  ?? Districts.Where(d => !d.IsOutpost && d.Owner != DistrictOwner.Defender).OrderByDescending(d => d.Tier).FirstOrDefault()
                  ?? Districts.FirstOrDefault(d => d.Owner != DistrictOwner.Defender)
                  ?? Districts[0];
        int spawnCount = Progression.CounterAttackSpawnCount;
        int cap = Mode.IsGrandLayout() ? 20 : MaxStaffDefenders;
        double spawnR = Mode.IsGrandLayout()
            ? (target.IsOutpost ? terrain.ActiveMoatOuterR + 6.0 : target.Tier == 1 ? terrain.ActiveMidRadius + 8.0 : 30.0)
            : 24.0;
        for (int i = 0; i < spawnCount && AliveDefenderCount < cap; i++)
        {
            var u = SiegeTerrain.FlankUnit(target.Flank);
            var t = new Vector2d(-u.y, u.x);
            var sp = u * spawnR + t * ((i - (spawnCount - 1) * 0.5) * 6.0);
            var p = new Vector3d(sp.x, sp.y, terrain.SampleHeight(sp.x, sp.y));
            Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = p, HomePos = target.Center });
        }
        foreach (var d in Defenders)
        {
            if (!d.Alive) continue;
            if (Mode.IsGrandLayout())
            {
                double dr = d.Pos.xy.Length;
                // Do not pull inner-ring guards across intact outer walls into foreland outposts or vice versa
                if (target.IsOutpost && dr < terrain.ActiveOuterRadius) continue;
                if (!target.IsOutpost && dr > terrain.ActiveOuterRadius + 10.0) continue;
                if (d.Pos.xy.Distance(target.Center.xy) > 220.0 && d.HomePos.xy.Length < 60.0) continue;
            }
            d.HomePos = target.Center + new Vector3d((rng.NextDouble() - 0.5) * 10.0, (rng.NextDouble() - 0.5) * 10.0, 0);
        }
        events?.Toasts.Add($"Gegenangriff auf {target.Name}!");
        return target;
    }

    public void InitArchers(SiegeWall wall)
    {
        Archers.Clear();
        lastSyncedWall = null;
        lastSyncedWallVersion = -1;
        lastSyncedArcherCount = -1;
        lastSyncedOutpostHash = 0;
        if (Mode == SiegeMode.Toybox)
        {
            // 6 Watchtower archers atop the single outer ring + 2 Keep archers firing through breaches!
            foreach (var b in wall.Blocks.Where(b => b.IsTower).Take(6))
            {
                var c = b.Bounds.Center;
                Archers.Add(new ArcherSlot
                {
                    BlockId = b.Id, Tier = 1, Flank = b.Flank,
                    Pos = new Vector3d(c.x, c.y, b.Bounds.Max.z + 0.15),
                    Cooldown = 0.4 + rng.NextDouble() * 1.4, Active = true
                });
            }
            Archers.Add(new ArcherSlot { BlockId = -1, Tier = 3, Flank = FlankDir.North, Pos = new Vector3d(0.0, 9.0, SiegeTerrain.ToyboxKeepZ + 12.0), Cooldown = 0.6, Active = true });
            Archers.Add(new ArcherSlot { BlockId = -1, Tier = 3, Flank = FlankDir.South, Pos = new Vector3d(0.0, -9.0, SiegeTerrain.ToyboxKeepZ + 12.0), Cooldown = 1.2, Active = true });
            return;
        }
        if (Mode.IsGrandLayout())
        {
            foreach (var b in wall.Blocks.Where(b => b.IsTower))
            {
                var c = b.Bounds.Center;
                Archers.Add(new ArcherSlot
                {
                    BlockId = b.Id, Tier = b.Tier, Flank = b.Flank,
                    Pos = new Vector3d(c.x, c.y, b.Bounds.Max.z + 0.15),
                    Cooldown = 0.3 + rng.NextDouble() * 1.5, Active = true
                });
            }
            foreach (var op in Districts.Where(d => d.IsOutpost))
            {
                Archers.Add(new ArcherSlot
                {
                    BlockId = -100 - op.Id, Tier = 0, Flank = op.Flank,
                    Pos = op.Center + new Vector3d(0.0, 0.0, 8.5),
                    Cooldown = 0.5 + rng.NextDouble() * 1.2, Active = true
                });
            }
            return;
        }
        for (int tier = 1; tier <= 3; tier++)
        {
            var topBlocks = wall.Blocks.Where(b => b.Tier == tier && b.Course >= 2).ToList();
            foreach (FlankDir f in Enum.GetValues<FlankDir>())
            {
                var pick = topBlocks.Where(b => b.Flank == f).Take(1);
                foreach (var b in pick)
                {
                    var c = b.Bounds.Center;
                    Archers.Add(new ArcherSlot
                    {
                        BlockId = b.Id, Tier = tier, Flank = f,
                        Pos = new Vector3d(c.x, c.y, b.Bounds.Max.z + 0.15),
                        Cooldown = 0.4 + rng.NextDouble() * 1.6, Active = true
                    });
                }
            }
        }
    }

    public void SyncArchers(SiegeWall wall)
    {
        int wallVersion = wall.Version;
        int archerCount = Archers.Count;
        ulong outpostHash = 14695981039346656037UL;
        for (int i = 0; i < Districts.Count; i++)
        {
            var d = Districts[i];
            if (!d.IsOutpost) continue;
            outpostHash ^= (uint)d.Id;
            outpostHash *= 1099511628211UL;
            outpostHash ^= (uint)d.Owner;
            outpostHash *= 1099511628211UL;
        }
        if (ReferenceEquals(wall, lastSyncedWall)
            && wallVersion == lastSyncedWallVersion
            && archerCount == lastSyncedArcherCount
            && outpostHash == lastSyncedOutpostHash)
            return;
        lastSyncedWall = wall;
        lastSyncedWallVersion = wallVersion;
        lastSyncedArcherCount = archerCount;
        lastSyncedOutpostHash = outpostHash;

        var blocks = wall.Blocks;
        var liveIds = new HashSet<int>(blocks.Count);
        for (int i = 0; i < blocks.Count; i++)
            liveIds.Add(blocks[i].Id);
        foreach (var a in Archers)
        {
            if (a.BlockId <= -100)
            {
                int opId = -a.BlockId - 100;
                var op = Districts.FirstOrDefault(d => d.Id == opId);
                a.Active = op != null && op.Owner != DistrictOwner.Enemy;
            }
            else if (a.BlockId < 0 || liveIds.Contains(a.BlockId))
            {
                a.Active = true;
            }
            else
            {
                // When a watchtower or wall crest is notched at its foot without toppling/collapsing,
                // SiegeWall replaces its ID with a new damaged WallBlock whose upper parapet still stands.
                var standing = blocks.FirstOrDefault(b =>
                    b.Tier == a.Tier
                    && a.Pos.x >= b.Bounds.Min.x - 1.5 && a.Pos.x <= b.Bounds.Max.x + 1.5
                    && a.Pos.y >= b.Bounds.Min.y - 1.5 && a.Pos.y <= b.Bounds.Max.y + 1.5
                    && b.Bounds.Max.z >= a.Pos.z - 1.5);
                if (standing != null)
                {
                    a.BlockId = standing.Id;
                    a.Active = true;
                }
                else
                {
                    a.Active = false;
                }
            }
        }
    }

    public SiegeEnemy SpawnEnemy(EnemyKind kind, Vector3d pos, FlankDir? flank = null)
    {
        bool toy = Mode == SiegeMode.Toybox;
        bool cmd = Mode.IsGrandLayout();
        double maxHp = kind switch
        {
            EnemyKind.BossTitan => toy ? 1600.0 : cmd ? 4150.0 : 2800.0,
            EnemyKind.BossBreaker => toy ? 1100.0 : cmd ? 2550.0 : 1600.0,
            EnemyKind.BossWarlord => toy ? 950.0 : cmd ? 2250.0 : 1400.0,
            EnemyKind.SiegeTower => toy ? 480.0 : cmd ? 1040.0 : 680.0,
            EnemyKind.Breaker => cmd ? 820.0 : 540.0,
            EnemyKind.BatteringRam => toy ? 280.0 : cmd ? 550.0 : 340.0,
            EnemyKind.ShieldBearer => cmd ? 330.0 : 220.0,
            EnemyKind.WarShaman => cmd ? 220.0 : 150.0,
            EnemyKind.Sapper => cmd ? 136.0 : 95.0,
            EnemyKind.Grappler => cmd ? 95.0 : 65.0,
            EnemyKind.PowderRunner => cmd ? 76.0 : 55.0,
            _ => cmd ? 110.0 : 75.0
        };
        var e = new SiegeEnemy
        {
            Id = nextEnemyId++,
            Kind = kind,
            Flank = flank ?? SiegeTerrain.ClassifyFlank(pos.x, pos.y),
            Pos = pos,
            Hp = maxHp,
            MaxHp = maxHp,
            Alive = true,
            ActionTimer = IsBoss(kind) ? 2.5 : kind == EnemyKind.Breaker ? 2.0 : 0.6,
            SpecialTimer = kind == EnemyKind.SiegeTower ? 3.5 : kind == EnemyKind.BossWarlord ? 14.0 : 9.0,
            WalkPhase = rng.NextDouble() * Math.PI * 2.0
        };
        Enemies.Add(e);
        enemyQuadtreeDirty = true;
        enemyHashGrid = null;
        return e;
    }

    public EnemyCatapult SpawnCatapult(Vector3d pos, FlankDir flank, double initialCooldown = 2.8)
    {
        double catHp = Mode.IsGrandLayout() ? 420.0 : 260.0;
        var c = new EnemyCatapult
        {
            Id = nextCatapultId++,
            Flank = flank,
            Pos = pos,
            Hp = catHp,
            MaxHp = catHp,
            Alive = true,
            Cooldown = initialCooldown
        };
        Catapults.Add(c);
        return c;
    }

    public WaveReconInfo GetNextWaveRecon()
    {
        int nextWave = EndlessMode ? WaveNumber + 1 : Math.Min(MaxWaves, WaveNumber + 1);
        var flanks = GetWaveFlanks(nextWave);
        var roster = GetWaveRoster(nextWave);
        var threats = new List<EnemyKind>();
        if (roster.PowderRunners > 0) threats.Add(EnemyKind.PowderRunner);
        if (roster.ShieldBearers > 0) threats.Add(EnemyKind.ShieldBearer);
        if (roster.Grapplers > 0) threats.Add(EnemyKind.Grappler);
        if (roster.WarShamans > 0) threats.Add(EnemyKind.WarShaman);
        if (roster.SiegeTowers > 0) threats.Add(EnemyKind.SiegeTower);
        if (roster.Rams > 0) threats.Add(EnemyKind.BatteringRam);
        if (roster.Breakers > 0) threats.Add(EnemyKind.Breaker);
        if (threats.Count == 0) threats.Add(EnemyKind.Raider);
        int total = roster.Raiders + roster.Sappers + roster.PowderRunners + roster.ShieldBearers
                  + roster.Grapplers + roster.WarShamans + roster.SiegeTowers + roster.Rams + roster.Breakers
                  + (roster.Boss.HasValue ? 1 : 0);
        return new WaveReconInfo(nextWave, flanks, threats.ToArray(), roster.Boss, total, roster.Cats);
    }

    public void StartNextWave(SiegeTerrain terrain, SiegeWall wall, SiegeStepEvents? events = null)
    {
        if (Phase == SiegePhase.Victory || Phase == SiegePhase.Defeat) return;
        if (Phase == SiegePhase.WaveActive && AliveEnemyCount > 0) return;

        WaveNumber = EndlessMode ? WaveNumber + 1 : Math.Min(MaxWaves, WaveNumber + 1);
        Phase = SiegePhase.WaveActive;
        waveElapsed = 0.0;
        WaveRubbleSalvaged = 0.0;
        pendingPulses = Mode == SiegeMode.Toybox ? 0 : 2;
        quarryTimer = 15.0;
        timberTimer = 15.0;
        autoBastionTimer = 5.5;
        Enemies.RemoveAll(e => !e.Alive);
        Catapults.RemoveAll(c => !c.Alive);
        SyncArchers(wall);
        Progression.OnWaveStarted();

        var activeFlanks = GetWaveFlanks(WaveNumber);
        PrimaryFlank = activeFlanks[0];
        var roster = GetWaveRoster(WaveNumber);
        SpawnTacticalWave(terrain, activeFlanks, roster, isInitialWave: true);

        if (EndlessMode && WaveNumber >= 7)
        {
            var bf2 = activeFlanks[1 % activeFlanks.Length];
            SpawnEnemy(EnemyKind.BossBreaker, PickSpawnPoint(terrain, bf2, 8.0, 4.0, allowOutpostForward: false), bf2);
            if (WaveNumber >= 9)
            {
                var bf3 = activeFlanks[2 % activeFlanks.Length];
                SpawnEnemy(EnemyKind.BossWarlord, PickSpawnPoint(terrain, bf3, 8.0, 4.0, allowOutpostForward: false), bf3);
            }
        }

        string bossTag = roster.Boss.HasValue ? $" + BOSS: {BossName(roster.Boss.Value)}!" : "";
        string waveCap = EndlessMode ? $"Welle {WaveNumber} (Endlos)" : $"Welle {WaveNumber}/{MaxWaves}";
        events?.Toasts.Add($"{waveCap} — {activeFlanks.Length}-Seiten-Angriff{bossTag}");
    }

    public void ContinueEndless(SiegeTerrain terrain, SiegeWall wall, SiegeStepEvents? events = null)
    {
        if (Phase != SiegePhase.Victory) return;
        EndlessMode = true;
        Phase = SiegePhase.Build;
        StoneBudget += 70.0;
        EarthBudget = 220.0;
        Progression.QueueWaveDraft();
        events?.Toasts.Add("Endlosmodus aktiv! +70 m³ Stein · [U] Upgrade wählen");
    }

    private sealed record WaveRoster(
        int Raiders, int Sappers, int PowderRunners, int ShieldBearers,
        int Grapplers, int WarShamans, int SiegeTowers,
        int Rams, int Breakers, int Cats, EnemyKind? Boss);

    private static FlankDir[] GetWaveFlanks(int wave) => wave switch
    {
        1 => new[] { FlankDir.North, FlankDir.East },
        2 => new[] { FlankDir.East, FlankDir.West },
        3 => new[] { FlankDir.North, FlankDir.South, FlankDir.West },
        _ => new[] { FlankDir.North, FlankDir.East, FlankDir.South, FlankDir.West }
    };

    private WaveRoster GetWaveRoster(int wave)
    {
        if (Mode == SiegeMode.Toybox)
        {
            return wave switch
            {
                1 => new WaveRoster(2, 2, 0, 0, 0, 0, 0, 1, 0, 1, null),
                2 => new WaveRoster(0, 2, 2, 0, 0, 0, 1, 0, 0, 1, null),
                3 => new WaveRoster(0, 2, 0, 2, 0, 0, 1, 1, 0, 2, null),
                4 => new WaveRoster(0, 2, 2, 0, 0, 0, 0, 0, 0, 2, EnemyKind.BossBreaker),
                _ => new WaveRoster(0, 2, 2, 0, 0, 0, 1, 1, 0, 2, EnemyKind.BossTitan)
            };
        }
        if (Mode.IsGrandLayout())
        {
            if (wave > MaxWaves)
            {
                int extra = wave - MaxWaves;
                return new WaveRoster(
                    Raiders: 52 + extra * 12,
                    Sappers: 12 + extra * 2,
                    PowderRunners: 14 + extra * 2,
                    ShieldBearers: 16 + extra * 2,
                    Grapplers: 12 + extra * 2,
                    WarShamans: Math.Min(9, 5 + extra),
                    SiegeTowers: Math.Min(7, 4 + extra),
                    Rams: 4 + extra / 2,
                    Breakers: 5 + extra,
                    Cats: 6,
                    Boss: EnemyKind.BossTitan);
            }
            return wave switch
            {
                1 => new WaveRoster(20, 5, 5, 6, 0, 0, 0, 1, 1, 2, null),
                2 => new WaveRoster(28, 6, 8, 8, 5, 1, 1, 2, 2, 3, EnemyKind.BossBreaker),
                3 => new WaveRoster(38, 8, 10, 12, 8, 3, 2, 3, 3, 4, EnemyKind.BossWarlord),
                4 => new WaveRoster(48, 10, 14, 15, 11, 4, 3, 4, 5, 5, EnemyKind.BossBreaker),
                _ => new WaveRoster(58, 13, 16, 18, 13, 5, 4, 5, 6, 6, EnemyKind.BossTitan)
            };
        }
        if (wave > MaxWaves)
        {
            int extra = wave - MaxWaves;
            return new WaveRoster(
                Raiders: 40 + extra * 10,
                Sappers: 10 + extra * 2,
                PowderRunners: 12 + extra * 2,
                ShieldBearers: 12 + extra * 2,
                Grapplers: 10 + extra * 2,
                WarShamans: Math.Min(8, 4 + extra),
                SiegeTowers: Math.Min(5, 3 + extra),
                Rams: 3 + extra / 2,
                Breakers: 3 + extra,
                Cats: 4,
                Boss: EnemyKind.BossTitan);
        }
        return wave switch
        {
            1 => new WaveRoster(18, 4, 4, 4, 0, 0, 0, 1, 1, 2, null),
            2 => new WaveRoster(22, 5, 6, 6, 4, 0, 1, 1, 1, 3, EnemyKind.BossBreaker),
            3 => new WaveRoster(28, 6, 8, 8, 6, 2, 1, 2, 2, 4, EnemyKind.BossWarlord),
            4 => new WaveRoster(34, 8, 10, 10, 8, 3, 2, 2, 2, 4, EnemyKind.BossBreaker),
            _ => new WaveRoster(40, 10, 12, 12, 10, 4, 3, 3, 3, 4, EnemyKind.BossTitan)
        };
    }

    private void SpawnTacticalWave(SiegeTerrain terrain, FlankDir[] flanks, WaveRoster roster, bool isInitialWave = false)
    {
        double spreadScale = Mode == SiegeMode.Toybox ? 0.38 : Mode.IsGrandLayout() ? 1.45 : 1.0;
        bool allowOutpostForward = !isInitialWave;
        void SpawnBatch(EnemyKind kind, int count, double spreadSide, double spreadRadial)
        {
            for (int i = 0; i < count; i++)
            {
                var f = flanks[i % flanks.Length];
                var p = PickSpawnPoint(terrain, f, spreadSide * spreadScale, spreadRadial * spreadScale, allowOutpostForward);
                SpawnEnemy(kind, p, f);
            }
        }

        SpawnBatch(EnemyKind.Raider, roster.Raiders, 32.0, 22.0);
        SpawnBatch(EnemyKind.Sapper, roster.Sappers, 26.0, 14.0);
        SpawnBatch(EnemyKind.PowderRunner, roster.PowderRunners, 28.0, 16.0);
        SpawnBatch(EnemyKind.ShieldBearer, roster.ShieldBearers, 16.0, 8.0);
        SpawnBatch(EnemyKind.Grappler, roster.Grapplers, 30.0, 12.0);
        SpawnBatch(EnemyKind.WarShaman, roster.WarShamans, 14.0, 10.0);
        SpawnBatch(EnemyKind.SiegeTower, roster.SiegeTowers, 18.0, 6.0);
        SpawnBatch(EnemyKind.BatteringRam, roster.Rams, 14.0, 6.0);
        SpawnBatch(EnemyKind.Breaker, roster.Breakers, 18.0, 8.0);

        if (roster.Boss.HasValue)
        {
            var bf = flanks[0];
            var p = PickSpawnPoint(terrain, bf, spreadSide: 6.0 * spreadScale, spreadRadial: 4.0 * spreadScale, allowOutpostForward: false);
            SpawnEnemy(roster.Boss.Value, p, bf);
        }

        // Siege catapults outside the moat (up to 6 in Commander late waves)
        double catR = Mode == SiegeMode.Toybox
            ? 82.0
            : Mode.IsGrandLayout()
                ? (HasDistrictPerk(DistrictPerk.ForwardRedoubt) ? 342.0 : 288.0)
                : 168.0;
        double catSide = Mode == SiegeMode.Toybox ? 20.0 : Mode.IsGrandLayout() ? 82.0 : 44.0;
        int maxCats = Mode.IsGrandLayout() ? 6 : 4;
        for (int i = 0; i < Math.Min(roster.Cats, maxCats); i++)
        {
            var f = flanks[i % flanks.Length];
            var u = SiegeTerrain.FlankUnit(f);
            var t = new Vector2d(-u.y, u.x);
            double sideMul = i >= 4 ? 0.35 : 1.0;
            var sp = u * catR + t * ((i % 2 == 0 ? catSide : -catSide) * sideMul);
            if (Catapults.Any(c => c.Alive && c.Pos.xy.Distance(sp) < 20.0)) continue;
            double cdSpacing = Mode.IsGrandLayout() ? 0.8 : 0.9;
            SpawnCatapult(new Vector3d(sp.x, sp.y, terrain.SampleHeight(sp.x, sp.y)), f, 2.2 + i * cdSpacing);
        }
    }

    private Vector3d PickSpawnPoint(SiegeTerrain terrain, FlankDir flank, double spreadSide, double spreadRadial, bool allowOutpostForward = true)
    {
        // Forward-spawn reinforcements inside an Enemy-captured district on that flank!
        var cap = Districts.FirstOrDefault(d => d.Flank == flank && d.Tier == 1 && d.Id != 5 && d.Owner == DistrictOwner.Enemy);
        if (cap != null)
        {
            double x = cap.Center.x + (rng.NextDouble() * 2.0 - 1.0) * 14.0;
            double y = cap.Center.y + (rng.NextDouble() * 2.0 - 1.0) * 14.0;
            return new Vector3d(x, y, terrain.SampleHeight(x, y));
        }

        if (Mode.IsGrandLayout() && allowOutpostForward)
        {
            var outpostCap = Districts.FirstOrDefault(d => d.Flank == flank && d.IsOutpost && d.Owner == DistrictOwner.Enemy);
            if (outpostCap != null)
            {
                double x = outpostCap.Center.x + (rng.NextDouble() * 2.0 - 1.0) * 18.0;
                double y = outpostCap.Center.y + (rng.NextDouble() * 2.0 - 1.0) * 18.0;
                return new Vector3d(x, y, terrain.SampleHeight(x, y));
            }
        }

        var u = SiegeTerrain.FlankUnit(flank);
        var t = new Vector2d(-u.y, u.x);
        double campR = terrain.ActiveCampRadius;
        var p = u * (campR + (rng.NextDouble() - 0.5) * spreadRadial) + t * ((rng.NextDouble() * 2.0 - 1.0) * spreadSide);
        if (terrain.InReservoir(p.x, p.y))
            p = u * (Mode == SiegeMode.Toybox ? 78.0 : Mode.IsGrandLayout() ? 356.0 : 176.0);
        return new Vector3d(p.x, p.y, terrain.SampleHeight(p.x, p.y));
    }

    public void ForceBuildPhaseForSandbox()
    {
        Phase = SiegePhase.Build;
        SandboxMode = true;
    }

    public void ExposeBoss(SiegeEnemy boss, double duration, SiegeStepEvents? events = null)
    {
        if (!boss.Alive || !boss.IsBoss || boss.ExposeCooldown > 0.0) return;
        boss.ExposedTimer = duration;
        boss.ExposeCooldown = duration + 9.0;
        events?.Toasts.Add($"{BossName(boss.Kind)} ist VERWUNDBAR (×2.5)!");
    }

    public void DetonatePowderRunner(SiegeEnemy runner, bool friendlyFire, SiegeStepEvents? events = null)
    {
        if (runner.Detonated || runner.FuseWet) return;
        bool wasAlive = runner.Alive;
        runner.Detonated = true;
        runner.Alive = false;
        runner.Hp = 0;
        if (wasAlive) EnemiesDefeated++;

        const double radius = 14.0;
        double r2 = radius * radius;
        events?.PowderExplosions.Add(new PowderExplosionEvent(runner.Pos, radius, friendlyFire));

        int count = Enemies.Count;
        for (int i = 0; i < count; i++)
        {
            var other = Enemies[i];
            if (!other.Alive || other.Id == runner.Id) continue;
            if (other.Pos.xy.DistanceSquared(runner.Pos.xy) > r2) continue;
            ApplyDamageToEnemy(other, 140.0, isFf: true, isDrown: false, events);
            if (other.Kind == EnemyKind.PowderRunner && !other.FuseWet && !other.Detonated)
                DetonatePowderRunner(other, friendlyFire: true, events);
        }

        if (friendlyFire)
        {
            PowderChainExplosions++;
            StoneBudget += 8.0;
            Progression.AddXp(30, this, events);
            events?.Toasts.Add("Pulverfass-Kettenexplosion! +8 m³ Stein");
        }
    }

    public bool ApplyDamageToEnemy(SiegeEnemy e, double rawDamage, bool isFf, bool isDrown, SiegeStepEvents? events = null)
    {
        if (!e.Alive) return false;
        double dmg = e.ExposedTimer > 0.0 ? rawDamage * 2.5 : rawDamage;
        e.Hp -= dmg;
        if (e.Hp > 0) return false;

        e.Hp = 0;
        e.Alive = false;
        EnemiesDefeated++;
        if (isDrown)
        {
            e.Drowned = true;
            EnemiesDrowned++;
            floodStreakCount++;
            floodStreakTimer = 4.0;
            int streakNeed = Mode.IsGrandLayout() ? 6 : 3;
            if (floodStreakCount >= streakNeed)
            {
                floodStreakCount = 0;
                double streakStone = Mode.IsGrandLayout() ? 6.0 : 10.0;
                StoneBudget += streakStone;
                EarthBudget += 30.0;
                Progression.AddXp(30, this, events);
                events?.Toasts.Add($"Flutwelle-Serie! +{streakStone:0} m³ Stein");
            }
        }
        if (isFf) FriendlyFireKills++;
        if (e.Kind == EnemyKind.Sapper) SappersStopped++;

        if (e.IsBoss)
        {
            BossesDefeated++;
            Progression.AddXp(250, this, events);
            events?.Toasts.Add($"BOSS BESIEGT: {BossName(e.Kind)}!");
            Progression.GrantRelicFor(e.Kind, this, events);
        }
        else if (e.Kind == EnemyKind.SiegeTower)
        {
            SiegeTowersDestroyed++;
            double stStone = Mode.IsGrandLayout() ? 12.0 : 18.0;
            StoneBudget += stStone;
            Progression.AddXp(60, this, events);
            events?.Toasts.Add($"Belagerungsturm zerstört! +{stStone:0} m³ Stein");
        }
        else if (e.Kind == EnemyKind.WarShaman)
        {
            ShamansEliminated++;
            StoneBudget += Mode.IsGrandLayout() ? 6.0 : 8.0;
            Progression.AddXp(35, this, events);
            events?.Toasts.Add("Bann-Schamane ausgeschaltet!");
        }
        else
        {
            Progression.AddXp(isFf ? 22 : isDrown ? 18 : 10, this, events);
        }

        if (e.Kind == EnemyKind.PowderRunner && !isDrown && !e.FuseWet && !e.Detonated)
            DetonatePowderRunner(e, friendlyFire: true, events);

        return true;
    }

    public void ForcePhase(SiegePhase phase) => Phase = phase;

    public int ApplyFireDamageInRadius(Vector2d center, double radius, double damage, SiegeStepEvents? events = null)
    {
        int hit = 0;
        double r2 = radius * radius;
        int count = Enemies.Count;
        for (int i = 0; i < count; i++)
        {
            var e = Enemies[i];
            if (!e.Alive) continue;
            if (e.Pos.xy.DistanceSquared(center) > r2) continue;
            hit++;
            if (ApplyDamageToEnemy(e, damage, isFf: false, isDrown: false, events))
                FireKills++;
        }
        return hit;
    }

    public void LaunchSiegeWorksAssault(
        SiegeTerrain terrain,
        SiegeWall wall,
        IReadOnlyList<(Vector2d HeadXY, FlankDir Flank, EnemyKind[] Units)> groups,
        double hpMult,
        double dmgMult,
        int catapultCount,
        SiegeStepEvents? events = null)
    {
        WaveNumber++;
        Phase = SiegePhase.WaveActive;
        pendingPulses = 0;
        waveElapsed = 0.0;
        WaveRubbleSalvaged = 0.0;
        Progression.OnWaveStarted();

        // Remove fallen enemies/catapults from previous assaults so lists stay bounded over many parleys.
        Enemies.RemoveAll(e => !e.Alive);
        Catapults.RemoveAll(c => !c.Alive);

        double lim = terrain.WorldHalfExtent - 10.0;
        double minSpawnR = terrain.ActiveOuterRadius + 10.0;
        for (int gIdx = 0; gIdx < groups.Count; gIdx++)
        {
            var (headXY, flank, units) = groups[gIdx];
            var u = SiegeTerrain.FlankUnit(flank);
            var t = new Vector2d(-u.y, u.x);
            Vector2d anchor = headXY;
            if (anchor.Length < minSpawnR)
                anchor = u * minSpawnR;
            anchor = new Vector2d(Math.Clamp(anchor.x, -lim, lim), Math.Clamp(anchor.y, -lim, lim));

            for (int i = 0; i < units.Length; i++)
            {
                double spreadLat = ((i % 7) - 3) * 5.2 + (rng.NextDouble() - 0.5) * 3.0;
                double spreadBack = (i / 7) * 5.8 + rng.NextDouble() * 3.5;
                var p = anchor + t * spreadLat + u * spreadBack;
                p = new Vector2d(Math.Clamp(p.x, -lim, lim), Math.Clamp(p.y, -lim, lim));
                if (terrain.InReservoir(p.x, p.y))
                    p = u * (Mode == SiegeMode.Toybox ? 78.0 : Mode.IsGrandLayout() ? 356.0 : 176.0);
                double z = terrain.SampleHeight(p.x, p.y);
                var e = SpawnEnemy(units[i], new Vector3d(p.x, p.y, z), flank);
                if (Math.Abs(hpMult - 1.0) > 1e-6)
                {
                    e.MaxHp *= hpMult;
                    e.Hp = e.MaxHp;
                }
                e.AssaultDamageMultiplier = dmgMult;
            }
        }

        if (groups.Count > 0)
        {
            for (int c = 0; c < catapultCount; c++)
            {
                var grp = groups[c % groups.Count];
                var u = SiegeTerrain.FlankUnit(grp.Flank);
                var t = new Vector2d(-u.y, u.x);
                double r = Math.Clamp(Math.Max(grp.HeadXY.Length + 42.0, 248.0), 235.0, 320.0);
                double lat = ((c % 2 == 0) ? -1.0 : 1.0) * (18.0 + (c / 2) * 20.0);
                var cp = u * r + t * lat;
                cp = new Vector2d(Math.Clamp(cp.x, -lim, lim), Math.Clamp(cp.y, -lim, lim));
                if (terrain.InReservoir(cp.x, cp.y))
                    cp = u * (Mode == SiegeMode.Toybox ? 78.0 : Mode.IsGrandLayout() ? 356.0 : 176.0);
                SpawnCatapult(new Vector3d(cp.x, cp.y, terrain.SampleHeight(cp.x, cp.y)), grp.Flank, 3.0 + c * 1.4);
            }
        }

        enemyQuadtreeDirty = true;
        enemyHashGrid = null;
        SyncArchers(wall);
        events?.Toasts.Add($"Sturmangriff {WaveNumber} aus den Annäherungsgräben!");
    }

    public int ApplyCollapseCrush(Vector3d hitPoint, double radius, SiegeStepEvents? events = null)
    {
        int hitCount = 0;
        double r2 = radius * radius;
        int count = Enemies.Count;
        for (int i = 0; i < count; i++)
        {
            var e = Enemies[i];
            if (!e.Alive) continue;
            if (e.Pos.xy.DistanceSquared(hitPoint.xy) > r2) continue;
            hitCount++;
            double dmg = (e.IsBoss ? 420.0 : 220.0) * CrushDamageMultiplier;
            bool killed = ApplyDamageToEnemy(e, dmg, isFf: false, isDrown: false, events);
            if (killed) TotalCrushKills++;
            else if (e.IsBoss) ExposeBoss(e, 5.5, events);
        }
        if (hitCount > 0)
        {
            double crushStone = Mode.IsGrandLayout() ? 8.0 : 15.0;
            StoneBudget += crushStone;
            Progression.AddXp(45, this, events);
            events?.Toasts.Add($"Einsturz-Treffer! +{crushStone:0} m³ Stein!");
        }
        return hitCount;
    }

    public int ApplyTowerToppleCrush(Vector3d landingPoint, double radius, SiegeStepEvents? events = null, bool isPlayerTriggered = false)
    {
        int hitCount = 0;
        double r2 = radius * radius;
        int count = Enemies.Count;
        for (int i = 0; i < count; i++)
        {
            var e = Enemies[i];
            if (!e.Alive) continue;
            if (e.Pos.xy.DistanceSquared(landingPoint.xy) > r2) continue;
            hitCount++;
            double dmg = (e.IsBoss ? 600.0 : 380.0) * CrushDamageMultiplier;
            bool killed = ApplyDamageToEnemy(e, dmg, isFf: false, isDrown: false, events);
            if (killed) TotalCrushKills++;
            else if (e.IsBoss) ExposeBoss(e, 6.5, events);
        }
        if (hitCount > 0)
        {
            double bonusStone = isPlayerTriggered ? 40.0 : 25.0;
            int bonusXp = isPlayerTriggered ? 90 : 60;
            StoneBudget += bonusStone;
            Progression.AddXp(bonusXp, this, events);
            if (isPlayerTriggered)
                events?.Toasts.Add($"Falle ausgelöst! Turm begräbt {hitCount} Feind{(hitCount == 1 ? "" : "e")} (+40 m³ Stein)");
            else
                events?.Toasts.Add("Turm stürzt auf den Feind! +25 m³ Stein!");
        }
        return hitCount;
    }

    public int ApplySpillwaySurge(Vector2d breachPos, Vector2d surgeDir, double headDiff, SiegeStepEvents? events = null)
    {
        int hitCount = 0;
        var dir = surgeDir.LengthSquared > 1e-6 ? surgeDir.Normalized : new Vector2d(1.0, 0.0);
        double dmg = Math.Clamp(110.0 + headDiff * 35.0, 110.0, 240.0);
        double pushDist = Math.Clamp(10.0 + headDiff * 3.0, 10.0, 18.0);
        int count = Enemies.Count;
        for (int i = 0; i < count; i++)
        {
            var e = Enemies[i];
            if (!e.Alive) continue;
            var rel = e.Pos.xy - breachPos;
            double dist = rel.Length;
            if (dist > 22.0) continue;
            if (dist > 3.0 && rel.Dot(dir) < -2.0) continue;

            hitCount++;
            if (e.Kind == EnemyKind.PowderRunner)
                e.FuseWet = true;

            var pushed = e.Pos.xy + dir * (e.IsBoss ? pushDist * 0.45 : pushDist);
            double lim = Mode.IsGrandLayout() ? SiegeTerrain.CommanderHalfExtent - 8.0 : SiegeTerrain.HalfExtent - 8.0;
            e.Pos = new Vector3d(
                Math.Clamp(pushed.x, -lim, lim),
                Math.Clamp(pushed.y, -lim, lim),
                e.Pos.z);
            ApplyDamageToEnemy(e, dmg, isFf: false, isDrown: true, events);
        }
        if (hitCount > 0)
        {
            StoneBudget += 12.0;
            Progression.AddXp(35, this, events);
            events?.Toasts.Add($"Durchbruch-Flut! Wasserdruck fegt {hitCount} Feind{(hitCount == 1 ? "" : "e")} weg!");
        }
        else
        {
            events?.Toasts.Add("Durchbruch-Flut! Druckwelle bricht durch die Mauer!");
        }
        return hitCount;
    }

    public void ApplyDirectKeepDamage(double amount, SiegeStepEvents? events = null)
    {
        if (amount <= 0.0 || SandboxMode) return;
        KeepHp = Math.Max(0.0, KeepHp - amount * EnemyKeepDamageMultiplier);
        if (events != null) events.KeepDamaged = true;
    }

    public int ApplySplash(Vector3d center, double radius, double damage, SiegeStepEvents? events = null)
    {
        int killed = 0;
        double r2 = radius * radius;
        bool hasFoundry = HasDistrictPerk(DistrictPerk.Foundry);
        RebuildEnemySpatialIndex();
        var candidates = QueryEnemiesInRadius(center.xy, radius);
        for (int i = 0; i < candidates.Count; i++)
        {
            var e = candidates[i];
            if (!e.Alive) continue;
            if (e.Pos.DistanceSquared(center) > r2) continue;
            double falloff = 1.0 - 0.50 * (e.Pos.Distance(center) / radius);
            if (ApplyDamageToEnemy(e, damage * falloff, isFf: false, isDrown: false, events))
            {
                killed++;
                TrebuchetKills++;
            }
            else if (e.IsBoss && e.Pos.xy.Distance(center.xy) <= 16.0)
                ExposeBoss(e, hasFoundry ? 5.5 : 4.5, events);
        }
        foreach (var c in Catapults)
        {
            if (!c.Alive) continue;
            if (c.Pos.DistanceSquared(center) > (radius + 5.0) * (radius + 5.0)) continue;
            c.Hp -= damage;
            if (c.Hp <= 0) { c.Hp = 0; c.Alive = false; killed++; TrebuchetKills++; CatapultsDestroyed++; events?.Toasts.Add("Feindliches Katapult zerstört!"); }
        }
        return killed;
    }

    public void EvaluateTacticalFlanks(SiegeTerrain terrain, SiegeWater water, SiegeNavGrid nav)
    {
        double best = double.NegativeInfinity;
        FlankDir bestFlank = FlankDir.North;
        for (int fi = 0; fi < 4; fi++)
        {
            var f = (FlankDir)fi;
            var u = SiegeTerrain.FlankUnit(f);
            double score = 0.0;
            // Prefer open breaches!
            if (nav.HasBreachOnFlank(1, f, terrain)) score += 45.0;
            if (terrain.ActiveRingCount >= 3 && nav.HasBreachOnFlank(2, f, terrain)) score += 30.0;
            // Avoid deeply flooded moat bridges!
            var bridge = u * (terrain.ActiveMoatInnerR + 10.0);
            double avgWater = water.SampleDepth(bridge.x, bridge.y);
            score -= avgWater * 32.0;
            // Avoid heavily defended flanks!
            int defsOnFlank = Defenders.Count(d => d.Alive && SiegeTerrain.ClassifyFlank(d.Pos.x, d.Pos.y) == f);
            score -= defsOnFlank * 7.5;
            // Bonus if outer district or foreland outpost is already captured by enemies
            var d1 = Districts.FirstOrDefault(d => d.Tier == 1 && d.Id != 5 && d.Flank == f);
            if (d1 != null && d1.Owner == DistrictOwner.Enemy) score += 28.0;
            var op = Districts.FirstOrDefault(d => d.IsOutpost && d.Flank == f);
            if (op != null && op.Owner == DistrictOwner.Enemy) score += 14.0;

            FlankScore[fi] = score;
            if (score > best) { best = score; bestFlank = f; }
        }
        PrimaryFlank = bestFlank;
    }

    public SiegeStepEvents Step(
        double dt,
        SiegeTerrain terrain,
        SiegeWater water,
        SiegeWall wall,
        SiegeNavGrid nav,
        Vector3d keepPos,
        SiegeVisibility? visibility = null)
    {
        var events = new SiegeStepEvents();
        double clampedDt = Math.Clamp(dt, 0.0, 0.05);
        if (clampedDt <= 0 || Phase == SiegePhase.Victory || Phase == SiegePhase.Defeat)
            return events;

        floodStreakTimer = Math.Max(0.0, floodStreakTimer - clampedDt);
        if (floodStreakTimer <= 0.0) floodStreakCount = 0;

        flankEvalTimer -= clampedDt;
        if (flankEvalTimer <= 0.0)
        {
            flankEvalTimer = 1.5;
            EvaluateTacticalFlanks(terrain, water, nav);
        }

        // District Perk I Nord (Quarry): steady stone income during active waves!
        if (Phase == SiegePhase.WaveActive && HasDistrictPerk(DistrictPerk.Quarry))
        {
            quarryTimer -= clampedDt;
            if (quarryTimer <= 0.0)
            {
                quarryTimer = 15.0;
                double qGain = Mode.IsGrandLayout() ? 10.0 : 12.0;
                StoneBudget += qGain;
                events.Toasts.Add($"Steinbruch: +{qGain:0} m³ Stein");
            }
        }

        // Foreland Outpost VI Nord-Sägewerk (TimberMill): countryside timber & stone supply while defended!
        if (Phase == SiegePhase.WaveActive && HasDistrictPerk(DistrictPerk.TimberMill))
        {
            timberTimer -= clampedDt;
            if (timberTimer <= 0.0)
            {
                timberTimer = 15.0;
                StoneBudget += 6.0;
                events.Toasts.Add("Nord-Sägewerk: +6 m³ Baustein");
            }
        }

        // Upgrade: Auto-Bastions fire trebuchet boulders from High Keep corners at Bosses & Catapults!
        // (In Commander mode, SiegeCommander orchestrates all bastions + AutoBastions bonuses directly.)
        if (!Mode.IsGrandLayout() && Phase == SiegePhase.WaveActive && Progression.Has(SiegeUpgradeId.AutoBastions))
        {
            autoBastionTimer -= clampedDt;
            if (autoBastionTimer <= 0.0)
            {
                autoBastionTimer = Math.Max(2.8, 6.5 - Progression.Rank(SiegeUpgradeId.AutoBastions) * 0.9);
                Vector3d? autoTarget = ActiveBoss?.Pos;
                if (autoTarget == null)
                {
                    var cat = Catapults.FirstOrDefault(c => c.Alive);
                    if (cat != null) autoTarget = cat.Pos;
                }
                if (autoTarget != null)
                {
                    var flank = SiegeTerrain.ClassifyFlank(autoTarget.Value.x, autoTarget.Value.y);
                    var u = SiegeTerrain.FlankUnit(flank);
                    var origin = new Vector3d(u.x * 18.0, u.y * 18.0, SiegeTerrain.Tier3Z + 22.0);
                    events.AutoTrebuchetShots.Add(new EnemyShotRequest(origin, autoTarget.Value, 4.8));
                }
            }
        }

        // Tactical multi-pulse reinforcements choose the smartest / driest / weakest flank!
        if (Phase == SiegePhase.WaveActive && pendingPulses > 0)
        {
            waveElapsed += clampedDt;
            double nextTrigger = Mode.IsGrandLayout()
                ? (pendingPulses == 2 ? 18.0 : 35.0)
                : (pendingPulses == 2 ? 14.0 : 28.0);
            if (waveElapsed >= nextTrigger)
            {
                pendingPulses--;
                EvaluateTacticalFlanks(terrain, water, nav);
                var roster = GetWaveRoster(WaveNumber);
                int rCount = Math.Max(5, roster.Raiders / 4);
                int sCount = Math.Max(2, roster.Sappers / 3);
                int pCount = 2;
                int gCount = WaveNumber >= 2 ? 2 : 0;
                int shCount = WaveNumber == 1 ? 2 : 0;
                var secondary = (FlankDir)(((int)PrimaryFlank + 1) % 4);
                SpawnTacticalWave(terrain, new[] { PrimaryFlank, secondary },
                    new WaveRoster(rCount, sCount, pCount, shCount, gCount, 0, 0, 0, 0, 0, null), isInitialWave: false);
                events.Toasts.Add($"Taktische Verstärkung ({rCount + sCount + pCount + gCount + shCount}) im {FlankLabel(PrimaryFlank)}!");
            }
        }

        SyncArchers(wall);
        ffToastCooldown = Math.Max(0.0, ffToastCooldown - clampedDt);

        RebuildEnemySpatialIndex();
        StepDistricts(clampedDt, terrain, events);
        StepDefenders(clampedDt, terrain, water, nav, events);
        StepEnemies(clampedDt, terrain, water, nav, keepPos, visibility, events);
        StepEnemyCatapults(clampedDt, terrain, wall, nav, keepPos, visibility, events);
        StepArchers(clampedDt, terrain, wall, visibility, events);

        if (events.FriendlyFireHits.Count > 0 && ffToastCooldown <= 0.0)
        {
            ffToastCooldown = 2.6;
            events.Toasts.Add("Kettenstoß! Friendly Fire!");
        }

        var sanctum = Districts.FirstOrDefault(d => d.Id == 5);
        if (KeepHp <= 0 || (sanctum != null && sanctum.Owner == DistrictOwner.Enemy && !SandboxMode))
        {
            KeepHp = 0;
            Phase = SiegePhase.Defeat;
            events.Toasts.Add("Die Zitadelle ist gefallen!");
            return events;
        }

        if (Phase == SiegePhase.WaveActive && pendingPulses == 0 && AliveEnemyCount == 0 && !SandboxMode)
        {
            double baseClear = Mode.IsGrandLayout() ? 36.0 : 45.0;
            double masonClear = Mode.IsGrandLayout() ? 16.0 : 15.0;
            double bonusStone = baseClear + (Progression.Has(SiegeUpgradeId.MasterMasons) ? masonClear : 0.0);
            if (Mode == SiegeMode.SiegeWorks)
            {
                Phase = SiegePhase.Build;
                StoneBudget += bonusStone;
                EarthBudget = 180.0;
                events.Toasts.Add($"Sturmangriff {WaveNumber} abgewehrt! Herold naht...");
            }
            else if (!EndlessMode && WaveNumber >= MaxWaves)
            {
                Phase = SiegePhase.Victory;
                events.Toasts.Add("Sieg! Die 360°-Zitadelle hat alle 5 Wellen überstanden!");
            }
            else
            {
                Phase = SiegePhase.Build;
                StoneBudget += bonusStone;
                EarthBudget = 180.0;
                Progression.QueueWaveDraft();
                events.Toasts.Add($"Welle {WaveNumber} abgewehrt! +{bonusStone:0} m³ Stein · [U] Upgrade wählen");
            }
        }

        return events;
    }

    private static string FlankLabel(FlankDir f) => f switch
    {
        FlankDir.North => "Norden",
        FlankDir.East => "Osten",
        FlankDir.South => "Süden",
        _ => "Westen"
    };

    private void StepDistricts(double dt, SiegeTerrain terrain, SiegeStepEvents events)
    {
        foreach (var d in Districts)
        {
            int def = 0, ene = 0;
            double r2 = d.CaptureRadius * d.CaptureRadius;
            foreach (var sd in Defenders)
                if (sd.Alive && sd.Pos.xy.DistanceSquared(d.Center.xy) <= r2) def++;
            foreach (var e in Enemies)
                if (e.Alive && !e.Launched && e.Pos.xy.DistanceSquared(d.Center.xy) <= r2)
                    ene += e.IsBoss ? 6 : e.Kind == EnemyKind.Breaker ? 3 : 1;

            d.DefendersInside = def;
            d.EnemiesInside = ene;

            if (d.Id == 5)
            {
                CitadelEnemiesInside = ene;
                CitadelControl = d.Control;
                if (ene > 0 && Phase != SiegePhase.Defeat)
                {
                    bool entered = !CitadelUnderThreat;
                    CitadelUnderThreat = true;
                    citadelAlarmCooldown -= dt;
                    if (entered || citadelAlarmCooldown <= 0.0)
                    {
                        citadelAlarmCooldown = 3.5;
                        events.CitadelIntrusionAlarm = true;
                        if (entered)
                            events.Toasts.Add("ALARM! Feinde in der Zitadelle!");
                    }
                }
                else
                {
                    CitadelUnderThreat = false;
                    citadelAlarmCooldown = 0.0;
                    if (Mode.IsGrandLayout() && d.Control < 1.0 && def == 0)
                    {
                        d.Control = Math.Min(1.0, d.Control + 0.05 * dt);
                        d.Owner = d.Control >= 0.45 ? DistrictOwner.Defender
                                : d.Control <= -0.45 ? DistrictOwner.Enemy
                                : DistrictOwner.Contested;
                        CitadelControl = d.Control;
                    }
                }
            }

            if (def > 0 || ene > 0)
            {
                double maxRate = (Mode.IsGrandLayout() && d.Id == 5) ? 0.048 : 0.22;
                double perUnitRate = (Mode.IsGrandLayout() && d.Id == 5) ? 0.024 : 0.085;
                double delta = Math.Clamp((def - ene) * perUnitRate * dt, -maxRate * dt, maxRate * dt);
                var prevOwner = d.Owner;
                d.Control = Math.Clamp(d.Control + delta, -1.0, 1.0);
                d.Owner = d.Control >= 0.45 ? DistrictOwner.Defender
                        : d.Control <= -0.45 ? DistrictOwner.Enemy
                        : DistrictOwner.Contested;

                if (prevOwner != DistrictOwner.Enemy && d.Owner == DistrictOwner.Enemy)
                {
                    DistrictsLost++;
                    events.Toasts.Add($"{d.Name} verloren! Feind spawnt dort!");
                }
                else if (prevOwner != DistrictOwner.Defender && d.Owner == DistrictOwner.Defender)
                {
                    DistrictsRecaptured++;
                    double recapStone = Mode.IsGrandLayout() ? (d.IsOutpost ? 16.0 : 26.0) : 30.0;
                    StoneBudget += recapStone;
                    int cap = Mode.IsGrandLayout() ? 20 : MaxStaffDefenders;
                    if (!d.IsOutpost && AliveDefenderCount < cap)
                    {
                        var p = d.Center + new Vector3d(4.0, 0, 0);
                        Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = p, HomePos = p });
                    }
                    events.Toasts.Add($"{d.Name} zurückerobert! +{recapStone:0} m³ Stein!");
                }
            }
        }
    }

    private void StepDefenders(double dt, SiegeTerrain terrain, SiegeWater water, SiegeNavGrid nav, SiegeStepEvents events)
    {
        bool hasArmory = HasDistrictPerk(DistrictPerk.Armory);
        int maxCharge = hasArmory ? 4 : 3;
        double parryReach = hasArmory ? 6.2 : 5.2;
        double hornSpeedMul = Progression.Relics.StolenWarhorn ? 1.22 : 1.0;
        double chaseSpeed = (hasArmory ? 19.5 : 15.5) * hornSpeedMul;
        double returnSpeed = (hasArmory ? 17.5 : 14.5) * hornSpeedMul;
        bool hasBossParry = Progression.Has(SiegeUpgradeId.BossParryCounter);
        double launchSpeedBonus = 1.0 + Progression.Rank(SiegeUpgradeId.PinballMastery) * 0.14;
        double engageRadius = Mode.IsGrandLayout() ? 32.0 : 26.0;

        foreach (var d in Defenders)
        {
            if (!d.Alive)
                continue;

            d.ParryCooldown = Math.Max(0.0, d.ParryCooldown - dt);
            d.ParryFlashTimer = Math.Max(0.0, d.ParryFlashTimer - dt);
            d.AttackCooldown = Math.Max(0.0, d.AttackCooldown - dt);
            d.StaffSpin += dt * (4.5 + d.Charge * 2.5);

            // Engage closest live grounded enemy within post leash using PointHashGrid2d
            SiegeEnemy? target = QueryNearestEnemyInRadius(
                d.HomePos.xy,
                engageRadius,
                e => !e.Launched && !e.Scaling && Math.Abs(e.Pos.z - d.Pos.z) <= 12.0);

            if (target != null)
            {
                double dNow = d.Pos.xy.Distance(target.Pos.xy);
                var toT = (target.Pos.xy - d.Pos.xy);
                if (toT.LengthSquared > 1e-4) d.FacingYaw = Math.Atan2(toT.x, toT.y);

                if (dNow <= parryReach)
                {
                    if (d.ParryCooldown <= 0.0)
                    {
                        d.ParryCooldown = 2.4;
                        d.ParryFlashTimer = 0.45;
                        d.Charge = Math.Min(maxCharge, d.Charge + 1);
                        StaffParriesCount++;
                        events.StaffParries.Add(new StaffParryEvent(d.Pos + new Vector3d(0, 0, 2.2), d.Charge));

                        if (hasBossParry || d.Charge >= 4)
                        {
                            foreach (var b in QueryEnemiesInRadius(d.Pos.xy, 12.0))
                            {
                                if (b.IsBoss)
                                    ExposeBoss(b, 5.0, events);
                            }
                        }
                    }

                    if (d.AttackCooldown <= 0.0)
                    {
                        d.AttackCooldown = 1.45;
                        bool bossImmune = target.Kind == EnemyKind.BossWarlord && target.Hp > target.MaxHp * 0.5;
                        bool shieldResists = target.Kind == EnemyKind.ShieldBearer && d.Charge < 3;
                        if (d.Charge >= 1 && !IsHeavyUnit(target.Kind) && !bossImmune && !shieldResists)
                        {
                            int usedCharge = d.Charge;
                            d.Charge = 0;
                            var aimDir = FindLaunchDirection(target, water, terrain);
                            double speed = (22.0 + usedCharge * 5.0) * launchSpeedBonus;
                            target.Launched = true;
                            target.LaunchTime = 0.0;
                            target.LaunchStartZ = target.Pos.z;
                            target.LaunchCombo = 1;
                            target.Vel = new Vector3d(aimDir.x * speed, aimDir.y * speed, 10.5 + usedCharge * 2.5);
                            StaffLaunchesCount++;
                            events.StaffLaunches.Add(new StaffLaunchEvent(target.Pos + new Vector3d(0, 0, 2.0), target.Vel, usedCharge));
                        }
                        else
                        {
                            if (ApplyDamageToEnemy(target, (26.0 + d.Charge * 10.0) * Progression.LevelDamageMultiplier, isFf: false, isDrown: false, events))
                                DefenderMeleeKills++;
                        }
                    }
                }
                else
                {
                    var dir = toT.Normalized;
                    if (TryMoveDefender(d, dir, chaseSpeed * dt, terrain, nav))
                        d.WalkPhase += dt * 10.0;
                }
            }
            else if (d.Pos.xy.Distance(d.HomePos.xy) > 3.5)
            {
                var dir = (d.HomePos.xy - d.Pos.xy).Normalized;
                if (TryMoveDefender(d, dir, returnSpeed * dt, terrain, nav))
                {
                    d.FacingYaw = Math.Atan2(dir.x, dir.y);
                    d.WalkPhase += dt * 9.0;
                }
            }
        }
    }

    private static bool TryMoveDefender(SiegeStaffDefender d, Vector2d dir, double step, SiegeTerrain terrain, SiegeNavGrid nav)
    {
        double lim = terrain.WorldHalfExtent - 6.0;
        double nx = Math.Clamp(d.Pos.x + dir.x * step, -lim, lim);
        double ny = Math.Clamp(d.Pos.y + dir.y * step, -lim, lim);
        if (!nav.IsBlockedAt(nx, ny))
        {
            d.Pos = new Vector3d(nx, ny, terrain.SampleHeight(nx, ny));
            return true;
        }
        double sx = Math.Clamp(d.Pos.x + dir.x * step, -lim, lim);
        if (!nav.IsBlockedAt(sx, d.Pos.y))
        {
            d.Pos = new Vector3d(sx, d.Pos.y, terrain.SampleHeight(sx, d.Pos.y));
            return true;
        }
        double sy = Math.Clamp(d.Pos.y + dir.y * step, -lim, lim);
        if (!nav.IsBlockedAt(d.Pos.x, sy))
        {
            d.Pos = new Vector3d(d.Pos.x, sy, terrain.SampleHeight(d.Pos.x, sy));
            return true;
        }
        return false;
    }

    private Vector2d FindLaunchDirection(SiegeEnemy victim, SiegeWater water, SiegeTerrain terrain)
    {
        var bestDir = new Vector2d(victim.Pos.x, victim.Pos.y).LengthSquared > 1.0
            ? victim.Pos.xy.Normalized
            : new Vector2d(0, 1);
        var nearest = QueryNearestEnemyInRadius(
            victim.Pos.xy,
            38.0,
            other => other.Id != victim.Id && !other.Launched && !other.Scaling && other.Pos.xy.Distance(victim.Pos.xy) >= 4.0);
        if (nearest != null)
            bestDir = (nearest.Pos.xy - victim.Pos.xy).Normalized;
        return bestDir;
    }

    private void StepEnemies(
        double dt,
        SiegeTerrain terrain,
        SiegeWater water,
        SiegeNavGrid nav,
        Vector3d keepPos,
        SiegeVisibility? visibility,
        SiegeStepEvents events)
    {
        bool hasSpikes = Progression.Has(SiegeUpgradeId.MoatSpikes);
        int dominoCap = Progression.DominoChainCap;
        int maxDefCharge = HasDistrictPerk(DistrictPerk.Armory) ? 4 : 3;

        // Reset Warlord speed aura + WarShaman healing aura
        for (int i = 0; i < Enemies.Count; i++)
        {
            Enemies[i].WarlordBuffed = false;
            Enemies[i].ShamanHealed = false;
        }
        for (int i = 0; i < Enemies.Count; i++)
        {
            var src = Enemies[i];
            if (!src.Alive) continue;
            if (src.Kind == EnemyKind.BossWarlord)
            {
                for (int j = 0; j < Enemies.Count; j++)
                {
                    var ally = Enemies[j];
                    if (ally.Alive && ally.Pos.xy.Distance(src.Pos.xy) <= 28.0)
                        ally.WarlordBuffed = true;
                }
            }
            else if (src.Kind == EnemyKind.WarShaman)
            {
                double healPerSec = Mode.IsGrandLayout() ? 8.5 : 18.0;
                for (int j = 0; j < Enemies.Count; j++)
                {
                    var ally = Enemies[j];
                    if (!ally.Alive || ally.Pos.xy.Distance(src.Pos.xy) > 22.0) continue;
                    if (Mode.IsGrandLayout() && ally.ShamanHealed) continue; // non-stacking aura in Commander
                    ally.Hp = Math.Min(ally.MaxHp, ally.Hp + healPerSec * dt);
                    ally.ShamanHealed = true;
                    if (ally.ExposedTimer > 0.0)
                        ally.ExposedTimer = Math.Max(0.0, ally.ExposedTimer - (Mode.IsGrandLayout() ? 0.55 : 1.0) * dt);
                }
            }
        }

        double lim = terrain.WorldHalfExtent - 6.0;
        double stepKeepDamageRemaining = Mode.IsGrandLayout() ? 3.3 * dt : double.PositiveInfinity;
        var stepWallHacks = new List<Vector2d>(4);
        // Index-based loop so SiegeTower / BossWarlord spawning never invalidates enumeration
        int initialCount = Enemies.Count;
        for (int idx = 0; idx < initialCount; idx++)
        {
            var e = Enemies[idx];
            if (!e.Alive) continue;
            e.Attacking = false;
            if (e.ExposedTimer > 0.0) e.ExposedTimer = Math.Max(0.0, e.ExposedTimer - dt);
            if (e.ExposeCooldown > 0.0) e.ExposeCooldown = Math.Max(0.0, e.ExposeCooldown - dt);

            if (e.Launched)
            {
                e.LaunchTime += dt;
                var vel = e.Vel;
                vel.z -= 26.0 * dt;
                var next = e.Pos + vel * dt;
                next.x = Math.Clamp(next.x, -lim, lim);
                next.y = Math.Clamp(next.y, -lim, lim);

                // Domino friendly-fire bowling chain (deduped per target so flying raiders cannot multi-hit Bosses every frame!)
                for (int j = 0; j < initialCount; j++)
                {
                    var other = Enemies[j];
                    if (!other.Alive || other.Id == e.Id || other.Id == e.LastFfHitId || other.Launched || other.Scaling) continue;
                    if (other.Pos.xy.Distance(next.xy) <= 4.2 && Math.Abs(other.Pos.z - next.z) <= 5.5)
                    {
                        e.LastFfHitId = other.Id;
                        FriendlyFireHitsCount++;
                        int nextCombo = e.LaunchCombo + 1;
                        events.FriendlyFireHits.Add(new FriendlyFireEvent(other.Pos + new Vector3d(0, 0, 2.2), nextCombo));
                        vel.x *= 0.72; vel.y *= 0.72;

                        if (other.Kind == EnemyKind.PowderRunner && !other.FuseWet && !other.Detonated)
                        {
                            DetonatePowderRunner(other, friendlyFire: true, events);
                            continue;
                        }

                        bool killed = ApplyDamageToEnemy(other, (other.IsBoss ? 14.0 : 34.0) * Progression.LevelDamageMultiplier, isFf: true, isDrown: false, events);

                        if (nextCombo == 3 || nextCombo == 6)
                        {
                            StoneBudget += 6.0;
                            Progression.AddXp(25, this, events);
                            var nearDef = Defenders.Where(d => d.Alive).OrderBy(d => d.Pos.xy.DistanceSquared(other.Pos.xy)).FirstOrDefault();
                            if (nearDef != null) nearDef.Charge = Math.Min(maxDefCharge, nearDef.Charge + 1);
                            events.Toasts.Add($"Domino-Serie ×{nextCombo}! +6 m³ Stein");
                        }

                        if (!killed && !IsHeavyUnit(other.Kind) && other.Kind != EnemyKind.ShieldBearer && nextCombo <= dominoCap)
                        {
                            other.Launched = true; other.LaunchTime = 0.0; other.LaunchStartZ = other.Pos.z; other.LaunchCombo = nextCombo; other.LastFfHitId = 0;
                            other.Vel = new Vector3d(vel.x * 0.75, vel.y * 0.75, 9.0);
                        }
                    }
                }

                double ground = terrain.SampleHeight(next.x, next.y);
                if (next.z <= ground)
                {
                    e.Launched = false; e.Vel = Vector3d.Zero;
                    e.Pos = new Vector3d(next.x, next.y, ground);
                    double drop = e.LaunchStartZ - ground;
                    double landDepth = water.SampleDepth(next.x, next.y);
                    if (landDepth > 0.45)
                    {
                        if (e.Kind == EnemyKind.PowderRunner) e.FuseWet = true;
                        events.Splashes.Add(new SplashEvent(new Vector3d(next.x, next.y, ground + landDepth), 1.6));
                        ApplyDamageToEnemy(e, 28.0, isFf: true, isDrown: true, events);
                    }
                    else if (e.Kind == EnemyKind.PowderRunner && !e.FuseWet && !e.Detonated)
                    {
                        DetonatePowderRunner(e, friendlyFire: true, events);
                    }
                    else
                    {
                        ApplyDamageToEnemy(e, 18.0 + Math.Max(0.0, drop) * 3.5, isFf: true, isDrown: false, events);
                    }
                }
                else
                {
                    e.Pos = next; e.Vel = vel;
                }
                continue;
            }

            // Flash-flood sweeping & drowning (water extinguishes PowderRunner fuses; ShieldBearers sink faster!)
            var flowSample = water.FlowAt(e.Pos.xy);
            double depth = flowSample.Depth;
            double waterSpeed = flowSample.Velocity.Length;
            if (e.Kind == EnemyKind.PowderRunner && depth > 0.35)
                e.FuseWet = true;

            bool isInfantry = !IsHeavyUnit(e.Kind);
            if (isInfantry && !e.Scaling && (depth > 0.85 || (depth > 0.42 && waterSpeed > 1.3)))
            {
                if (!e.SweptByWater)
                    events.Splashes.Add(new SplashEvent(new Vector3d(e.Pos.x, e.Pos.y, flowSample.SurfaceZ), 1.0));
                e.SweptByWater = true; e.SweptTime += dt; e.SubmergedTime += dt;
                double push = Math.Max(3.5, waterSpeed * 3.0);
                var pushDir = waterSpeed > 0.12 ? flowSample.Velocity.Normalized : new Vector2d(1.0, 0.2).Normalized;
                double nx = Math.Clamp(e.Pos.x + pushDir.x * push * dt, -lim, lim);
                double ny = Math.Clamp(e.Pos.y + pushDir.y * push * dt, -lim, lim);
                e.Pos = new Vector3d(nx, ny, terrain.SampleHeight(nx, ny));
                double shieldSink = Mode.IsGrandLayout() ? 1.85 : 1.6;
                double drownDps = (depth > 1.3 ? 52.0 : 34.0) * (hasSpikes ? 2.0 : 1.0) * (e.Kind == EnemyKind.ShieldBearer ? shieldSink : 1.0) * DrownSpeedMultiplier;
                if (ApplyDamageToEnemy(e, drownDps * dt, isFf: false, isDrown: true, events))
                    events.Splashes.Add(new SplashEvent(new Vector3d(e.Pos.x, e.Pos.y, flowSample.SurfaceZ), 1.3));
                continue;
            }
            else e.SweptByWater = false;

            double speedMul = (depth > 0.35 && (e.Kind != EnemyKind.BossTitan || hasSpikes)) ? 0.55 : 1.0;
            if (e.ExposedTimer > 0.0 && e.IsBoss) speedMul *= 0.35;
            if (e.WarlordBuffed && !e.IsBoss) speedMul *= 1.32;
            double baseSpeed = e.Kind switch
            {
                EnemyKind.BossTitan => 8.2,
                EnemyKind.BossBreaker => 7.0,
                EnemyKind.BossWarlord => 8.6,
                EnemyKind.SiegeTower => 5.2,
                EnemyKind.Breaker => 7.4,
                EnemyKind.BatteringRam => 6.4,
                EnemyKind.ShieldBearer => 7.6,
                EnemyKind.WarShaman => 8.8,
                EnemyKind.Sapper => 9.8,
                EnemyKind.Grappler => 12.2,
                EnemyKind.PowderRunner => 14.8,
                _ => 10.6
            };
            if (Mode.IsGrandLayout() && e.Pos.xy.Length > terrain.ActiveMoatOuterR + 12.0)
                speedMul *= 1.18;
            double moveSpeed = baseSpeed * speedMul;

            // Boss Warlord special: summon 4 fresh raiders every 18s!
            if (e.Kind == EnemyKind.BossWarlord)
            {
                e.SpecialTimer -= dt;
                if (e.SpecialTimer <= 0.0 && AliveEnemyCount < 125)
                {
                    e.SpecialTimer = 18.0;
                    for (int s = 0; s < 4; s++)
                    {
                        var sp = e.Pos.xy + new Vector2d((rng.NextDouble() - 0.5) * 14.0, (rng.NextDouble() - 0.5) * 14.0);
                        SpawnEnemy(EnemyKind.Raider, new Vector3d(sp.x, sp.y, terrain.SampleHeight(sp.x, sp.y)), e.Flank);
                    }
                    events.Toasts.Add("Kriegsherr ruft Verstärkung!");
                }
            }

            // Assault central High Keep once inside Wall Sina!
            double keepHitR = Mode.IsGrandLayout() ? 22.0 : 16.0;
            if (!e.Scaling && e.Pos.xy.Distance(keepPos.xy) < keepHitR)
            {
                e.Attacking = true;
                double dps = e.Kind == EnemyKind.BossTitan ? 11.0 : e.IsBoss ? 7.5 : e.Kind == EnemyKind.Breaker ? 4.2 : 1.6;
                if (Mode.IsGrandLayout()) dps *= 0.78;
                dps *= EnemyKeepDamageMultiplier * e.AssaultDamageMultiplier;
                double dmg = Math.Min(dps * dt, stepKeepDamageRemaining);
                if (dmg > 0.0)
                {
                    stepKeepDamageRemaining -= dmg;
                    KeepHp = Math.Max(0.0, KeepHp - dmg);
                    events.KeepDamaged = true;
                }
                e.WalkPhase += dt * 7.0;
                continue;
            }

            // Enemy melee combat against nearby alive defenders
            if (!e.Scaling)
            {
                SiegeStaffDefender? nearestDef = null;
                double bestDefDist = 6.5;
                for (int j = 0; j < Defenders.Count; j++)
                {
                    var d = Defenders[j];
                    if (!d.Alive) continue;
                    if (Math.Abs(d.Pos.z - e.Pos.z) > 10.0) continue;
                    double dd = d.Pos.xy.Distance(e.Pos.xy);
                    if (dd < bestDefDist) { bestDefDist = dd; nearestDef = d; }
                }
                if (nearestDef != null)
                {
                    double meleeDps = e.Kind == EnemyKind.BossTitan ? 110.0
                        : e.IsBoss ? 75.0
                        : e.Kind == EnemyKind.Breaker ? 48.0
                        : e.Kind == EnemyKind.ShieldBearer ? 26.0
                        : (e.Kind == EnemyKind.BatteringRam || e.Kind == EnemyKind.SiegeTower) ? 24.0
                        : 18.0;
                    nearestDef.Hp -= meleeDps * e.AssaultDamageMultiplier * dt;
                    if (nearestDef.Hp <= 0.0)
                    {
                        nearestDef.Hp = 0.0;
                        nearestDef.Alive = false;
                    }
                    if (!IsHeavyUnit(e.Kind) && bestDefDist < 4.8)
                    {
                        e.Attacking = true;
                        e.WalkPhase += dt * 8.0;
                        var td = nearestDef.Pos.xy - e.Pos.xy;
                        if (td.LengthSquared > 1e-4) e.FacingYaw = Math.Atan2(td.x, td.y);
                        continue;
                    }
                }
            }

            double rNow = e.Pos.xy.Length;
            double midRingR = terrain.RingRadius(2);
            double innerRingR = terrain.RingRadius(3);
            int targetTier = terrain.Mode == SiegeMode.Toybox
                ? 1
                : (rNow > midRingR + 10.0 ? 1 : rNow > innerRingR + 10.0 ? 2 : 3);
            double ringR = terrain.RingRadius(targetTier);
            var dirIn = rNow > 0.01 ? (-e.Pos.xy).Normalized : new Vector2d(0, -1);
            var wallHitPt = (-dirIn) * ringR;
            double wallBaseZ = terrain.TierZ(targetTier);
            Vector2d flowDir = nav.SampleFlow(e.Pos.x, e.Pos.y);
            Vector2d lookAhead = e.Pos.xy + flowDir * 6.5;
            bool wallAhead = nav.IsBlockedAt(lookAhead.x, lookAhead.y);
            bool isCmd = Mode.IsGrandLayout();
            bool hasOpenPath = isCmd && nav.HasOpenPathToKeep(e.Pos.x, e.Pos.y);
            bool ringHitBlocked = rNow > ringR + 1.5 && rNow < ringR + (isCmd ? 10.5 : 13.5) && nav.IsBlockedAt(wallHitPt.x, wallHitPt.y);
            bool smasherRingBlocked = rNow > ringR + 1.5
                && rNow < ringR + (isCmd ? 9.5 : 18.0)
                && (!hasOpenPath || wallAhead)
                && nav.IsBlockedAt(wallHitPt.x, wallHitPt.y);
            Vector2d hitPt = smasherRingBlocked ? wallHitPt : lookAhead;

            // Track stalled enemies so intact walls can never trap a wave forever
            if (!e.Scaling)
            {
                if (!e.HasMoveAnchor || e.Pos.xy.Distance(e.LastMoveAnchorPos) > 2.0)
                {
                    e.LastMoveAnchorPos = e.Pos.xy;
                    e.HasMoveAnchor = true;
                    e.StuckTimer = 0.0;
                    e.WallHackCount = 0;
                }
                else
                {
                    e.StuckTimer += dt;
                }

                if (e.StuckTimer >= 8.0 && rNow >= keepHitR && !(e.Kind == EnemyKind.SiegeTower && e.BridgeDeployed))
                {
                    int hackTier = targetTier;
                    double hackR = terrain.RingRadius(hackTier);
                    var hackRadial = (e.Pos.xy / rNow) * hackR;
                    if (wallAhead || (rNow < hackR + 14.0 && nav.IsBlockedAt(hackRadial.x, hackRadial.y)))
                    {
                        var basePt = (rNow < hackR + 14.0 && nav.IsBlockedAt(hackRadial.x, hackRadial.y)) ? hackRadial : lookAhead;
                        double radShift = (e.WallHackCount % 3) switch { 0 => 0.0, 1 => -2.2, _ => 2.2 };
                        var hackPt = basePt + dirIn * radShift;
                        bool alreadyChiselingSector = false;
                        for (int h = 0; h < stepWallHacks.Count; h++)
                        {
                            if (stepWallHacks[h].DistanceSquared(hackPt) <= 7.5 * 7.5)
                            {
                                alreadyChiselingSector = true;
                                break;
                            }
                        }

                        if (!alreadyChiselingSector)
                        {
                            stepWallHacks.Add(hackPt);
                            double hackBaseZ = terrain.TierZ(hackTier);
                            if (e.Kind == EnemyKind.Sapper)
                            {
                                double zFoot = hackBaseZ + (isCmd ? 2.4 : 1.4);
                                double sweepHalf = isCmd ? 5.0 : 4.5;
                                var sStart = new Vector3d(hackPt.x - dirIn.x * sweepHalf, hackPt.y - dirIn.y * sweepHalf, zFoot);
                                var sEnd = new Vector3d(hackPt.x + dirIn.x * sweepHalf, hackPt.y + dirIn.y * sweepHalf, zFoot);
                                events.RamHits.Add(new WallImpactRequest(
                                    new Vector3d(hackPt.x, hackPt.y, zFoot),
                                    isCmd ? 4.8 : 3.0,
                                    FromBreaker: false,
                                    FromBoss: false,
                                    IsSweptTunnel: true,
                                    SweepStart: sStart,
                                    SweepEnd: sEnd,
                                    HalfWidth: isCmd ? 2.8 : 2.1,
                                    HalfHeight: isCmd ? 2.5 : 1.8));
                            }
                            else
                            {
                                events.RamHits.Add(new WallImpactRequest(
                                    new Vector3d(hackPt.x, hackPt.y, hackBaseZ + (isCmd ? 3.0 : 3.5)),
                                    isCmd ? 4.9 : 3.0,
                                    FromBreaker: false,
                                    FromBoss: false));
                            }
                            e.WallHackCount++;
                            e.StuckTimer = 0.0;
                        }
                        else
                        {
                            e.StuckTimer = 3.5 + rng.NextDouble() * 1.5;
                        }
                        e.Attacking = true;
                        e.WalkPhase += dt * 8.0;
                    }
                    else if (rNow >= hackR + 14.0 && e.Kind != EnemyKind.Sapper)
                    {
                        MoveToward(e, Vector2d.Zero, moveSpeed, dt, terrain, nav);
                        e.StuckTimer = 0.0;
                        continue;
                    }
                    else if (e.StuckTimer >= 25.0 && Mode == SiegeMode.SiegeWorks)
                    {
                        // Escape concave wall pockets/rubble depressions without teleporting through intact walls.
                        double nudge = Math.Max(moveSpeed * dt, 3.5);
                        var tangent = new Vector2d(-dirIn.y, dirIn.x);
                        Vector2d[] candidates = { dirIn, tangent, -tangent };
                        foreach (var cDir in candidates)
                        {
                            double nx = Math.Clamp(e.Pos.x + cDir.x * nudge, -lim, lim);
                            double ny = Math.Clamp(e.Pos.y + cDir.y * nudge, -lim, lim);
                            if (!nav.IsBlockedAt(nx, ny))
                            {
                                e.Pos = new Vector3d(nx, ny, terrain.SampleHeight(nx, ny));
                                e.StuckTimer = 0.0;
                                break;
                            }
                        }
                        if (e.StuckTimer == 0.0) continue;
                    }
                }
            }

            // Grappler hook-climb right over intact concentric walls!
            if (e.Kind == EnemyKind.Grappler)
            {
                if (e.Scaling)
                {
                    e.ScaleProgress += dt * 0.42;
                    double t = Math.Clamp(e.ScaleProgress, 0.0, 1.0);
                    double rad = (ringR + 6.0) * (1.0 - t) + (ringR - 8.0) * t;
                    var pt = (-dirIn) * rad;
                    double terrainZ = terrain.SampleHeight(pt.x, pt.y);
                    double arcZ = wallBaseZ + 15.5 * Math.Sin(t * Math.PI);
                    e.Pos = new Vector3d(pt.x, pt.y, Math.Max(terrainZ, arcZ));
                    e.FacingYaw = Math.Atan2(dirIn.x, dirIn.y);
                    e.WalkPhase += dt * 12.0;
                    if (e.ScaleProgress >= 1.0)
                    {
                        e.Scaling = false;
                        e.ScaleProgress = 0.0;
                        e.Pos = new Vector3d(pt.x, pt.y, terrainZ);
                    }
                    continue;
                }
                if (ringHitBlocked || wallAhead)
                {
                    e.Scaling = true;
                    e.ScaleProgress = 0.0;
                    continue;
                }
            }

            // PowderRunner suicide blast against intact masonry (if fuse is still dry!)
            if (e.Kind == EnemyKind.PowderRunner && !e.FuseWet && !e.Detonated && (ringHitBlocked || wallAhead))
            {
                events.RamHits.Add(new WallImpactRequest(
                    new Vector3d(hitPt.x, hitPt.y, wallBaseZ + (isCmd ? 3.0 : 3.5)),
                    isCmd ? 5.3 : 4.5,
                    false,
                    false));
                DetonatePowderRunner(e, friendlyFire: false, events);
                events.Toasts.Add("Pulverfass sprengt die Mauer!");
                continue;
            }

            // SiegeTower docks against intact walls and lowers its drawbridge to drop Raiders inside!
            if (e.Kind == EnemyKind.SiegeTower)
            {
                if (ringHitBlocked || wallAhead)
                {
                    e.BridgeDeployed = true;
                    e.Attacking = true;
                    e.SpecialTimer -= dt;
                    if (e.SpecialTimer <= 0.0 && AliveEnemyCount < 130)
                    {
                        e.SpecialTimer = 7.0;
                        var tangent = new Vector2d(-dirIn.y, dirIn.x);
                        for (int s = -1; s <= 1; s++)
                        {
                            var dp = (-dirIn) * (ringR - 11.0) + tangent * (s * 4.5);
                            SpawnEnemy(EnemyKind.Raider, new Vector3d(dp.x, dp.y, terrain.SampleHeight(dp.x, dp.y)), e.Flank);
                        }
                        events.Toasts.Add("Belagerungsturm entlädt Angreifer!");
                        if (isCmd)
                        {
                            e.WallHackCount++;
                            if (e.WallHackCount >= 5)
                            {
                                e.Hp = 0.0;
                                e.Alive = false;
                                EnemiesDefeated++;
                            }
                        }
                    }
                    continue;
                }
                e.BridgeDeployed = false;
            }

            // WarShaman hangs back behind injured allies or active Bosses to channel healing aura (but advances if stalled!)
            if (e.Kind == EnemyKind.WarShaman && rNow > innerRingR + 10.0 && e.StuckTimer < 6.0)
            {
                bool supporting = false;
                for (int j = 0; j < initialCount; j++)
                {
                    var ally = Enemies[j];
                    if (!ally.Alive || ally.Id == e.Id) continue;
                    if (ally.Pos.xy.Length >= rNow) continue;
                    if ((ally.IsBoss || ally.Hp < ally.MaxHp * 0.95) && ally.Pos.xy.Distance(e.Pos.xy) <= 18.0)
                    {
                        supporting = true;
                        break;
                    }
                }
                if (supporting)
                {
                    e.Attacking = true;
                    e.WalkPhase += dt * 4.0;
                    continue;
                }
            }

            // Foreland Outpost skirmish: vanguard raiders/shieldbearers passing an uncaptured Foreland Outpost secure it!
            if (Mode.IsGrandLayout() && (e.Kind == EnemyKind.Raider || e.Kind == EnemyKind.ShieldBearer) && rNow > terrain.ActiveMoatOuterR + 20.0)
            {
                var nearOutpost = Districts.FirstOrDefault(d => d.IsOutpost && d.Owner != DistrictOwner.Enemy && e.Pos.xy.Distance(d.Center.xy) <= d.CaptureRadius + 16.0);
                if (nearOutpost != null)
                {
                    if (e.Pos.xy.Distance(nearOutpost.Center.xy) < nearOutpost.CaptureRadius - 3.0)
                    {
                        e.Attacking = true;
                        e.WalkPhase += dt * 6.0;
                        continue;
                    }
                    MoveToward(e, nearOutpost.Center.xy, moveSpeed, dt, terrain, nav);
                    continue;
                }
            }

            // Tactical ward capture: Raiders, Grapplers, and ShieldBearers secure outer wards only if no direct path to Keep is open!
            if ((e.Kind == EnemyKind.Raider || e.Kind == EnemyKind.Grappler || e.Kind == EnemyKind.ShieldBearer)
                && !nav.HasOpenPathToKeep(e.Pos.x, e.Pos.y))
            {
                var uncaptured = Districts.FirstOrDefault(d => d.Tier == 1 && d.Owner != DistrictOwner.Enemy && e.Pos.xy.Distance(d.Center.xy) < d.CaptureRadius - 2.0);
                if (uncaptured != null)
                {
                    e.Attacking = true;
                    e.WalkPhase += dt * 6.0;
                    continue;
                }
            }

            // Sapper digs drainage channel at wet moat bank or flooded outer ward (capped so refilling moats never stall a wave forever)
            if (e.Kind == EnemyKind.Sapper && e.SapperDigTime < 14.0 && TryFindWetMoatBank(e.Pos.xy, water, terrain, out var bankTarget))
            {
                if (e.Pos.xy.Distance(bankTarget) < 10.0)
                {
                    e.Attacking = true; e.WalkPhase += dt * 10.0; e.ActionTimer -= dt;
                    e.SapperDigTime += dt;
                    terrain.Dig(bankTarget, 7.0, 1.4 * dt);
                    events.TerrainChanged = true;
                    if (e.ActionTimer <= 0) { e.ActionTimer = 0.6; events.SapperDigs.Add(new SapperDigEvent(new Vector3d(bankTarget.x, bankTarget.y, terrain.SampleHeight(bankTarget.x, bankTarget.y)))); }
                    continue;
                }
                e.SapperDigTime += dt * 0.25;
                MoveToward(e, bankTarget, moveSpeed, dt, terrain, nav);
                continue;
            }

            // Siege engines & Wall-Breaker Bosses punch real boolean holes into the ring wall in front of them!
            bool isWallSmasher = e.Kind == EnemyKind.BatteringRam || e.Kind == EnemyKind.Breaker || e.Kind == EnemyKind.BossBreaker || e.Kind == EnemyKind.BossTitan;
            if (isWallSmasher && (smasherRingBlocked || wallAhead))
            {
                e.Attacking = true; e.WalkPhase += dt * 5.0; e.ActionTimer -= dt;
                if (e.ActionTimer <= 0)
                {
                    e.ActionTimer = e.Kind == EnemyKind.BossTitan ? 5.8 : e.Kind == EnemyKind.BossBreaker ? 5.4 : 5.2;
                    double radius = isCmd
                        ? (e.Kind == EnemyKind.BossTitan ? 7.4 : e.Kind == EnemyKind.BossBreaker ? 6.4 : e.Kind == EnemyKind.Breaker ? 5.4 : 5.0)
                        : (e.Kind == EnemyKind.BossTitan ? 7.2 : e.Kind == EnemyKind.BossBreaker ? 5.8 : e.Kind == EnemyKind.Breaker ? 4.6 : 4.5);
                    if (e.Kind == EnemyKind.BatteringRam)
                    {
                        double zMid = wallBaseZ + (isCmd ? 2.9 : 2.8);
                        double sweepHalf = isCmd ? 5.2 : 4.5;
                        var sStart = new Vector3d(hitPt.x - dirIn.x * sweepHalf, hitPt.y - dirIn.y * sweepHalf, zMid);
                        var sEnd = new Vector3d(hitPt.x + dirIn.x * sweepHalf, hitPt.y + dirIn.y * sweepHalf, zMid);
                        events.RamHits.Add(new WallImpactRequest(
                            new Vector3d(hitPt.x, hitPt.y, zMid),
                            radius,
                            FromBreaker: false,
                            FromBoss: false,
                            IsSweptTunnel: true,
                            SweepStart: sStart,
                            SweepEnd: sEnd,
                            HalfWidth: isCmd ? 3.1 : 2.5,
                            HalfHeight: 2.8));
                    }
                    else
                    {
                        double impactZ = isCmd
                            ? wallBaseZ + 3.0
                            : wallBaseZ + (e.IsBoss ? 6.5 : 4.2);
                        events.RamHits.Add(new WallImpactRequest(
                            new Vector3d(hitPt.x, hitPt.y, impactZ),
                            radius,
                            FromBreaker: e.Kind == EnemyKind.Breaker,
                            FromBoss: e.IsBoss));
                    }
                    if (e.IsBoss)
                    {
                        events.BossSlams.Add(new BossSlamEvent(e.Pos, e.Kind == EnemyKind.BossTitan ? 24.0 : 16.0, e.Kind));
                        events.Toasts.Add($"{BossName(e.Kind)} schmettert die Mauer!");
                    }
                }
                continue;
            }

            // Continuous NavMeshPath2d funnel steering through open breaches (prioritizing heavy units & inner-ring raiders)
            bool useFunnel = Mode.IsGrandLayout()
                ? (e.IsBoss || IsHeavyUnit(e.Kind) || rNow <= terrain.ActiveMidRadius + 14.0)
                : (IsHeavyUnit(e.Kind) || rNow <= terrain.ActiveOuterRadius + 30.0);
            if (visibility != null && visibility.UsedExactVisibility2d && !e.Scaling && useFunnel && nav.HasOpenPathToKeep(e.Pos.x, e.Pos.y))
            {
                e.NavPathRefreshTimer -= dt;
                if (e.NavWaypoints == null || e.NavPathWallVersion != visibility.WallVersion || e.NavPathRefreshTimer <= 0.0)
                {
                    var path = visibility.FindContinuousPath(e.Pos.xy, keepPos.xy);
                    e.NavWaypoints = path != null ? new List<Vector2d>(path) : null;
                    e.NavWaypointIdx = path != null && path.Count > 1 ? 1 : 0;
                    e.NavPathWallVersion = visibility.WallVersion;
                    e.NavPathRefreshTimer = Mode.IsGrandLayout() ? 1.35 : 0.65;
                }
                if (e.NavWaypoints != null)
                {
                    while (e.NavWaypointIdx < e.NavWaypoints.Count - 1 && e.Pos.xy.Distance(e.NavWaypoints[e.NavWaypointIdx]) <= 2.5)
                        e.NavWaypointIdx++;
                    if (e.NavWaypointIdx < e.NavWaypoints.Count)
                    {
                        var wp = e.NavWaypoints[e.NavWaypointIdx];
                        var wpDir = wp - e.Pos.xy;
                        if (wpDir.LengthSquared > 1e-4 && water.SampleDepth(wp.x, wp.y) < 0.85)
                        {
                            var unitWp = wpDir.Normalized;
                            if (!nav.IsBlockedAt(e.Pos.x + unitWp.x * 2.0, e.Pos.y + unitWp.y * 2.0))
                                flowDir = unitWp;
                        }
                    }
                }
            }

            MoveAlongFlow(e, flowDir, moveSpeed, dt, terrain, nav);
        }
    }

    private static void MoveAlongFlow(SiegeEnemy e, Vector2d flowDir, double speed, double dt, SiegeTerrain terrain, SiegeNavGrid nav)
    {
        if (flowDir.LengthSquared < 1e-6) return;
        var dir = flowDir.Normalized;
        double lim = terrain.WorldHalfExtent - 6.0;
        double rubSlow = e.Kind != EnemyKind.Grappler && terrain.SampleRubble(e.Pos.x, e.Pos.y) > 0.45 ? 0.55 : 1.0;
        double step = speed * rubSlow * dt;
        double nx = Math.Clamp(e.Pos.x + dir.x * step, -lim, lim);
        double ny = Math.Clamp(e.Pos.y + dir.y * step, -lim, lim);

        if (!nav.IsBlockedAt(nx, ny))
        {
            e.Pos = new Vector3d(nx, ny, terrain.SampleHeight(nx, ny));
            e.FacingYaw = Math.Atan2(dir.x, dir.y);
            e.WalkPhase += dt * (e.IsBoss ? 4.2 : 8.5);
            return;
        }

        // If trapped inside a newly placed block, allow stepping toward lower approach distance or outward
        double curDist = nav.SampleApproachDistance(e.Pos.x, e.Pos.y);
        if (nav.IsBlockedAt(e.Pos.x, e.Pos.y))
        {
            double nextDist = nav.SampleApproachDistance(nx, ny);
            if (nextDist < curDist || new Vector2d(nx, ny).Length > e.Pos.xy.Length)
            {
                e.Pos = new Vector3d(nx, ny, terrain.SampleHeight(nx, ny));
                e.FacingYaw = Math.Atan2(dir.x, dir.y);
                e.WalkPhase += dt * (e.IsBoss ? 4.2 : 8.5);
            }
            return;
        }

        // Try sliding along 4 orthogonal/axis candidates to follow wall contours cleanly
        Vector2d[] candidates =
        {
            new(dir.x, 0.0),
            new(0.0, dir.y),
            new(-dir.y, dir.x),
            new(dir.y, -dir.x)
        };
        double bestDist = curDist + 1.0;
        Vector2d bestPos = default;
        Vector2d bestDir = default;
        bool found = false;
        for (int i = 0; i < candidates.Length; i++)
        {
            if (candidates[i].LengthSquared < 1e-4) continue;
            var cd = candidates[i].Normalized;
            double cx = Math.Clamp(e.Pos.x + cd.x * step, -lim, lim);
            double cy = Math.Clamp(e.Pos.y + cd.y * step, -lim, lim);
            if (nav.IsBlockedAt(cx, cy)) continue;
            double candDist = nav.SampleApproachDistance(cx, cy);
            if (candDist < bestDist)
            {
                bestDist = candDist;
                bestPos = new Vector2d(cx, cy);
                bestDir = cd;
                found = true;
            }
        }
        if (found)
        {
            e.Pos = new Vector3d(bestPos.x, bestPos.y, terrain.SampleHeight(bestPos.x, bestPos.y));
            e.FacingYaw = Math.Atan2(bestDir.x, bestDir.y);
            e.WalkPhase += dt * (e.IsBoss ? 4.2 : 8.5);
        }
    }

    private static void MoveToward(SiegeEnemy e, Vector2d goal, double speed, double dt, SiegeTerrain terrain, SiegeNavGrid nav)
    {
        var delta = goal - e.Pos.xy;
        if (delta.LengthSquared < 0.25) return;
        var dir = delta.Normalized;
        double lim = terrain.WorldHalfExtent - 6.0;
        double rubSlow = e.Kind != EnemyKind.Grappler && terrain.SampleRubble(e.Pos.x, e.Pos.y) > 0.45 ? 0.55 : 1.0;
        double nx = Math.Clamp(e.Pos.x + dir.x * speed * rubSlow * dt, -lim, lim);
        double ny = Math.Clamp(e.Pos.y + dir.y * speed * rubSlow * dt, -lim, lim);
        if (nav.IsBlockedAt(nx, ny)) return;
        e.Pos = new Vector3d(nx, ny, terrain.SampleHeight(nx, ny));
        e.FacingYaw = Math.Atan2(dir.x, dir.y);
        e.WalkPhase += dt * (e.IsBoss ? 4.2 : 8.5);
    }

    private static bool TryFindWetMoatBank(Vector2d pos, SiegeWater water, SiegeTerrain terrain, out Vector2d target)
    {
        target = Vector2d.Zero;
        double best = terrain.Mode.IsGrandLayout() ? 240.0 : 180.0;
        double maxSearch = best;
        double outerR = terrain.ActiveOuterRadius;
        double minR = Math.Max(18.0, outerR - 26.0);
        double maxR = terrain.ActiveMoatOuterR + 4.0;
        double drainR = terrain.ActiveMoatOuterR + 4.0;

        for (int cy = 4; cy < water.GridCells - 4; cy += 3)
        {
            for (int cx = 4; cx < water.GridCells - 4; cx += 3)
            {
                if (water.Depth[cx, cy] < 0.5) continue;
                var pt = new Vector2d(terrain.CellCenterCoordAt(cx), terrain.CellCenterCoordAt(cy));
                double r = pt.Length;
                bool inMoatOrFloodedWard = r >= minR && r <= maxR;
                if (!inMoatOrFloodedWard) continue;
                double d = pt.Distance(pos);
                if (d < best)
                {
                    best = d;
                    target = r < outerR + 2.0 ? pt.Normalized * (outerR + 3.0) : pt.Normalized * drainR;
                }
            }
        }
        return best < maxSearch;
    }

    private void StepEnemyCatapults(double dt, SiegeTerrain terrain, SiegeWall wall, SiegeNavGrid nav, Vector3d keepPos, SiegeVisibility? visibility, SiegeStepEvents events)
    {
        foreach (var c in Catapults)
        {
            if (!c.Alive) continue;
            c.Cooldown -= dt;
            c.AimTimer = Math.Max(0.0, c.AimTimer - dt);
            if (c.Cooldown <= 0.0)
            {
                bool isCmd = terrain.Mode.IsGrandLayout();
                c.Cooldown = (terrain.Mode == SiegeMode.Toybox ? 7.8 : isCmd ? 8.4 : 8.5)
                           + rng.NextDouble() * (isCmd ? 2.8 : 3.0);
                c.AimTimer = 2.0;

                // Double-edged sightline sword: if breaches open direct LOS straight to the High Keep, shell the Keep!
                if (visibility != null && visibility.HasLineOfSight(c.Pos.xy, keepPos.xy, cacheKey: 10000 + c.Id))
                {
                    var keepTarget = keepPos + new Vector3d(0, 0, 8.0);
                    c.CurrentTarget = keepTarget;
                    events.EnemyShots.Add(new EnemyShotRequest(c.Pos + new Vector3d(0, 0, 6.0), keepTarget, 4.4, IsDirectKeepShot: true));
                    events.Toasts.Add("Freie Sichtlinie! Feind-Katapult feuert durch die Bresche auf den Burgfried!");
                    continue;
                }

                int targetTier = terrain.Mode == SiegeMode.Toybox
                    ? 1
                    : (!nav.HasBreachOnFlank(1, c.Flank, terrain) ? 1
                        : !nav.HasBreachOnFlank(2, c.Flank, terrain) ? 2
                        : 3);
                var all = wall.Blocks;
                var cand = all.Where(b => b.Flank == c.Flank && b.Tier == targetTier && b.Course == 0).ToList();
                if (cand.Count == 0) cand = all.Where(b => b.Flank == c.Flank && b.Tier == targetTier).ToList();
                if (cand.Count == 0) cand = all.Where(b => b.Flank == c.Flank).ToList();
                if (cand.Count == 0) cand = all.ToList();
                if (cand.Count == 0) continue;

                // When outer wall is breached, prefer inner blocks visible through the breach!
                if (visibility != null && targetTier > 1)
                {
                    var visibleCand = cand.Where(b => visibility.HasLineOfSight(c.Pos.xy, b.Bounds.Center.xy, cacheKey: 10000 + c.Id)).ToList();
                    if (visibleCand.Count > 0) cand = visibleCand;
                }

                var pick = cand[rng.Next(cand.Count)];
                var target = new Vector3d(pick.Bounds.Center.x, pick.Bounds.Center.y, pick.Bounds.Min.z + (isCmd ? 3.2 : 4.0));
                c.CurrentTarget = target;
                events.EnemyShots.Add(new EnemyShotRequest(c.Pos + new Vector3d(0, 0, 6.0), target, isCmd ? 5.0 : 4.4));
            }
        }
    }

    private void StepArchers(double dt, SiegeTerrain terrain, SiegeWall wall, SiegeVisibility? visibility, SiegeStepEvents events)
    {
        bool isCmd = Mode.IsGrandLayout();
        bool hasArmory = HasDistrictPerk(DistrictPerk.Armory);
        bool hasBeacon = HasDistrictPerk(DistrictPerk.WatchBeacon);
        double baseDmg = isCmd ? (hasArmory ? 14.0 : 10.0) : (hasArmory ? 9.0 : 6.0);
        bool hasBallistas = Progression.Has(SiegeUpgradeId.SinaBallistas);
        double lvlMul = Progression.LevelDamageMultiplier;

        // Gather candidates for elevated archers whose 2D Visibility2d check is blocked by lower walls
        var overParapetRays = new List<(Vector3d From, Vector3d To)>();
        var pendingArcherChecks = new List<(ArcherSlot Archer, SiegeEnemy Candidate, int RayIdx, int EyeKey, double MaxRange)>();

        foreach (var a in Archers)
        {
            if (!a.Active) continue;
            a.Cooldown -= dt;
            if (a.Cooldown > 0.0) continue;

            // Compute exact eye point slightly outside Tier 1 outer wall or inside inner Keep/ring
            Vector2d eye = a.BlockId < 0
                ? a.Pos.xy
                : a.Tier == 1
                    ? a.Pos.xy.Normalized * (terrain.ActiveOuterRadius + (isCmd ? 7.0 : 6.5))
                    : a.Pos.xy.Normalized * Math.Max(8.0, terrain.RingRadius(a.Tier) - (isCmd ? 6.5 : 6.0));
            int eyeKey = a.BlockId < 0 ? 5000 + Math.Abs(a.BlockId) + (int)a.Flank : a.BlockId;
            bool elevated = a.Tier > 0 && a.Pos.z > terrain.TierZ(a.Tier) + 5.0;

            SiegeEnemy? target = null;
            double maxRange = hasBallistas && a.Tier == 3
                ? (isCmd ? 140.0 : 105.0)
                : terrain.Mode == SiegeMode.Toybox
                    ? 78.0
                    : isCmd
                        ? (a.Tier == 0 ? 78.0 : 88.0) * (hasBeacon ? 1.15 : 1.0)
                        : 64.0;
            double bestScore = double.NegativeInfinity;
            SiegeEnemy? blockedBestCand = null;
            double blockedBestScore = double.NegativeInfinity;

            foreach (var e in Enemies)
            {
                if (!e.Alive) continue;
                double d = e.Pos.xy.Distance(a.Pos.xy);
                if (d >= maxRange) continue;
                double prio = isCmd
                    ? (e.Kind == EnemyKind.PowderRunner && !e.FuseWet ? 42.0
                        : e.Kind == EnemyKind.Grappler ? 34.0
                        : e.Kind == EnemyKind.WarShaman ? 30.0
                        : (hasBallistas && a.Tier == 3 && (e.IsBoss || IsHeavyUnit(e.Kind))) ? 48.0
                        : e.Kind == EnemyKind.ShieldBearer ? -22.0
                        : IsHeavyUnit(e.Kind) ? -14.0
                        : 10.0) - d * 0.45
                    : -d;
                if (visibility != null && a.Tier > 0 && !visibility.HasLineOfSight(eye, e.Pos.xy, cacheKey: eyeKey))
                {
                    if (elevated && prio > blockedBestScore)
                    {
                        blockedBestScore = prio;
                        blockedBestCand = e;
                    }
                    continue;
                }
                if (prio > bestScore)
                {
                    bestScore = prio;
                    target = e;
                }
            }

            if (target != null)
            {
                FireArcherAt(a, target, eye, eyeKey, baseDmg, lvlMul, maxRange, hasBallistas, isCmd, terrain, visibility, events);
            }
            else if (blockedBestCand != null)
            {
                int rayIdx = overParapetRays.Count;
                overParapetRays.Add((a.Pos + new Vector3d(0, 0, 1.8), blockedBestCand.Pos + new Vector3d(0, 0, 2.0)));
                pendingArcherChecks.Add((a, blockedBestCand, rayIdx, eyeKey, maxRange));
            }
            else if (isCmd)
            {
                a.Cooldown = 0.28;
            }
        }

        if (overParapetRays.Count > 0)
        {
            var blocked3D = wall.BatchLineOfSightBlocked3D(overParapetRays);
            foreach (var (a, cand, rayIdx, eyeKey, checkMaxRange) in pendingArcherChecks)
            {
                if (!blocked3D[rayIdx] && cand.Alive)
                {
                    Vector2d eye = a.BlockId < 0 ? a.Pos.xy : a.Pos.xy.Normalized * Math.Max(8.0, terrain.RingRadius(a.Tier) - 6.0);
                    FireArcherAt(a, cand, eye, eyeKey, baseDmg, lvlMul, checkMaxRange, hasBallistas, isCmd, terrain, visibility, events);
                }
                else if (isCmd)
                {
                    a.Cooldown = 0.35;
                }
            }
        }
    }

    private void FireArcherAt(
        ArcherSlot a,
        SiegeEnemy target,
        Vector2d eye,
        int eyeKey,
        double baseDmg,
        double lvlMul,
        double maxRange,
        bool hasBallistas,
        bool isCmd,
        SiegeTerrain terrain,
        SiegeVisibility? visibility,
        SiegeStepEvents events)
    {
        double ComputeTargetDamage(SiegeEnemy tgt)
        {
            double d = baseDmg * lvlMul;
            bool ballistaBonus = hasBallistas && a.Tier == 3 && (tgt.IsBoss || tgt.Kind == EnemyKind.Breaker || tgt.Kind == EnemyKind.SiegeTower);
            if (ballistaBonus)
                d *= 3.2;
            else if (isCmd && (tgt.Kind == EnemyKind.SiegeTower || tgt.Kind == EnemyKind.BatteringRam || tgt.Kind == EnemyKind.Breaker))
                d *= 0.42;

            // Breach-fire murder-hole bonus when firing straight across a ring through an open breach!
            if (a.Tier > 0 && visibility != null && visibility.IsThroughBreachSightline(eye, tgt.Pos.xy, terrain, cacheKey: eyeKey))
                d *= 1.35;

            if (tgt.Kind == EnemyKind.ShieldBearer)
                d *= Math.Min(1.0, (isCmd ? 0.25 : 0.30) + ArcherShieldPierce);
            else if (QueryEnemiesInRadius(tgt.Pos.xy, 12.0).Any(s => s.Kind == EnemyKind.ShieldBearer))
                d *= Math.Min(1.0, (isCmd ? 0.55 : 0.65) + ArcherShieldPierce * 0.5);
            return d;
        }

        a.Cooldown = ((terrain.Mode == SiegeMode.Toybox ? 2.6 : isCmd ? 2.70 : 3.4) + rng.NextDouble() * (isCmd ? 0.90 : 1.0)) * ArcherCooldownScale;
        double dmg = ComputeTargetDamage(target);
        if (ApplyDamageToEnemy(target, dmg, isFf: false, isDrown: false, events))
            ArcherKills++;
        if (ArcherFlamingArrows)
            ApplyFireDamageInRadius(target.Pos.xy, 6.0, 5.0, events);
        events.Arrows.Add(new ArrowShot(a.Pos + new Vector3d(0, 0, 1.8), target.Pos + new Vector3d(0, 0, 2.0), isCmd ? 64.0 : 58.0));

        if (ArcherExtraArrows > 0)
        {
            int fired = 0;
            foreach (var extra in QueryEnemiesInRadius(target.Pos.xy, 20.0))
            {
                if (fired >= ArcherExtraArrows) break;
                if (!extra.Alive || extra.Id == target.Id) continue;
                if (extra.Pos.xy.Distance(a.Pos.xy) >= maxRange) continue;
                if (visibility != null && a.Tier > 0 && !visibility.HasLineOfSight(eye, extra.Pos.xy, cacheKey: eyeKey)) continue;
                double extraDmg = ComputeTargetDamage(extra) * 0.65;
                if (ApplyDamageToEnemy(extra, extraDmg, isFf: false, isDrown: false, events))
                    ArcherKills++;
                if (ArcherFlamingArrows)
                    ApplyFireDamageInRadius(extra.Pos.xy, 5.0, 3.5, events);
                events.Arrows.Add(new ArrowShot(a.Pos + new Vector3d(0, 0, 1.8), extra.Pos + new Vector3d(0, 0, 2.0), isCmd ? 64.0 : 58.0));
                fired++;
            }
        }
    }
}
