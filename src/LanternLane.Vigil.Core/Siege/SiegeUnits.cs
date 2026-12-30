using g3;

namespace LanternLane.Vigil.Core.Siege;

public enum SiegePhase { Build, WaveActive, Victory, Defeat }
public enum EnemyKind { Raider, Sapper, BatteringRam }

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
    public int LaunchCombo { get; set; }
}

public sealed class SiegeStaffDefender
{
    public int Id { get; init; }
    public Vector3d Pos { get; set; }
    public Vector3d HomePos { get; set; }
    public double FacingYaw { get; set; }
    public double Hp { get; set; } = 115.0;
    public double MaxHp { get; init; } = 115.0;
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
    public Vector3d Pos { get; init; }
    public double Cooldown { get; set; }
    public bool Active { get; set; } = true;
}

public sealed record WallImpactRequest(Vector3d Target, double Radius, bool FromRam);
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
/// Manages the 3-wave Build -> Defend -> Repair loop, Keep HP, stone/earth budgets,
/// autonomous Kampfstab friendly-fire defenders, enemy raiders/sappers/battering rams/catapults,
/// water sweeping, and wall-bound archers.
/// </summary>
public sealed class SiegeWaveDirector
{
    public const int MaxWaves = 3;
    public const double StaffDefenderCost = 15.0;
    public const int MaxStaffDefenders = 6;

    public SiegePhase Phase { get; private set; } = SiegePhase.Build;
    public int WaveNumber { get; private set; }
    public bool SandboxMode { get; set; }

    public double KeepHp { get; set; } = 100.0;
    public double KeepMaxHp { get; } = 100.0;
    public double StoneBudget { get; set; } = 140.0;
    public double EarthBudget { get; set; } = 90.0;

    public int EnemiesDefeated { get; private set; }
    public int EnemiesDrowned { get; private set; }
    public int SappersStopped { get; private set; }
    public int CatapultsDestroyed { get; private set; }
    public int FriendlyFireHitsCount { get; private set; }
    public int FriendlyFireKills { get; private set; }
    public int StaffLaunchesCount { get; private set; }

    public readonly List<SiegeEnemy> Enemies = new();
    public readonly List<SiegeStaffDefender> Defenders = new();
    public readonly List<EnemyCatapult> Catapults = new();
    public readonly List<ArcherSlot> Archers = new();

    private int nextEnemyId = 1;
    private int nextDefenderId = 1;
    private int nextCatapultId = 1;
    private double ffToastCooldown;
    private readonly uint seed;
    private Random rng;

    public SiegeWaveDirector(uint seed)
    {
        this.seed = seed;
        rng = new Random(unchecked((int)(seed * 1664525u + 1013904223u)));
    }

    public int AliveEnemyCount => Enemies.Count(e => e.Alive) + Catapults.Count(c => c.Alive);
    public int AliveDefenderCount => Defenders.Count(d => d.Alive);

    public void InitDefenders(SiegeTerrain terrain)
    {
        Defenders.Clear();
        (double x, double y)[] spots = { (-4.0, -5.6), (0.0, -5.4), (4.0, -5.6) };
        foreach (var (x, y) in spots)
        {
            var pos = new Vector3d(x, y, terrain.SampleHeight(x, y));
            Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = pos, HomePos = pos });
        }
    }

    /// <summary>
    /// Spawns a new autonomous Staff Defender if below cap (returns true);
    /// otherwise rallies all alive defenders to guard the given breach point (returns false).
    /// </summary>
    public bool SpawnOrRallyDefender(Vector3d pos, SiegeTerrain terrain)
    {
        var clamped = new Vector3d(
            Math.Clamp(pos.x, -SiegeTerrain.HalfExtent + 2.0, SiegeTerrain.HalfExtent - 2.0),
            Math.Clamp(pos.y, -SiegeTerrain.HalfExtent + 2.0, SiegeTerrain.HalfExtent - 2.0),
            terrain.SampleHeight(pos.x, pos.y));
        if (AliveDefenderCount < MaxStaffDefenders)
        {
            Defenders.Add(new SiegeStaffDefender { Id = nextDefenderId++, Pos = clamped, HomePos = clamped });
            return true;
        }
        foreach (var d in Defenders)
        {
            if (d.Alive) d.HomePos = clamped;
        }
        return false;
    }

    public void InitArchers(SiegeWall wall)
    {
        Archers.Clear();
        // Bind 8 archer posts to the highest standing curtain/tower blocks so collapsing a block removes its archer!
        var topBlocks = wall.Blocks
            .Where(b => b.Course >= 2)
            .OrderBy(b => b.Bounds.Center.x)
            .ToList();

        foreach (var b in topBlocks)
        {
            var c = b.Bounds.Center;
            Archers.Add(new ArcherSlot
            {
                BlockId = b.Id,
                Pos = new Vector3d(c.x, c.y - 0.15, b.Bounds.Max.z + 0.04),
                Cooldown = 0.25 + rng.NextDouble() * 0.9,
                Active = true
            });
            if (Archers.Count >= 8) break;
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
            EnemyKind.BatteringRam => 240.0,
            EnemyKind.Sapper => 75.0,
            _ => 65.0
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
            ActionTimer = kind == EnemyKind.BatteringRam ? 1.6 : 0.4,
            WalkPhase = rng.NextDouble() * Math.PI * 2.0,
            TargetX = targetX ?? (rng.NextDouble() - 0.5) * 9.0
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
            Hp = 110.0,
            MaxHp = 110.0,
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
        Enemies.RemoveAll(e => !e.Alive);
        Catapults.RemoveAll(c => !c.Alive);
        SyncArchers(wall);

        int raiders = WaveNumber == 1 ? 10 : WaveNumber == 2 ? 14 : 18;
        int sappers = WaveNumber == 1 ? 2 : WaveNumber == 2 ? 3 : 4;
        int rams = WaveNumber == 1 ? 0 : 1;

        for (int i = 0; i < raiders; i++)
        {
            double x = -7.2 + (i % 6) * 2.8 + (rng.NextDouble() - 0.5) * 0.9;
            // March along the dry river-side approach and dam flanks so water breaches visibly sweep crowds
            double y = (i % 2 == 0 ? 5.6 : 7.1) + (i / 6) * 0.9 + rng.NextDouble() * 0.4;
            if (terrain.InReservoir(x, y))
                y = 6.9 + rng.NextDouble() * 0.6;
            double z = terrain.SampleHeight(x, y);
            SpawnEnemy(EnemyKind.Raider, new Vector3d(x, y, z), (rng.NextDouble() - 0.5) * 8.0);
        }

        for (int i = 0; i < sappers; i++)
        {
            double x = (i % 2 == 0 ? -5.0 : 5.0) + (rng.NextDouble() - 0.5) * 2.0;
            double y = 6.6 + rng.NextDouble() * 0.8;
            double z = terrain.SampleHeight(x, y);
            SpawnEnemy(EnemyKind.Sapper, new Vector3d(x, y, z));
        }

        for (int i = 0; i < rams; i++)
        {
            double x = WaveNumber == 2 ? -2.2 : 2.2;
            double y = 7.4;
            double z = terrain.SampleHeight(x, y);
            SpawnEnemy(EnemyKind.BatteringRam, new Vector3d(x, y, z), x);
        }

        if (WaveNumber == 1)
        {
            // Existing raised dry catapult spur overlooking the river, dam, and castle wall
            SpawnRidgeCatapult(terrain, terrain.CatapultSpot.x, terrain.CatapultSpot.y, 2.2);
        }
        else if (WaveNumber == 2)
        {
            SpawnRidgeCatapult(terrain, -15.2, 8.6, 2.8);
        }
        else
        {
            SpawnRidgeCatapult(terrain, terrain.CatapultSpot.x, terrain.CatapultSpot.y, 2.2);
            SpawnRidgeCatapult(terrain, -15.2, 8.6, 3.6);
        }

        events?.Toasts.Add($"Welle {WaveNumber} beginnt!");
    }

    private void SpawnRidgeCatapult(SiegeTerrain terrain, double x, double y, double cd)
    {
        double z = terrain.SampleHeight(x, y);
        SpawnCatapult(new Vector3d(x, y, z), cd);
    }

    public void ForceBuildPhaseForSandbox()
    {
        Phase = SiegePhase.Build;
        SandboxMode = true;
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
                e.Alive = false;
                killed++;
                EnemiesDefeated++;
                if (e.Kind == EnemyKind.Sapper) SappersStopped++;
            }
        }
        foreach (var c in Catapults)
        {
            if (!c.Alive) continue;
            if (c.Pos.DistanceSquared(center) > (radius + 0.9) * (radius + 0.9)) continue;
            c.Hp -= damage;
            if (c.Hp <= 0)
            {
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

        SyncArchers(wall);
        ffToastCooldown = Math.Max(0.0, ffToastCooldown - clampedDt);
        StepDefenders(clampedDt, terrain, water, nav, events);
        StepEnemies(clampedDt, terrain, water, nav, keepPos, events);
        StepEnemyCatapults(clampedDt, wall, events);
        StepArchers(clampedDt, events);

        if (events.FriendlyFireHits.Count > 0 && ffToastCooldown <= 0.0)
        {
            ffToastCooldown = 2.2;
            events.Toasts.Add("Kettenstoß! Friendly Fire!");
        }

        if (KeepHp <= 0)
        {
            KeepHp = 0;
            Phase = SiegePhase.Defeat;
            events.Toasts.Add("Der Burgfried ist gefallen!");
            return events;
        }

        if (Phase == SiegePhase.WaveActive && AliveEnemyCount == 0 && !SandboxMode)
        {
            if (WaveNumber >= MaxWaves)
            {
                Phase = SiegePhase.Victory;
                events.Toasts.Add("Sieg! Die Burg hat standgehalten!");
            }
            else
            {
                Phase = SiegePhase.Build;
                StoneBudget += 85.0;
                EarthBudget = 90.0;
                events.Toasts.Add($"Welle {WaveNumber} abgewehrt! +85 m³ Stein");
            }
        }

        return events;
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

            // Light melee chip damage from adjacent non-launched raiders (blocked completely while parrying!)
            if (d.ParryTimer <= 0)
            {
                foreach (var e in Enemies)
                {
                    if (!e.Alive || e.Launched || e.SweptByWater || e.Kind == EnemyKind.BatteringRam) continue;
                    if (e.Pos.xy.DistanceSquared(d.Pos.xy) <= 1.9 * 1.9)
                        d.Hp -= 6.0 * dt;
                }
                if (d.Hp <= 0)
                {
                    d.Hp = 0;
                    d.Alive = false;
                    continue;
                }
            }

            // Pick target: strongly prioritize raiders/sappers inside the breach/courtyard (y < WallY + 2.5)
            SiegeEnemy? target = null;
            double bestScore = double.PositiveInfinity;
            foreach (var e in Enemies)
            {
                if (!e.Alive || e.Launched || e.Kind == EnemyKind.BatteringRam) continue;
                double dist = e.Pos.xy.Distance(d.Pos.xy);
                if (dist > 18.0) continue;
                double courtyardBias = e.Pos.y < SiegeTerrain.WallY + 2.5 ? 0.35 : 1.0;
                double score = dist * courtyardBias;
                if (score < bestScore)
                {
                    bestScore = score;
                    target = e;
                }
            }

            if (target == null)
            {
                // Return smoothly to guard/rally HomePos
                double distHome = d.Pos.xy.Distance(d.HomePos.xy);
                if (distHome > 0.65)
                {
                    var dir = (d.HomePos.xy - d.Pos.xy) / distHome;
                    var next = d.Pos.xy + dir * Math.Min(distHome, 4.4 * dt);
                    if (!nav.IsBlockedAt(next.x, next.y))
                    {
                        d.Pos = new Vector3d(next.x, next.y, terrain.SampleHeight(next.x, next.y));
                        d.FacingYaw = Math.Atan2(dir.x, -dir.y);
                        d.WalkPhase += dt * 7.0;
                    }
                }
                continue;
            }

            double distTarget = target.Pos.xy.Distance(d.Pos.xy);
            var toTarget = distTarget > 1e-4 ? (target.Pos.xy - d.Pos.xy) / distTarget : new Vector2d(0, 1);
            d.FacingYaw = Math.Atan2(toTarget.x, -toTarget.y);

            // 1. Parry incoming enemy pressure to build Kampfstab charge (0..3)
            if (distTarget <= 2.5 && d.ParryTimer <= 0 && d.ParryCooldown <= 0)
            {
                d.ParryTimer = 0.36;
                d.ParryCooldown = 1.15;
                d.Charge = Math.Min(3, d.Charge + 1);
                events.StaffParries.Add(new StaffParryEvent(d.Pos + new Vector3d(0, 0, 1.0)));
            }

            // 2. Charged Staff Launch: bowl enemies into clusters of other enemies or into the flooded moat!
            if (d.Charge >= 1 && distTarget <= 2.35 && d.AttackCooldown <= 0)
            {
                int chargeUsed = d.Charge;
                d.Charge = 0;
                d.SpinTimer = 0.42;
                d.AttackCooldown = 0.72;
                StaffLaunchesCount++;

                var launchDir = PickChaoticLaunchDir(d.Pos.xy, target, water);
                double speed = 8.8 + chargeUsed * 2.6;
                double upZ = 4.6 + chargeUsed * 1.4;
                events.StaffLaunches.Add(new StaffLaunchEvent(target.Pos + new Vector3d(0, 0, 0.9), new Vector3d(launchDir.x, launchDir.y, 0.4), chargeUsed));

                int launchedNow = 0;
                int maxLaunch = chargeUsed >= 2 ? 2 : 1;
                foreach (var victim in Enemies)
                {
                    if (!victim.Alive || victim.Launched || victim.Kind == EnemyKind.BatteringRam) continue;
                    bool isPrimary = victim.Id == target.Id;
                    if (!isPrimary && (launchedNow >= maxLaunch || victim.Pos.xy.Distance(target.Pos.xy) > 2.2)) continue;
                    victim.Hp -= 12.0 + chargeUsed * 5.0;
                    if (victim.Hp <= 0)
                    {
                        victim.Hp = 0;
                        victim.Alive = false;
                        EnemiesDefeated++;
                        if (victim.Kind == EnemyKind.Sapper) SappersStopped++;
                        continue;
                    }
                    victim.Launched = true;
                    victim.LaunchTime = 0.0;
                    victim.LaunchCombo = 1;
                    victim.Vel = new Vector3d(launchDir.x * speed, launchDir.y * speed, upZ);
                    launchedNow++;
                    if (launchedNow >= maxLaunch) break;
                }
                continue;
            }

            // 3. Quick Staff Jab when uncharged (builds charge every second jab)
            if (distTarget <= 2.15 && d.AttackCooldown <= 0)
            {
                d.AttackCooldown = 0.58;
                d.SpinTimer = 0.22;
                d.JabCount++;
                if (d.JabCount % 2 == 0)
                    d.Charge = Math.Min(3, d.Charge + 1);
                target.Hp -= 12.0;
                if (target.Hp <= 0)
                {
                    target.Hp = 0;
                    target.Alive = false;
                    EnemiesDefeated++;
                    if (target.Kind == EnemyKind.Sapper) SappersStopped++;
                }
                else
                {
                    var shove = target.Pos.xy + toTarget * 0.65;
                    if (!nav.IsBlockedAt(shove.x, shove.y))
                        target.Pos = new Vector3d(
                            Math.Clamp(shove.x, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2),
                            Math.Clamp(shove.y, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2),
                            terrain.SampleHeight(shove.x, shove.y));
                }
                continue;
            }

            // 4. Dash fast (5.2 m/s) toward target
            var nextPos = d.Pos.xy + toTarget * Math.Min(distTarget, 5.2 * dt);
            nextPos.x = Math.Clamp(nextPos.x, -SiegeTerrain.HalfExtent + 1.4, SiegeTerrain.HalfExtent - 1.4);
            nextPos.y = Math.Clamp(nextPos.y, -SiegeTerrain.HalfExtent + 1.4, SiegeTerrain.HalfExtent - 1.4);
            if (!nav.IsBlockedAt(nextPos.x, nextPos.y))
            {
                d.Pos = new Vector3d(nextPos.x, nextPos.y, terrain.SampleHeight(nextPos.x, nextPos.y));
                d.WalkPhase += dt * 11.5;
            }
            else
            {
                // Side-step around intact wall edge toward the nearest breach
                var flow = nav.SampleFlow(d.Pos.x, d.Pos.y);
                var step = d.Pos.xy + new Vector2d(Math.Sign(toTarget.x == 0 ? 1 : toTarget.x), 0) * 4.2 * dt;
                if (!nav.IsBlockedAt(step.x, step.y))
                    d.Pos = new Vector3d(step.x, step.y, terrain.SampleHeight(step.x, step.y));
                else if (!nav.IsBlockedAt(d.Pos.x + flow.x * 2.5 * dt, d.Pos.y + flow.y * 2.5 * dt))
                    d.Pos = new Vector3d(d.Pos.x + flow.x * 2.5 * dt, d.Pos.y + flow.y * 2.5 * dt, terrain.SampleHeight(d.Pos.x, d.Pos.y));
                d.WalkPhase += dt * 7.0;
            }
        }
    }

    private Vector2d PickChaoticLaunchDir(Vector2d from, SiegeEnemy primary, SiegeWater water)
    {
        // Priority 1: aim at the densest nearby enemy cluster within 9.0 m for friendly-fire bowling!
        Vector2d bestClusterDir = Vector2d.Zero;
        int bestScore = 0;
        foreach (var cand in Enemies)
        {
            if (!cand.Alive || cand.Id == primary.Id || cand.Launched) continue;
            var diff = cand.Pos.xy - primary.Pos.xy;
            double d = diff.Length;
            if (d < 0.4 || d > 9.0) continue;
            var dir = diff / d;
            int score = 1;
            foreach (var other in Enemies)
            {
                if (!other.Alive || other.Id == primary.Id || other.Id == cand.Id) continue;
                var od = other.Pos.xy - primary.Pos.xy;
                double proj = od.Dot(dir);
                if (proj > 0 && proj <= 9.5)
                {
                    double perp = Math.Abs(od.x * dir.y - od.y * dir.x);
                    if (perp < 2.2) score++;
                }
            }
            if (score > bestScore)
            {
                bestScore = score;
                bestClusterDir = dir;
            }
        }
        if (bestScore > 0) return bestClusterDir;

        // Priority 2: dunk them into the nearest flooded moat/river cell within 14 m!
        double bestWaterD2 = 14.0 * 14.0;
        Vector2d bestWaterDir = Vector2d.Zero;
        for (int cy = 0; cy < SiegeTerrain.Cells; cy += 2)
        {
            for (int cx = 0; cx < SiegeTerrain.Cells; cx += 2)
            {
                if (water.Depth[cx, cy] <= 0.22) continue;
                var wp = new Vector2d(SiegeTerrain.CellCenterCoord(cx), SiegeTerrain.CellCenterCoord(cy));
                double d2 = wp.DistanceSquared(from);
                if (d2 > 0.5 && d2 < bestWaterD2)
                {
                    bestWaterD2 = d2;
                    bestWaterDir = (wp - primary.Pos.xy).Normalized;
                }
            }
        }
        if (bestWaterDir.LengthSquared > 1e-4) return bestWaterDir;

        // Priority 3: launch northward away from the Keep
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
        bool hasBreach = nav.HasBreachPathFromNorth();

        foreach (var e in Enemies)
        {
            if (!e.Alive) continue;
            e.Attacking = false;

            // Ballistic flight + domino friendly-fire bowling for launched enemies!
            if (e.Launched)
            {
                e.LaunchTime += dt;
                var vel = e.Vel;
                vel.z -= 16.5 * dt;
                var next = e.Pos + vel * dt;
                next.x = Math.Clamp(next.x, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2);
                next.y = Math.Clamp(next.y, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2);
                if (!double.IsFinite(next.x) || !double.IsFinite(next.y) || !double.IsFinite(next.z))
                {
                    e.Launched = false;
                    e.Vel = Vector3d.Zero;
                    continue;
                }

                // Domino friendly-fire collision with other alive enemies!
                foreach (var other in Enemies)
                {
                    if (!other.Alive || other.Id == e.Id || other.Launched) continue;
                    double hDist = other.Pos.xy.Distance(next.xy);
                    double vDist = Math.Abs(other.Pos.z - next.z);
                    if (hDist <= 1.35 && vDist <= 1.6)
                    {
                        other.Hp -= 34.0;
                        FriendlyFireHitsCount++;
                        int nextCombo = e.LaunchCombo + 1;
                        events.FriendlyFireHits.Add(new FriendlyFireEvent(other.Pos + new Vector3d(0, 0, 0.8), nextCombo));
                        vel.x *= 0.82;
                        vel.y *= 0.82;
                        if (other.Hp <= 0)
                        {
                            other.Hp = 0;
                            other.Alive = false;
                            FriendlyFireKills++;
                            EnemiesDefeated++;
                            if (other.Kind == EnemyKind.Sapper) SappersStopped++;
                        }
                        else if (other.Kind != EnemyKind.BatteringRam)
                        {
                            other.Launched = true;
                            other.LaunchTime = 0.0;
                            other.LaunchCombo = nextCombo;
                            other.Vel = new Vector3d(vel.x * 0.72, vel.y * 0.72, 3.9);
                        }
                    }
                }

                // Wall slam bounce + damage
                if (nav.IsBlockedAt(next.x, next.y) && next.z < SiegeTerrain.PlateauZ + 4.0)
                {
                    vel.x *= -0.45;
                    vel.y *= -0.45;
                    next.x = e.Pos.x;
                    next.y = e.Pos.y;
                    e.Hp -= 20.0;
                    if (e.Hp <= 0)
                    {
                        e.Hp = 0;
                        e.Alive = false;
                        FriendlyFireKills++;
                        EnemiesDefeated++;
                        if (e.Kind == EnemyKind.Sapper) SappersStopped++;
                        continue;
                    }
                }

                double ground = terrain.SampleHeight(next.x, next.y);
                if (next.z <= ground)
                {
                    e.Launched = false;
                    e.Vel = Vector3d.Zero;
                    e.Pos = new Vector3d(next.x, next.y, ground);
                    double landDepth = water.SampleDepth(next.x, next.y);
                    if (landDepth > 0.25)
                    {
                        events.Splashes.Add(new SplashEvent(new Vector3d(next.x, next.y, ground + landDepth), 1.15));
                        e.SweptByWater = true;
                        e.Hp -= 22.0;
                        if (e.Hp <= 0)
                        {
                            e.Hp = 0;
                            e.Alive = false;
                            e.Drowned = true;
                            newlyDrowned++;
                            EnemiesDrowned++;
                            FriendlyFireKills++;
                            EnemiesDefeated++;
                            if (e.Kind == EnemyKind.Sapper) SappersStopped++;
                        }
                    }
                    else
                    {
                        e.Hp -= 16.0;
                        if (e.Hp <= 0)
                        {
                            e.Hp = 0;
                            e.Alive = false;
                            FriendlyFireKills++;
                            EnemiesDefeated++;
                            if (e.Kind == EnemyKind.Sapper) SappersStopped++;
                        }
                    }
                }
                else
                {
                    e.Pos = next;
                    e.Vel = vel;
                }
                continue;
            }

            var flowSample = water.FlowAt(e.Pos.xy);
            double depth = flowSample.Depth;
            var waterVel = flowSample.Velocity;
            double waterSpeed = waterVel.Length;

            // Water drag, sweeping, and drowning physics
            bool isInfantry = e.Kind != EnemyKind.BatteringRam;
            double speedMul = 1.0;
            if (depth > 0.25)
                speedMul = isInfantry ? 0.42 : 0.55;

            if (isInfantry && (depth > 0.62 || (depth > 0.30 && waterSpeed > 0.85)))
            {
                if (!e.SweptByWater)
                    events.Splashes.Add(new SplashEvent(new Vector3d(e.Pos.x, e.Pos.y, flowSample.SurfaceZ), 0.7));
                e.SweptByWater = true;
                e.SweptTime += dt;
                e.SubmergedTime += dt;
                double push = Math.Max(0.8, waterSpeed * 2.4);
                var pushDir = waterSpeed > 0.08 ? waterVel.Normalized : new Vector2d(1.0, -0.3).Normalized;
                e.Pos = new Vector3d(
                    Math.Clamp(e.Pos.x + pushDir.x * push * dt, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2),
                    Math.Clamp(e.Pos.y + pushDir.y * push * dt, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2),
                    terrain.SampleHeight(e.Pos.x, e.Pos.y));
                e.Hp -= (depth > 0.90 ? 38.0 : 26.0) * dt;
                if (e.Hp <= 0)
                {
                    e.Alive = false;
                    e.Drowned = true;
                    newlyDrowned++;
                    EnemiesDrowned++;
                    EnemiesDefeated++;
                    if (e.Kind == EnemyKind.Sapper) SappersStopped++;
                    events.Splashes.Add(new SplashEvent(new Vector3d(e.Pos.x, e.Pos.y, flowSample.SurfaceZ), 1.0));
                }
                continue;
            }
            else if (!isInfantry && waterSpeed > 1.35 && depth > 0.22)
            {
                e.SweptByWater = true;
                e.Pos = new Vector3d(
                    Math.Clamp(e.Pos.x + waterVel.x * 1.15 * dt, -SiegeTerrain.HalfExtent + 1.4, SiegeTerrain.HalfExtent - 1.4),
                    Math.Clamp(e.Pos.y + waterVel.y * 1.15 * dt, -SiegeTerrain.HalfExtent + 1.4, SiegeTerrain.HalfExtent - 1.4),
                    terrain.SampleHeight(e.Pos.x, e.Pos.y));
                e.Hp -= 14.0 * dt;
                if (e.Hp <= 0)
                {
                    e.Alive = false;
                    e.Drowned = true;
                    EnemiesDrowned++;
                    EnemiesDefeated++;
                    events.Splashes.Add(new SplashEvent(new Vector3d(e.Pos.x, e.Pos.y, flowSample.SurfaceZ), 1.4));
                }
                continue;
            }
            else
            {
                e.SweptByWater = false;
            }

            double baseSpeed = e.Kind switch
            {
                EnemyKind.BatteringRam => 1.25,
                EnemyKind.Sapper => 2.10,
                _ => 2.35
            };
            double moveSpeed = baseSpeed * speedMul;

            // Keep attack when within strike range
            double distKeep = e.Pos.xy.Distance(keepPos.xy);
            if (distKeep < 2.65)
            {
                e.Attacking = true;
                e.ActionTimer -= dt;
                KeepHp = Math.Max(0.0, KeepHp - (e.Kind == EnemyKind.BatteringRam ? 8.0 : 2.2) * dt);
                events.KeepDamaged = true;
                e.WalkPhase += dt * 7.5;
                continue;
            }

            // Sapper behavior: locate wet moat bank and dig drainage trenches downhill!
            if (e.Kind == EnemyKind.Sapper && TryFindWetMoatBank(e.Pos.xy, water, terrain, out var bankTarget))
            {
                double distBank = e.Pos.xy.Distance(bankTarget);
                if (distBank < 2.6)
                {
                    e.Attacking = true;
                    e.WalkPhase += dt * 10.0;
                    e.ActionTimer -= dt;
                    // Drain trench outward/north downhill from the moat bank
                    var digPt = new Vector2d(bankTarget.x, Math.Max(bankTarget.y + 0.55, 3.85));
                    terrain.Dig(digPt, 1.55, 0.55 * dt);
                    events.TerrainChanged = true;
                    if (e.ActionTimer <= 0)
                    {
                        e.ActionTimer = 0.45;
                        events.SapperDigs.Add(new SapperDigEvent(new Vector3d(digPt.x, digPt.y, terrain.SampleHeight(digPt.x, digPt.y))));
                    }
                    continue;
                }
                MoveUnitToward(e, bankTarget, moveSpeed, dt, terrain, nav, allowWallPush: false);
                continue;
            }

            // Battering ram behavior: roll up to curtain wall and punch real boolean holes!
            if (e.Kind == EnemyKind.BatteringRam)
            {
                var ramStand = new Vector2d(e.TargetX, SiegeTerrain.WallY + 1.48);
                bool wallInFront = nav.IsBlockedAt(e.TargetX, SiegeTerrain.WallY);
                if (wallInFront && e.Pos.y > SiegeTerrain.WallY + 0.6)
                {
                    double distWall = e.Pos.xy.Distance(ramStand);
                    if (distWall < 2.1)
                    {
                        e.Attacking = true;
                        e.WalkPhase += dt * 5.0;
                        e.ActionTimer -= dt;
                        if (e.ActionTimer <= 0)
                        {
                            e.ActionTimer = 4.5;
                            events.RamHits.Add(new WallImpactRequest(
                                new Vector3d(e.Pos.x, SiegeTerrain.WallY + 0.15, SiegeTerrain.PlateauZ + 1.05),
                                1.55,
                                FromRam: true));
                            events.Toasts.Add("Rammbock trifft die Mauer!");
                        }
                        continue;
                    }
                    MoveUnitToward(e, ramStand, moveSpeed, dt, terrain, nav, allowWallPush: false);
                    continue;
                }
            }

            // Default Raider behavior: follow flow field through breaches to Keep
            if (!hasBreach && e.Pos.y > SiegeTerrain.WallY + 1.1 && e.Pos.y < SiegeTerrain.WallY + 3.4)
            {
                // Queue along the front of the moat/wall waiting for a breach while edging toward TargetX
                double dxWait = e.TargetX - e.Pos.x;
                if (Math.Abs(dxWait) > 0.6)
                {
                    var waitPt = new Vector2d(e.TargetX, Math.Max(e.Pos.y, 4.15));
                    MoveUnitToward(e, waitPt, moveSpeed * 0.5, dt, terrain, nav, allowWallPush: false);
                }
                else
                {
                    e.WalkPhase += dt * 2.5;
                    e.FacingYaw = Math.PI;
                }
                continue;
            }

            var dir = nav.SampleFlow(e.Pos.x, e.Pos.y);
            var nextPos = new Vector2d(
                Math.Clamp(e.Pos.x + dir.x * moveSpeed * dt, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2),
                Math.Clamp(e.Pos.y + dir.y * moveSpeed * dt, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2));

            if (!nav.IsBlockedAt(nextPos.x, nextPos.y))
            {
                double nextZ = terrain.SampleHeight(nextPos.x, nextPos.y);
                e.Vel = new Vector3d((nextPos.x - e.Pos.x) / dt, (nextPos.y - e.Pos.y) / dt, 0);
                e.Pos = new Vector3d(nextPos.x, nextPos.y, nextZ);
                if (dir.LengthSquared > 1e-4)
                    e.FacingYaw = Math.Atan2(dir.x, -dir.y);
                e.WalkPhase += dt * (4.0 + moveSpeed * 2.2);
            }
            else
            {
                // Slide laterally along intact wall face toward TargetX
                double slide = Math.Sign(e.TargetX - e.Pos.x);
                if (Math.Abs(slide) < 0.1) slide = e.Id % 2 == 0 ? 1.0 : -1.0;
                double sx = Math.Clamp(e.Pos.x + slide * moveSpeed * 0.6 * dt, -12.0, 12.0);
                if (!nav.IsBlockedAt(sx, e.Pos.y))
                    e.Pos = new Vector3d(sx, e.Pos.y, terrain.SampleHeight(sx, e.Pos.y));
                e.WalkPhase += dt * 3.0;
            }
        }

        if (newlyDrowned >= 2)
            events.Toasts.Add($"Flutwelle — {newlyDrowned} Angreifer weggespült!");
    }

    private static void MoveUnitToward(
        SiegeEnemy e, Vector2d target, double speed, double dt, SiegeTerrain terrain, SiegeNavGrid nav, bool allowWallPush)
    {
        var delta = target - e.Pos.xy;
        double len = delta.Length;
        if (len < 1e-4) return;
        var dir = delta / len;
        var next = e.Pos.xy + dir * Math.Min(len, speed * dt);
        if (allowWallPush || !nav.IsBlockedAt(next.x, next.y))
        {
            e.Pos = new Vector3d(
                Math.Clamp(next.x, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2),
                Math.Clamp(next.y, -SiegeTerrain.HalfExtent + 1.2, SiegeTerrain.HalfExtent - 1.2),
                terrain.SampleHeight(next.x, next.y));
            e.FacingYaw = Math.Atan2(dir.x, -dir.y);
            e.WalkPhase += dt * (4.0 + speed * 2.2);
        }
    }

    private static bool TryFindWetMoatBank(Vector2d from, SiegeWater water, SiegeTerrain terrain, out Vector2d bank)
    {
        bank = default;
        double bestD2 = double.PositiveInfinity;
        bool found = false;
        for (int cy = 0; cy < SiegeTerrain.Cells; cy++)
        {
            for (int cx = 0; cx < SiegeTerrain.Cells; cx++)
            {
                if (!terrain.InMoat(cx, cy)) continue;
                if (water.Depth[cx, cy] <= 0.18) continue;
                double x = SiegeTerrain.CellCenterCoord(cx);
                double y = 4.35; // north earthen plug shoulder
                if (water.SampleDepth(x, y) > 0.28) continue;
                double d2 = (x - from.x) * (x - from.x) + (y - from.y) * (y - from.y);
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    bank = new Vector2d(x, y);
                    found = true;
                }
            }
        }
        return found;
    }

    private void StepEnemyCatapults(double dt, SiegeWall wall, SiegeStepEvents events)
    {
        foreach (var c in Catapults)
        {
            if (!c.Alive) continue;
            if (c.Aiming)
            {
                c.Windup -= dt;
                if (c.Windup <= 0)
                {
                    c.Aiming = false;
                    c.Cooldown = 5.4 + rng.NextDouble() * 1.4;
                    var origin = new Vector3d(c.Pos.x, c.Pos.y, c.Pos.z + 2.1);
                    events.EnemyShots.Add(new EnemyShotRequest(c.Id, origin, c.AimTarget, 1.62));
                }
                continue;
            }

            c.Cooldown -= dt;
            if (c.Cooldown <= 0)
            {
                var candidates = wall.Blocks
                    .Where(b => !b.IsTower && b.Course <= 1 && Math.Abs(b.Bounds.Center.x) < 9.5)
                    .ToList();
                if (candidates.Count == 0)
                    candidates = wall.Blocks.ToList();
                if (candidates.Count == 0) continue;

                var pick = candidates[rng.Next(candidates.Count)];
                var pt = pick.Bounds.Center;
                c.AimTarget = new Vector3d(pt.x + (rng.NextDouble() - 0.5) * 0.9, SiegeTerrain.WallY + 0.08, pt.z);
                c.Aiming = true;
                c.Windup = 1.4;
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
            double bestD2 = 19.0 * 19.0;
            foreach (var e in Enemies)
            {
                if (!e.Alive) continue;
                double d2 = slot.Pos.xy.DistanceSquared(e.Pos.xy);
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    best = e;
                }
            }
            if (best == null) continue;

            slot.Cooldown = 2.60 + rng.NextDouble() * 0.45;
            best.Hp -= 7.0;
            events.Arrows.Add(new ArrowEvent(slot.Pos, best.Pos + new Vector3d(0, 0, 0.7)));
            if (best.Hp <= 0)
            {
                best.Alive = false;
                EnemiesDefeated++;
                if (best.Kind == EnemyKind.Sapper) SappersStopped++;
            }
        }
    }
}
