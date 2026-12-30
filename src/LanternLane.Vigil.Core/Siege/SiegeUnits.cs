using g3;

namespace LanternLane.Vigil.Core.Siege;

public enum SiegePhase { Build, WaveActive, Victory, Defeat }
public enum EnemyKind { Raider, Sapper, BatteringRam, Breaker }
public enum DistrictOwner { Defender, Contested, Enemy }

public sealed class SiegeDistrict
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public Vector3d Center { get; init; }
    public double CaptureRadius { get; init; } = 7.2;
    public DistrictOwner Owner { get; set; } = DistrictOwner.Defender;
    public double Control { get; set; } = 1.0; // -1.0 Enemy .. +1.0 Defender
    public int RecaptureCount { get; set; }
    public int DefendersInside { get; set; }
    public int EnemiesInside { get; set; }
    public double ReinforceTimer { get; set; } = 14.0;
}

public sealed class SiegeEnemy
{
    public int Id { get; init; }
    public EnemyKind Kind { get; init; }
    public Vector3d Pos { get; set; }
    public Vector3d Vel { get; set; }
    public double FacingYaw { get; set; }
    public double Hp { get; set; }
    public double MaxHp { get; init; }
    public bool Alive { get; set; } = true;
    public bool SweptByWater { get; set; }
    public double SweptTime { get; set; }
    public double SubmergedTime { get; set; }
    public double ActionTimer { get; set; }
    public double WalkPhase { get; set; }
    public bool Drowned { get; set; }
    public bool Attacking { get; set; }
    public double TargetX { get; init; }
    public bool Launched { get; set; }
    public double LaunchTime { get; set; }
    public double LaunchStartZ { get; set; }
    public int LaunchCombo { get; set; }
}

public sealed class SiegeStaffDefender
{
    public int Id { get; init; }
    public Vector3d Pos { get; set; }
    public Vector3d HomePos { get; set; }
    public double FacingYaw { get; set; }
    public double Hp { get; set; } = 135.0;
    public double MaxHp { get; init; } = 135.0;
    public bool Alive { get; set; } = true;
    public int Charge { get; set; }
    public double AttackCooldown { get; set; }
    public double ParryTimer { get; set; }
    public double ParryCooldown { get; set; }
    public double SpinTimer { get; set; }
    public double WalkPhase { get; set; }
    public int JabCount { get; set; }
}

public sealed class EnemyCatapult
{
    public int Id { get; init; }
    public Vector3d Pos { get; set; }
    public double Hp { get; set; }
    public double MaxHp { get; init; }
    public bool Alive { get; set; } = true;
    public double Cooldown { get; set; }
    public double Windup { get; set; }
    public Vector3d AimTarget { get; set; }
    public bool Aiming { get; set; }
}

public sealed class ArcherSlot
{
    public int BlockId { get; set; }
    public int Tier { get; init; }
    public Vector3d Pos { get; init; }
    public double Cooldown { get; set; }
    public bool Active { get; set; } = true;
}

public sealed record WallImpactRequest(Vector3d Target, double Radius, bool FromBreaker);
public sealed record EnemyShotRequest(int CatapultId, Vector3d Origin, Vector3d Target, double Radius);
public sealed record ArrowEvent(Vector3d Start, Vector3d Target);
public sealed record SapperDigEvent(Vector3d Pos);
public sealed record SplashEvent(Vector3d Pos, double Strength);
public sealed record StaffParryEvent(Vector3d Pos);
public sealed record StaffLaunchEvent(Vector3d From, Vector3d Dir, int Charge);
public sealed record FriendlyFireEvent(Vector3d Pos, int ChainCount);

public sealed class SiegeStepEvents
{
    public readonly List<WallImpactRequest> RamHits = new();
    public readonly List<EnemyShotRequest> EnemyShots = new();
    public readonly List<ArrowEvent> Arrows = new();
    public readonly List<SapperDigEvent> SapperDigs = new();
    public readonly List<SplashEvent> Splashes = new();
    public readonly List<StaffParryEvent> StaffParries = new();
    public readonly List<StaffLaunchEvent> StaffLaunches = new();
    public readonly List<FriendlyFireEvent> FriendlyFireHits = new();
    public readonly List<string> Toasts = new();
    public bool TerrainChanged;
    public bool KeepDamaged;
}

/// <summary>
/// Manages the 5-wave multi-pulse Attack-on-Titan-style siege:
/// 3 capturable/recapturable walled districts (Tal-Bezirk, Terrassenstadt, Zitadelle),
/// Colossal Siege Breakers, Battering Rams, Sappers, Raiders, flanking Catapults,
/// 18 wall-bound Archers across 3 walls, and up to 18 autonomous Kampfstab friendly-fire defenders.
/// </summary>
public sealed class SiegeWaveDirector
{
    public const int MaxWaves = 5;
    public const double StaffDefenderCost = 18.0;
    public const double CounterAttackCost = 35.0;
    public const int MaxStaffDefenders = 18;

    public SiegePhase Phase { get; private set; } = SiegePhase.Build;
    public int WaveNumber { get; private set; }
    public bool SandboxMode { get; set; }

    public double KeepHp { get; set; } = 100.0;
    public double KeepMaxHp { get; } = 100.0;
    public double StoneBudget { get; set; } = 240.0;
    public double EarthBudget { get; set; } = 140.0;

    public int EnemiesDefeated { get; private set; }
    public int EnemiesDrowned { get; private set; }
    public int SappersStopped { get; private set; }
    public int CatapultsDestroyed { get; private set; }
    public int FriendlyFireHitsCount { get; private set; }
    public int FriendlyFireKills { get; private set; }
    public int StaffLaunchesCount { get; private set; }
    public int DistrictsRecaptured { get; private set; }

    public readonly List<SiegeDistrict> Districts = new();
    public readonly List<SiegeEnemy> Enemies = new();
    public readonly List<SiegeStaffDefender> Defenders = new();
    public readonly List<EnemyCatapult> Catapults = new();
    public readonly List<ArcherSlot> Archers = new();

    private int nextEnemyId = 1;
    private int nextDefenderId = 1;
    private int nextCatapultId = 1;
    private double ffToastCooldown;
    private double waveElapsed;
    private int pendingPulses;
    private readonly uint seed;
    private Random rng;

    public SiegeWaveDirector(uint seed)
    {
        this.seed = seed;
        rng = new Random(unchecked((int)(seed * 1664525u + 1013904223u)));
        InitDistricts();
    }

    public int AliveEnemyCount => Enemies.Count(e => e.Alive) + Catapults.Count(c => c.Alive);
    public int AliveDefenderCount => Defenders.Count(d => d.Alive);

    public void InitDistricts()
    {
        Districts.Clear();
        Districts.Add(new SiegeDistrict { Id = 1, Name = "Tal-Bezirk", Center = new Vector3d(0.0, 9.0, SiegeTerrain.Tier1Z), CaptureRadius = 7.6 });
        Districts.Add(new SiegeDistrict { Id = 2, Name = "Terrassenstadt", Center = new Vector3d(0.0, -11.5, SiegeTerrain.Tier2Z), CaptureRadius = 7.2 });
        Districts.Add(new SiegeDistrict { Id = 3, Name = "Zitadelle", Center = new Vector3d(0.0, -32.0, SiegeTerrain.Tier3Z), CaptureRadius = 6.8 });
    }

    public void InitDefenders(SiegeTerrain terrain)
    {
        Defenders.Clear();
        (double x, double y)[] spots =
        {
            (-6.5, 11.2), (0.0, 10.6), (6.5, 11.2),    // 3 guarding Outer District 1
            (-5.0, -9.2), (0.0, -10.5), (5.0, -9.2),   // 3 guarding Middle District 2
            (-3.5, -29.8), (3.5, -29.8)                // 2 guarding Inner Citadel 3
        };
        foreach (var (x, y) in spots)
        {
            var pos = new Vector3d(x, y, terrain.SampleHeight(x, y));
            Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = pos, HomePos = pos });
        }
    }

    public bool SpawnOrRallyDefender(Vector3d pos, SiegeTerrain terrain)
    {
        var clamped = new Vector3d(
            Math.Clamp(pos.x, -SiegeTerrain.HalfExtent + 2.5, SiegeTerrain.HalfExtent - 2.5),
            Math.Clamp(pos.y, -SiegeTerrain.HalfExtent + 2.5, SiegeTerrain.HalfExtent - 2.5),
            terrain.SampleHeight(pos.x, pos.y));
        if (AliveDefenderCount < MaxStaffDefenders)
        {
            Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = clamped, HomePos = clamped });
            return true;
        }
        foreach (var d in Defenders)
            if (d.Alive) d.HomePos = clamped;
        return false;
    }

    /// <summary>
    /// Orders an Attack-on-Titan-style counter-attack: spawns 4 fresh Staff Defenders at the highest
    /// Defender-held district and sends ALL alive Staff Defenders to storm the target district.
    /// </summary>
    public SiegeDistrict LaunchCounterAttack(SiegeTerrain terrain, SiegeStepEvents? events = null)
    {
        var target = Districts.FirstOrDefault(d => d.Owner != DistrictOwner.Defender) ?? Districts[0];
        var staging = Districts.LastOrDefault(d => d.Owner == DistrictOwner.Defender && d.Id >= target.Id)
                      ?? Districts[2];
        for (int i = 0; i < 4 && AliveDefenderCount < MaxStaffDefenders; i++)
        {
            double x = staging.Center.x + (i - 1.5) * 2.2;
            double y = staging.Center.y + 1.8;
            var p = new Vector3d(x, y, terrain.SampleHeight(x, y));
            Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = p, HomePos = target.Center });
        }
        foreach (var d in Defenders)
            if (d.Alive) d.HomePos = target.Center + new Vector3d((rng.NextDouble() - 0.5) * 3.0, (rng.NextDouble() - 0.5) * 2.5, 0);

        events?.Toasts.Add($"Gegenangriff auf {target.Name}!");
        return target;
    }

    public void InitArchers(SiegeWall wall)
    {
        Archers.Clear();
        for (int tier = 1; tier <= 3; tier++)
        {
            var topBlocks = wall.Blocks
                .Where(b => b.Tier == tier && b.Course >= 2)
                .OrderBy(b => b.Bounds.Center.x)
                .ToList();
            int added = 0;
            foreach (var b in topBlocks)
            {
                var c = b.Bounds.Center;
                Archers.Add(new ArcherSlot
                {
                    BlockId = b.Id,
                    Tier = tier,
                    Pos = new Vector3d(c.x, c.y - 0.15, b.Bounds.Max.z + 0.05),
                    Cooldown = 0.3 + rng.NextDouble() * 1.4,
                    Active = true
                });
                if (++added >= 6) break;
            }
        }
    }

    public void SyncArchers(SiegeWall wall)
    {
        var liveIds = wall.Blocks.Select(b => b.Id).ToHashSet();
        foreach (var a in Archers)
            a.Active = liveIds.Contains(a.BlockId);
    }

    public SiegeEnemy SpawnEnemy(EnemyKind kind, Vector3d pos, double? targetX = null)
    {
        double maxHp = kind switch
        {
            EnemyKind.Breaker => 480.0,
            EnemyKind.BatteringRam => 280.0,
            EnemyKind.Sapper => 78.0,
            _ => 68.0
        };
        var e = new SiegeEnemy
        {
            Id = nextEnemyId++,
            Kind = kind,
            Pos = pos,
            FacingYaw = 0.0,
            Hp = maxHp,
            MaxHp = maxHp,
            Alive = true,
            ActionTimer = kind == EnemyKind.Breaker ? 2.0 : kind == EnemyKind.BatteringRam ? 1.8 : 0.4,
            WalkPhase = rng.NextDouble() * Math.PI * 2.0,
            TargetX = targetX ?? (rng.NextDouble() - 0.5) * 18.0
        };
        Enemies.Add(e);
        return e;
    }

    public EnemyCatapult SpawnCatapult(Vector3d pos, double initialCooldown = 2.6)
    {
        var c = new EnemyCatapult
        {
            Id = nextCatapultId++,
            Pos = pos,
            Hp = 130.0,
            MaxHp = 130.0,
            Alive = true,
            Cooldown = initialCooldown
        };
        Catapults.Add(c);
        return c;
    }

    public void StartNextWave(SiegeTerrain terrain, SiegeWall wall, SiegeStepEvents? events = null)
    {
        if (Phase == SiegePhase.Victory || Phase == SiegePhase.Defeat) return;
        if (Phase == SiegePhase.WaveActive && AliveEnemyCount > 0) return;

        WaveNumber = Math.Min(MaxWaves, WaveNumber + 1);
        Phase = SiegePhase.WaveActive;
        waveElapsed = 0.0;
        pendingPulses = 2;
        Enemies.RemoveAll(e => !e.Alive);
        Catapults.RemoveAll(c => !c.Alive);
        SyncArchers(wall);

        var (raiders, sappers, rams, breakers, cats) = GetWaveRoster(WaveNumber);
        // Initial punch spawns ~55% of infantry + all siege engines immediately for huge visual impact
        int initRaiders = (int)Math.Ceiling(raiders * 0.58);
        int initSappers = (int)Math.Ceiling(sappers * 0.6);
        SpawnSubWave(terrain, initRaiders, initSappers, rams, breakers, cats);
        events?.Toasts.Add($"Welle {WaveNumber}/{MaxWaves} — Sturmangriff!");
    }

    private static (int Raiders, int Sappers, int Rams, int Breakers, int Catapults) GetWaveRoster(int wave) => wave switch
    {
        1 => (18, 4, 1, 1, 2),
        2 => (24, 6, 2, 1, 2),
        3 => (32, 6, 2, 2, 3),
        4 => (42, 8, 2, 2, 3),
        _ => (52, 10, 3, 3, 4)
    };

    private void SpawnSubWave(SiegeTerrain terrain, int raiders, int sappers, int rams, int breakers, int cats)
    {
        // Forward-spawn reinforcements from any Enemy-captured district for real AoT pressure!
        var enemyDistrict = Districts.LastOrDefault(d => d.Owner == DistrictOwner.Enemy);
        double spawnBaseY = enemyDistrict != null ? enemyDistrict.Center.y + 1.5 : 34.8;
        double spawnSpanX = enemyDistrict != null ? 10.0 : 18.0;

        for (int i = 0; i < raiders; i++)
        {
            double x = (rng.NextDouble() * 2.0 - 1.0) * spawnSpanX;
            double y = spawnBaseY + rng.NextDouble() * 5.8;
            if (terrain.InReservoir(x, y)) x = Math.Clamp(x, -15.5, 16.0);
            SpawnEnemy(EnemyKind.Raider, new Vector3d(x, y, terrain.SampleHeight(x, y)), (rng.NextDouble() - 0.5) * 20.0);
        }

        for (int i = 0; i < sappers; i++)
        {
            double x = (i % 2 == 0 ? -9.5 : 9.5) + (rng.NextDouble() - 0.5) * 4.0;
            double y = 26.8 + rng.NextDouble() * 2.2;
            SpawnEnemy(EnemyKind.Sapper, new Vector3d(x, y, terrain.SampleHeight(x, y)));
        }

        for (int i = 0; i < rams; i++)
        {
            double x = (i - (rams - 1) * 0.5) * 7.5;
            double y = spawnBaseY - 1.0;
            SpawnEnemy(EnemyKind.BatteringRam, new Vector3d(x, y, terrain.SampleHeight(x, y)), x);
        }

        for (int i = 0; i < breakers; i++)
        {
            double x = (i - (breakers - 1) * 0.5) * 10.0 + (rng.NextDouble() - 0.5) * 2.0;
            double y = spawnBaseY - 1.2;
            SpawnEnemy(EnemyKind.Breaker, new Vector3d(x, y, terrain.SampleHeight(x, y)), x);
        }

        Vector2d[] batterySpots =
        {
            terrain.CatapultSpot,
            terrain.WestCatapultSpot,
            new(4.0, 39.5),
            new(-3.0, 36.5)
        };
        for (int i = 0; i < Math.Min(cats, batterySpots.Length); i++)
        {
            var s = batterySpots[i];
            if (Catapults.Any(c => c.Alive && c.Pos.xy.Distance(s) < 3.0)) continue;
            SpawnCatapult(new Vector3d(s.x, s.y, terrain.SampleHeight(s.x, s.y)), 2.0 + i * 1.1);
        }
    }

    public void ForceBuildPhaseForSandbox()
    {
        Phase = SiegePhase.Build;
        SandboxMode = true;
    }

    private int FrontlineWallTier()
    {
        if (Districts.Count >= 1 && Districts[0].Owner == DistrictOwner.Defender) return 1;
        if (Districts.Count >= 2 && Districts[1].Owner == DistrictOwner.Defender) return 2;
        return 3;
    }

    public int ApplySplash(Vector3d center, double radius, double damage, SiegeStepEvents? events = null)
    {
        int killed = 0;
        double r2 = radius * radius;
        foreach (var e in Enemies)
        {
            if (!e.Alive) continue;
            if (e.Pos.DistanceSquared(center) > r2) continue;
            double falloff = 1.0 - 0.55 * (e.Pos.Distance(center) / radius);
            e.Hp -= damage * falloff;
            if (e.Hp <= 0)
            {
                e.Hp = 0;
                e.Alive = false;
                killed++;
                EnemiesDefeated++;
                if (e.Kind == EnemyKind.Sapper) SappersStopped++;
            }
        }
        foreach (var c in Catapults)
        {
            if (!c.Alive) continue;
            if (c.Pos.DistanceSquared(center) > (radius + 1.4) * (radius + 1.4)) continue;
            c.Hp -= damage;
            if (c.Hp <= 0)
            {
                c.Hp = 0;
                c.Alive = false;
                killed++;
                CatapultsDestroyed++;
                events?.Toasts.Add("Feindliches Katapult zerstört!");
            }
        }
        return killed;
    }

    public SiegeStepEvents Step(
        double dt,
        SiegeTerrain terrain,
        SiegeWater water,
        SiegeWall wall,
        SiegeNavGrid nav,
        Vector3d keepPos)
    {
        var events = new SiegeStepEvents();
        double clampedDt = Math.Clamp(dt, 0.0, 0.05);
        if (clampedDt <= 0 || Phase == SiegePhase.Victory || Phase == SiegePhase.Defeat)
            return events;

        // Multi-pulse reinforcement drops during active waves
        if (Phase == SiegePhase.WaveActive && pendingPulses > 0)
        {
            waveElapsed += clampedDt;
            double nextTrigger = pendingPulses == 2 ? 12.0 : 24.0;
            if (waveElapsed >= nextTrigger)
            {
                pendingPulses--;
                var (raiders, sappers, _, _, _) = GetWaveRoster(WaveNumber);
                int rCount = Math.Max(4, raiders / 4);
                int sCount = Math.Max(1, sappers / 3);
                SpawnSubWave(terrain, rCount, sCount, rams: 0, breakers: 0, cats: 0);
                events.Toasts.Add($"Verstärkung der Angreifer ({rCount + sCount})!");
            }
        }

        SyncArchers(wall);
        ffToastCooldown = Math.Max(0.0, ffToastCooldown - clampedDt);

        StepDistricts(clampedDt, terrain, events);
        StepDefenders(clampedDt, terrain, water, nav, events);
        StepEnemies(clampedDt, terrain, water, nav, keepPos, events);
        StepEnemyCatapults(clampedDt, wall, events);
        StepArchers(clampedDt, events);

        if (events.FriendlyFireHits.Count > 0 && ffToastCooldown <= 0.0)
        {
            ffToastCooldown = 2.4;
            events.Toasts.Add("Kettenstoß! Friendly Fire!");
        }

        if (KeepHp <= 0 || (Districts.Count >= 3 && Districts[2].Owner == DistrictOwner.Enemy && !SandboxMode))
        {
            KeepHp = 0;
            Phase = SiegePhase.Defeat;
            events.Toasts.Add("Die Zitadelle ist gefallen!");
            return events;
        }

        if (Phase == SiegePhase.WaveActive && pendingPulses == 0 && AliveEnemyCount == 0 && !SandboxMode)
        {
            if (WaveNumber >= MaxWaves)
            {
                Phase = SiegePhase.Victory;
                events.Toasts.Add("Sieg! Die Zitadelle hat alle 5 Wellen überstanden!");
            }
            else
            {
                Phase = SiegePhase.Build;
                StoneBudget += 140.0;
                EarthBudget = 140.0;
                events.Toasts.Add($"Welle {WaveNumber} abgewehrt! +140 m³ Stein");
            }
        }

        return events;
    }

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
                    ene += e.Kind == EnemyKind.Breaker ? 3 : 1;

            d.DefendersInside = def;
            d.EnemiesInside = ene;

            if (def > 0 || ene > 0)
            {
                var prevOwner = d.Owner;
                double delta = (def * 1.45 - ene) * 0.055 * dt;
                d.Control = Math.Clamp(d.Control + delta, -1.0, 1.0);

                if (d.Control <= -0.98)
                    d.Owner = DistrictOwner.Enemy;
                else if (d.Control >= 0.98)
                    d.Owner = DistrictOwner.Defender;
                else
                    d.Owner = DistrictOwner.Contested;

                if (prevOwner != DistrictOwner.Enemy && d.Owner == DistrictOwner.Enemy)
                    events.Toasts.Add($"Bezirk {d.Id} ({d.Name}) gefallen!");
                else if (prevOwner != DistrictOwner.Defender && d.Owner == DistrictOwner.Defender)
                {
                    d.RecaptureCount++;
                    DistrictsRecaptured++;
                    StoneBudget += 120.0;
                    for (int i = 0; i < 2 && AliveDefenderCount < MaxStaffDefenders; i++)
                    {
                        var sp = new Vector3d(d.Center.x + (i == 0 ? -1.8 : 1.8), d.Center.y, terrain.SampleHeight(d.Center.x, d.Center.y));
                        Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = sp, HomePos = d.Center });
                    }
                    events.Toasts.Add($"Rückeroberung! {d.Name} zurückerobert (+120 m³ Stein)!");
                }
            }

            // Held district economy + District 2 auto-garrison
            if (d.Owner == DistrictOwner.Defender && Phase == SiegePhase.WaveActive)
            {
                if (d.Id == 1) StoneBudget += 2.5 * dt;
                if (d.Id == 2)
                {
                    StoneBudget += 3.5 * dt;
                    d.ReinforceTimer -= dt;
                    if (d.ReinforceTimer <= 0 && AliveDefenderCount < MaxStaffDefenders)
                    {
                        d.ReinforceTimer = 14.0;
                        var sp = new Vector3d(d.Center.x + (rng.NextDouble() - 0.5) * 3.0, d.Center.y + 1.5, terrain.SampleHeight(d.Center.x, d.Center.y));
                        Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = sp, HomePos = d.Center });
                    }
                }
            }
        }
    }

    private void StepDefenders(
        double dt,
        SiegeTerrain terrain,
        SiegeWater water,
        SiegeNavGrid nav,
        SiegeStepEvents events)
    {
        foreach (var d in Defenders)
        {
            if (!d.Alive) continue;
            d.AttackCooldown = Math.Max(0.0, d.AttackCooldown - dt);
            d.ParryTimer = Math.Max(0.0, d.ParryTimer - dt);
            d.ParryCooldown = Math.Max(0.0, d.ParryCooldown - dt);
            d.SpinTimer = Math.Max(0.0, d.SpinTimer - dt);

            if (d.ParryTimer <= 0)
            {
                foreach (var e in Enemies)
                {
                    if (!e.Alive || e.Launched || e.SweptByWater || e.Kind == EnemyKind.BatteringRam) continue;
                    if (e.Pos.xy.DistanceSquared(d.Pos.xy) <= 2.1 * 2.1)
                        d.Hp -= (e.Kind == EnemyKind.Breaker ? 14.0 : 5.5) * dt;
                }
                if (d.Hp <= 0)
                {
                    d.Hp = 0;
                    d.Alive = false;
                    continue;
                }
            }

            SiegeEnemy? target = null;
            double bestScore = double.PositiveInfinity;
            foreach (var e in Enemies)
            {
                if (!e.Alive || e.Launched || e.Kind == EnemyKind.BatteringRam) continue;
                double dist = e.Pos.xy.Distance(d.Pos.xy);
                if (dist > 28.0) continue;
                // Strongly prioritize intruders inside the walled districts
                double insideBias = e.Pos.y < SiegeTerrain.WallOuterY + 1.5 ? 0.42 : 1.0;
                double score = dist * insideBias;
                if (score < bestScore) { bestScore = score; target = e; }
            }

            if (target == null)
            {
                double distHome = d.Pos.xy.Distance(d.HomePos.xy);
                if (distHome > 1.2)
                {
                    var dir = (d.HomePos.xy - d.Pos.xy) / distHome;
                    var next = d.Pos.xy + dir * Math.Min(distHome, 5.2 * dt);
                    if (!nav.IsBlockedAt(next.x, next.y))
                    {
                        d.Pos = new Vector3d(next.x, next.y, terrain.SampleHeight(next.x, next.y));
                        d.FacingYaw = Math.Atan2(dir.x, -dir.y);
                        d.WalkPhase += dt * 8.0;
                    }
                }
                continue;
            }

            double distTarget = target.Pos.xy.Distance(d.Pos.xy);
            var toTarget = distTarget > 1e-4 ? (target.Pos.xy - d.Pos.xy) / distTarget : new Vector2d(0, 1);
            d.FacingYaw = Math.Atan2(toTarget.x, -toTarget.y);

            // Parry to charge staff (0..3)
            if (distTarget <= 2.9 && d.ParryTimer <= 0 && d.ParryCooldown <= 0)
            {
                d.ParryTimer = 0.36;
                d.ParryCooldown = 1.1;
                d.Charge = Math.Min(3, d.Charge + 1);
                events.StaffParries.Add(new StaffParryEvent(d.Pos + new Vector3d(0, 0, 1.2)));
            }

            // Charged launch: bowl into enemy clusters, off terrace cliffs, or into moat water!
            if (d.Charge >= 1 && distTarget <= 2.75 && d.AttackCooldown <= 0)
            {
                int chargeUsed = d.Charge;
                d.Charge = 0;
                d.SpinTimer = 0.44;
                d.AttackCooldown = 0.72;
                StaffLaunchesCount++;

                var launchDir = PickChaoticLaunchDir(d.Pos.xy, target, water);
                double speed = 10.5 + chargeUsed * 3.0;
                double upZ = 5.4 + chargeUsed * 1.6;
                events.StaffLaunches.Add(new StaffLaunchEvent(target.Pos + new Vector3d(0, 0, 1.0), new Vector3d(launchDir.x, launchDir.y, 0.45), chargeUsed));

                int launchedNow = 0;
                int maxLaunch = chargeUsed >= 2 ? 2 : 1;
                foreach (var victim in Enemies)
                {
                    if (!victim.Alive || victim.Launched || victim.Kind == EnemyKind.BatteringRam || victim.Kind == EnemyKind.Breaker) continue;
                    bool isPrimary = victim.Id == target.Id;
                    if (!isPrimary && (launchedNow >= maxLaunch || victim.Pos.xy.Distance(target.Pos.xy) > 2.6)) continue;
                    victim.Hp -= 12.0 + chargeUsed * 5.0;
                    if (victim.Hp <= 0)
                    {
                        victim.Hp = 0; victim.Alive = false; EnemiesDefeated++;
                        if (victim.Kind == EnemyKind.Sapper) SappersStopped++;
                        continue;
                    }
                    victim.Launched = true;
                    victim.LaunchTime = 0.0;
                    victim.LaunchStartZ = victim.Pos.z;
                    victim.LaunchCombo = 1;
                    victim.Vel = new Vector3d(launchDir.x * speed, launchDir.y * speed, upZ);
                    if (++launchedNow >= maxLaunch) break;
                }
                continue;
            }

            // Quick staff jab
            if (distTarget <= 2.5 && d.AttackCooldown <= 0)
            {
                d.AttackCooldown = 0.56;
                d.SpinTimer = 0.24;
                d.JabCount++;
                if (d.JabCount % 2 == 0) d.Charge = Math.Min(3, d.Charge + 1);
                target.Hp -= target.Kind == EnemyKind.Breaker ? 16.0 : 12.0;
                if (target.Hp <= 0)
                {
                    target.Hp = 0; target.Alive = false; EnemiesDefeated++;
                    if (target.Kind == EnemyKind.Sapper) SappersStopped++;
                }
                continue;
            }

            // Sprint fast (6.2 m/s) across tiers toward intruders
            var nextPos = d.Pos.xy + toTarget * Math.Min(distTarget, 6.2 * dt);
            nextPos.x = Math.Clamp(nextPos.x, -SiegeTerrain.HalfExtent + 1.8, SiegeTerrain.HalfExtent - 1.8);
            nextPos.y = Math.Clamp(nextPos.y, -SiegeTerrain.HalfExtent + 1.8, SiegeTerrain.HalfExtent - 1.8);
            if (!nav.IsBlockedAt(nextPos.x, nextPos.y))
            {
                d.Pos = new Vector3d(nextPos.x, nextPos.y, terrain.SampleHeight(nextPos.x, nextPos.y));
                d.WalkPhase += dt * 12.0;
            }
            else
            {
                var step = d.Pos.xy + new Vector2d(Math.Sign(toTarget.x == 0 ? 1 : toTarget.x), 0) * 5.0 * dt;
                if (!nav.IsBlockedAt(step.x, step.y))
                    d.Pos = new Vector3d(step.x, step.y, terrain.SampleHeight(step.x, step.y));
                d.WalkPhase += dt * 8.0;
            }
        }
    }

    private Vector2d PickChaoticLaunchDir(Vector2d from, SiegeEnemy primary, SiegeWater water)
    {
        Vector2d bestClusterDir = Vector2d.Zero;
        int bestScore = 0;
        foreach (var cand in Enemies)
        {
            if (!cand.Alive || cand.Id == primary.Id || cand.Launched) continue;
            var diff = cand.Pos.xy - primary.Pos.xy;
            double d = diff.Length;
            if (d < 0.5 || d > 11.5) continue;
            var dir = diff / d;
            int score = 1;
            foreach (var other in Enemies)
            {
                if (!other.Alive || other.Id == primary.Id || other.Id == cand.Id) continue;
                var od = other.Pos.xy - primary.Pos.xy;
                double proj = od.Dot(dir);
                if (proj > 0 && proj <= 12.0 && Math.Abs(od.x * dir.y - od.y * dir.x) < 2.6) score++;
            }
            if (score > bestScore) { bestScore = score; bestClusterDir = dir; }
        }
        if (bestScore > 0) return bestClusterDir;

        double bestWaterD2 = 18.0 * 18.0;
        Vector2d bestWaterDir = Vector2d.Zero;
        for (int cy = 0; cy < SiegeTerrain.Cells; cy += 3)
        {
            for (int cx = 0; cx < SiegeTerrain.Cells; cx += 3)
            {
                if (water.Depth[cx, cy] <= 0.22) continue;
                var wp = new Vector2d(SiegeTerrain.CellCenterCoord(cx), SiegeTerrain.CellCenterCoord(cy));
                double d2 = wp.DistanceSquared(from);
                if (d2 > 0.5 && d2 < bestWaterD2) { bestWaterD2 = d2; bestWaterDir = (wp - primary.Pos.xy).Normalized; }
            }
        }
        if (bestWaterDir.LengthSquared > 1e-4) return bestWaterDir;
        return new Vector2d(0.0, 1.0);
    }

    private void StepEnemies(
        double dt,
        SiegeTerrain terrain,
        SiegeWater water,
        SiegeNavGrid nav,
        Vector3d keepPos,
        SiegeStepEvents events)
    {
        int newlyDrowned = 0;
        int frontTier = FrontlineWallTier();
        double frontWallY = frontTier == 1 ? SiegeTerrain.WallOuterY : frontTier == 2 ? SiegeTerrain.WallMidY : SiegeTerrain.WallInnerY;
        bool hasPathToKeep = nav.HasBreachPathFromNorth();

        foreach (var e in Enemies)
        {
            if (!e.Alive) continue;
            e.Attacking = false;

            if (e.Launched)
            {
                e.LaunchTime += dt;
                var vel = e.Vel;
                vel.z -= 17.5 * dt;
                var next = e.Pos + vel * dt;
                next.x = Math.Clamp(next.x, -SiegeTerrain.HalfExtent + 1.5, SiegeTerrain.HalfExtent - 1.5);
                next.y = Math.Clamp(next.y, -SiegeTerrain.HalfExtent + 1.5, SiegeTerrain.HalfExtent - 1.5);
                if (!double.IsFinite(next.x) || !double.IsFinite(next.y) || !double.IsFinite(next.z))
                {
                    e.Launched = false; e.Vel = Vector3d.Zero; continue;
                }

                // Domino friendly-fire collision (capped velocity damping so one throw bowls realistically!)
                foreach (var other in Enemies)
                {
                    if (!other.Alive || other.Id == e.Id || other.Launched) continue;
                    if (other.Pos.xy.Distance(next.xy) <= 1.55 && Math.Abs(other.Pos.z - next.z) <= 2.0)
                    {
                        other.Hp -= 28.0;
                        FriendlyFireHitsCount++;
                        int nextCombo = e.LaunchCombo + 1;
                        events.FriendlyFireHits.Add(new FriendlyFireEvent(other.Pos + new Vector3d(0, 0, 1.0), nextCombo));
                        vel.x *= 0.72; vel.y *= 0.72;
                        if (other.Hp <= 0)
                        {
                            other.Hp = 0; other.Alive = false; FriendlyFireKills++; EnemiesDefeated++;
                            if (other.Kind == EnemyKind.Sapper) SappersStopped++;
                        }
                        else if (other.Kind != EnemyKind.BatteringRam && other.Kind != EnemyKind.Breaker && nextCombo <= 4)
                        {
                            other.Launched = true; other.LaunchTime = 0.0; other.LaunchStartZ = other.Pos.z; other.LaunchCombo = nextCombo;
                            other.Vel = new Vector3d(vel.x * 0.75, vel.y * 0.75, 4.1);
                        }
                    }
                }

                if (nav.IsBlockedAt(next.x, next.y) && next.z < SiegeTerrain.Tier3Z + 7.0)
                {
                    vel.x *= -0.42; vel.y *= -0.42;
                    next.x = e.Pos.x; next.y = e.Pos.y;
                    e.Hp -= 18.0;
                    if (e.Hp <= 0) { e.Hp = 0; e.Alive = false; FriendlyFireKills++; EnemiesDefeated++; continue; }
                }

                double ground = terrain.SampleHeight(next.x, next.y);
                if (next.z <= ground)
                {
                    double drop = e.LaunchStartZ - ground;
                    e.Launched = false; e.Vel = Vector3d.Zero;
                    e.Pos = new Vector3d(next.x, next.y, ground);

                    // Vertical cliff-throw slam shockwave!
                    if (drop > 3.0)
                    {
                        int slammed = 0;
                        foreach (var other in Enemies)
                        {
                            if (!other.Alive || other.Id == e.Id || slammed >= 4) continue;
                            if (other.Pos.xy.Distance(next.xy) <= 2.8)
                            {
                                other.Hp -= 30.0;
                                FriendlyFireHitsCount++;
                                events.FriendlyFireHits.Add(new FriendlyFireEvent(other.Pos + new Vector3d(0, 0, 1.0), 2));
                                slammed++;
                                if (other.Hp <= 0) { other.Hp = 0; other.Alive = false; FriendlyFireKills++; EnemiesDefeated++; }
                            }
                        }
                        if (slammed > 0) events.Toasts.Add("Sturz-Kettenstoß!");
                    }

                    double landDepth = water.SampleDepth(next.x, next.y);
                    if (landDepth > 0.25)
                    {
                        events.Splashes.Add(new SplashEvent(new Vector3d(next.x, next.y, ground + landDepth), 1.3));
                        e.SweptByWater = true; e.Hp -= 22.0;
                        if (e.Hp <= 0) { e.Hp = 0; e.Alive = false; e.Drowned = true; newlyDrowned++; EnemiesDrowned++; FriendlyFireKills++; EnemiesDefeated++; }
                    }
                    else
                    {
                        e.Hp -= 14.0 + Math.Max(0.0, drop) * 4.0;
                        if (e.Hp <= 0) { e.Hp = 0; e.Alive = false; FriendlyFireKills++; EnemiesDefeated++; }
                    }
                }
                else
                {
                    e.Pos = next; e.Vel = vel;
                }
                continue;
            }

            var flowSample = water.FlowAt(e.Pos.xy);
            double depth = flowSample.Depth;
            var waterVel = flowSample.Velocity;
            double waterSpeed = waterVel.Length;
            bool isInfantry = e.Kind != EnemyKind.BatteringRam && e.Kind != EnemyKind.Breaker;
            double speedMul = depth > 0.25 ? (isInfantry ? 0.42 : 0.62) : 1.0;

            if (isInfantry && (depth > 0.65 || (depth > 0.30 && waterSpeed > 0.90)))
            {
                if (!e.SweptByWater)
                    events.Splashes.Add(new SplashEvent(new Vector3d(e.Pos.x, e.Pos.y, flowSample.SurfaceZ), 0.75));
                e.SweptByWater = true; e.SweptTime += dt; e.SubmergedTime += dt;
                double push = Math.Max(1.0, waterSpeed * 2.5);
                var pushDir = waterSpeed > 0.08 ? waterVel.Normalized : new Vector2d(1.0, -0.3).Normalized;
                e.Pos = new Vector3d(
                    Math.Clamp(e.Pos.x + pushDir.x * push * dt, -SiegeTerrain.HalfExtent + 1.5, SiegeTerrain.HalfExtent - 1.5),
                    Math.Clamp(e.Pos.y + pushDir.y * push * dt, -SiegeTerrain.HalfExtent + 1.5, SiegeTerrain.HalfExtent - 1.5),
                    terrain.SampleHeight(e.Pos.x, e.Pos.y));
                e.Hp -= (depth > 0.95 ? 50.0 : 34.0) * dt;
                if (e.Hp <= 0)
                {
                    e.Hp = 0; e.Alive = false; e.Drowned = true; newlyDrowned++; EnemiesDrowned++; EnemiesDefeated++;
                    if (e.Kind == EnemyKind.Sapper) SappersStopped++;
                    events.Splashes.Add(new SplashEvent(new Vector3d(e.Pos.x, e.Pos.y, flowSample.SurfaceZ), 1.0));
                }
                continue;
            }
            else if (!isInfantry && waterSpeed > 1.8 && depth > 0.35)
            {
                e.Hp -= 10.0 * dt;
                if (e.Hp <= 0) { e.Hp = 0; e.Alive = false; e.Drowned = true; EnemiesDrowned++; EnemiesDefeated++; continue; }
            }
            else e.SweptByWater = false;

            double baseSpeed = e.Kind switch
            {
                EnemyKind.Breaker => 2.15,
                EnemyKind.BatteringRam => 1.85,
                EnemyKind.Sapper => 2.65,
                _ => 2.95
            };
            double moveSpeed = baseSpeed * speedMul;

            // Keep assault once inside District 3
            if (e.Pos.xy.Distance(keepPos.xy) < 4.2)
            {
                e.Attacking = true;
                KeepHp = Math.Max(0.0, KeepHp - (e.Kind == EnemyKind.Breaker ? 6.5 : e.Kind == EnemyKind.BatteringRam ? 5.0 : 1.8) * dt);
                events.KeepDamaged = true;
                e.WalkPhase += dt * 7.0;
                continue;
            }

            // Sapper digs moat bank shoulder
            if (e.Kind == EnemyKind.Sapper && TryFindWetMoatBank(e.Pos.xy, water, terrain, out var bankTarget))
            {
                if (e.Pos.xy.Distance(bankTarget) < 3.0)
                {
                    e.Attacking = true; e.WalkPhase += dt * 10.0; e.ActionTimer -= dt;
                    var digPt = new Vector2d(bankTarget.x, Math.Max(bankTarget.y + 0.8, 25.0));
                    terrain.Dig(digPt, 2.2, 0.72 * dt);
                    events.TerrainChanged = true;
                    if (e.ActionTimer <= 0)
                    {
                        e.ActionTimer = 0.45;
                        events.SapperDigs.Add(new SapperDigEvent(new Vector3d(digPt.x, digPt.y, terrain.SampleHeight(digPt.x, digPt.y))));
                    }
                    continue;
                }
                MoveUnitToward(e, bankTarget, moveSpeed, dt, terrain, nav);
                continue;
            }

            // Ram & Colossal Siege Breaker march to the outermost intact wall tier and punch real boolean holes!
            if (e.Kind == EnemyKind.BatteringRam || e.Kind == EnemyKind.Breaker)
            {
                bool isBreaker = e.Kind == EnemyKind.Breaker;
                double clampedTx = Math.Clamp(e.TargetX, frontTier == 1 ? -16.0 : frontTier == 2 ? -13.0 : -10.0, frontTier == 1 ? 16.0 : frontTier == 2 ? 13.0 : 10.0);
                var standPt = new Vector2d(clampedTx, frontWallY + (isBreaker ? 2.45 : 2.15));
                if (nav.IsBlockedAt(clampedTx, frontWallY) && e.Pos.y > frontWallY + 1.0)
                {
                    if (e.Pos.xy.Distance(standPt) < 3.2)
                    {
                        e.Attacking = true; e.WalkPhase += dt * 5.0; e.ActionTimer -= dt;
                        if (e.ActionTimer <= 0)
                        {
                            e.ActionTimer = isBreaker ? 5.0 : 4.8;
                            double wallBaseZ = frontTier == 1 ? SiegeTerrain.Tier1Z : frontTier == 2 ? SiegeTerrain.Tier2Z : SiegeTerrain.Tier3Z;
                            events.RamHits.Add(new WallImpactRequest(
                                new Vector3d(e.Pos.x, frontWallY + 0.25, wallBaseZ + (isBreaker ? 1.85 : 1.35)),
                                isBreaker ? 2.35 : 1.85,
                                FromBreaker: isBreaker));
                            events.Toasts.Add(isBreaker ? "Koloss-Brecher sprengt die Mauer!" : "Rammbock trifft die Mauer!");
                        }
                        continue;
                    }
                    MoveUnitToward(e, standPt, moveSpeed, dt, terrain, nav);
                    continue;
                }
            }

            // Raiders: move toward the active frontline wall/breach, then push through Districts 1 -> 2 -> 3!
            if (!hasPathToKeep && e.Pos.y > frontWallY + 1.6 && e.Pos.y < frontWallY + 5.2)
            {
                // Spread slightly along the wall/breach line while waiting for siege engines
                double clampedX = Math.Clamp(e.TargetX, -18.0, 18.0);
                if (Math.Abs(e.Pos.x - clampedX) > 1.2)
                    MoveUnitToward(e, new Vector2d(clampedX, e.Pos.y), moveSpeed * 0.55, dt, terrain, nav);
                else { e.WalkPhase += dt * 2.4; e.FacingYaw = Math.PI; }
                continue;
            }

            var dir = nav.SampleFlow(e.Pos.x, e.Pos.y);
            var nextPos = new Vector2d(
                Math.Clamp(e.Pos.x + dir.x * moveSpeed * dt, -SiegeTerrain.HalfExtent + 1.5, SiegeTerrain.HalfExtent - 1.5),
                Math.Clamp(e.Pos.y + dir.y * moveSpeed * dt, -SiegeTerrain.HalfExtent + 1.5, SiegeTerrain.HalfExtent - 1.5));
            if (!nav.IsBlockedAt(nextPos.x, nextPos.y))
            {
                e.Pos = new Vector3d(nextPos.x, nextPos.y, terrain.SampleHeight(nextPos.x, nextPos.y));
                if (dir.LengthSquared > 1e-4) e.FacingYaw = Math.Atan2(dir.x, -dir.y);
                e.WalkPhase += dt * (4.0 + moveSpeed * 2.0);
            }
            else
            {
                double slide = Math.Sign(e.TargetX - e.Pos.x);
                if (Math.Abs(slide) < 0.1) slide = e.Id % 2 == 0 ? 1.0 : -1.0;
                double sx = Math.Clamp(e.Pos.x + slide * moveSpeed * 0.65 * dt, -20.0, 20.0);
                if (!nav.IsBlockedAt(sx, e.Pos.y))
                    e.Pos = new Vector3d(sx, e.Pos.y, terrain.SampleHeight(sx, e.Pos.y));
                e.WalkPhase += dt * 3.0;
            }
        }

        if (newlyDrowned >= 2)
            events.Toasts.Add($"Flutwelle — {newlyDrowned} Angreifer weggespült!");
    }

    private static void MoveUnitToward(SiegeEnemy e, Vector2d target, double speed, double dt, SiegeTerrain terrain, SiegeNavGrid nav)
    {
        var delta = target - e.Pos.xy;
        double len = delta.Length;
        if (len < 1e-4) return;
        var dir = delta / len;
        var next = e.Pos.xy + dir * Math.Min(len, speed * dt);
        if (!nav.IsBlockedAt(next.x, next.y))
        {
            e.Pos = new Vector3d(
                Math.Clamp(next.x, -SiegeTerrain.HalfExtent + 1.5, SiegeTerrain.HalfExtent - 1.5),
                Math.Clamp(next.y, -SiegeTerrain.HalfExtent + 1.5, SiegeTerrain.HalfExtent - 1.5),
                terrain.SampleHeight(next.x, next.y));
            e.FacingYaw = Math.Atan2(dir.x, -dir.y);
            e.WalkPhase += dt * (4.0 + speed * 2.0);
        }
    }

    private static bool TryFindWetMoatBank(Vector2d from, SiegeWater water, SiegeTerrain terrain, out Vector2d bank)
    {
        bank = default;
        double bestD2 = double.PositiveInfinity;
        bool found = false;
        for (int cy = 0; cy < SiegeTerrain.Cells; cy += 2)
        {
            for (int cx = 0; cx < SiegeTerrain.Cells; cx += 2)
            {
                if (!terrain.InMoat(cx, cy) || water.Depth[cx, cy] <= 0.18) continue;
                double x = SiegeTerrain.CellCenterCoord(cx);
                double y = 25.4;
                if (water.SampleDepth(x, y) > 0.30) continue;
                double d2 = (x - from.x) * (x - from.x) + (y - from.y) * (y - from.y);
                if (d2 < bestD2) { bestD2 = d2; bank = new Vector2d(x, y); found = true; }
            }
        }
        return found;
    }

    private void StepEnemyCatapults(double dt, SiegeWall wall, SiegeStepEvents events)
    {
        int tier = FrontlineWallTier();
        foreach (var c in Catapults)
        {
            if (!c.Alive) continue;
            if (c.Aiming)
            {
                c.Windup -= dt;
                if (c.Windup <= 0)
                {
                    c.Aiming = false;
                    c.Cooldown = 6.2 + rng.NextDouble() * 1.6;
                    var origin = new Vector3d(c.Pos.x, c.Pos.y, c.Pos.z + 2.4);
                    events.EnemyShots.Add(new EnemyShotRequest(c.Id, origin, c.AimTarget, 2.25));
                }
                continue;
            }
            c.Cooldown -= dt;
            if (c.Cooldown <= 0)
            {
                var candidates = wall.Blocks.Where(b => b.Tier == tier && !b.IsTower && b.Course <= 1).ToList();
                if (candidates.Count == 0) candidates = wall.Blocks.Where(b => b.Tier == tier).ToList();
                if (candidates.Count == 0) candidates = wall.Blocks.ToList();
                if (candidates.Count == 0) continue;
                var pick = candidates[rng.Next(candidates.Count)];
                var pt = pick.Bounds.Center;
                c.AimTarget = new Vector3d(pt.x + (rng.NextDouble() - 0.5) * 1.4, pt.y + 0.15, pt.z);
                c.Aiming = true; c.Windup = 1.6;
            }
        }
    }

    private void StepArchers(double dt, SiegeStepEvents events)
    {
        foreach (var slot in Archers)
        {
            if (!slot.Active) continue;
            slot.Cooldown -= dt;
            if (slot.Cooldown > 0) continue;
            SiegeEnemy? best = null;
            double bestD2 = 28.0 * 28.0;
            foreach (var e in Enemies)
            {
                if (!e.Alive) continue;
                double d2 = slot.Pos.xy.DistanceSquared(e.Pos.xy);
                if (d2 < bestD2) { bestD2 = d2; best = e; }
            }
            if (best == null) continue;
            slot.Cooldown = 2.6 + rng.NextDouble() * 0.5;
            best.Hp -= 7.5;
            events.Arrows.Add(new ArrowEvent(slot.Pos, best.Pos + new Vector3d(0, 0, 1.0)));
            if (best.Hp <= 0)
            {
                best.Hp = 0; best.Alive = false; EnemiesDefeated++;
                if (best.Kind == EnemyKind.Sapper) SappersStopped++;
            }
        }
    }
}
