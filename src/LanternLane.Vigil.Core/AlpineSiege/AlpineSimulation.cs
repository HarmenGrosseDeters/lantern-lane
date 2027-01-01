using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Core.AlpineSiege;

public enum AlpinePhase { CastellanSelect = 0, Build = 1, WaveActive = 2, Victory = 3, Defeat = 4 }

public enum AlpineEnemyKind
{
    Raider = 0,
    ShieldBearer = 1,
    BatteringRam = 2,
    Sapper = 3,
    SiegeClimber = 4,
    PowderRunner = 5,
    BossColossus = 6
}

public enum AlpineKillSource
{
    Avalanche = 0,
    Millstone = 1,
    FallAbyss = 2,
    Water = 3,
    PitchFire = 4,
    Ballista = 5,
    StaffMelee = 6,
    FriendlyFire = 7
}

public sealed class AlpineEnemy
{
    public int Id { get; init; }
    public AlpineEnemyKind Kind { get; init; }
    public int Side { get; set; } // 0 = West, 1 = East
    public Vector3d Pos { get; set; }
    public Vector3d Vel { get; set; }
    public double Hp { get; set; }
    public double MaxHp { get; set; }
    public double Speed { get; set; }
    public double Mass { get; set; } = 1.0;
    public double AttackCooldown { get; set; }
    public bool Airborne { get; set; }
    public double FallStartZ { get; set; }
    public AlpineKillSource LastPushSource { get; set; } = AlpineKillSource.FallAbyss;
    public double BurnTimer { get; set; }
    public Vector2d LastCheckPos { get; set; }
    public double StuckTimer { get; set; }
    public bool Alive => Hp > 0.0;
}

public sealed class AlpineBoulder
{
    public int Id { get; init; }
    public bool IsMillstone { get; init; }
    public Vector3d Pos { get; set; }
    public Vector3d Vel { get; set; }
    public double Radius { get; init; }
    public double Damage { get; init; }
    public double Knockback { get; init; }
    public double Life { get; set; }
    public double SpinAngle { get; set; }
    public bool Settled { get; set; }
    public int HitsRemaining { get; set; } = 10;
    public DMesh3? VisualMesh { get; init; }
}

public sealed class AlpineSweeper
{
    public required AlpineTrapAnchor Anchor;
    public double Angle { get; set; }
    public double Cooldown { get; set; }
    public bool Active { get; set; }
}

public sealed class AlpineBallista
{
    public required AlpineTrapAnchor Anchor;
    public double Cooldown { get; set; }
    public bool Enabled { get; set; }
    public Vector3d LastTarget { get; set; }
    public double ShotFlashTimer { get; set; }
}

public sealed class AlpineDefender
{
    public int Id { get; init; }
    public Vector3d HomePos { get; set; }
    public Vector3d Pos { get; set; }
    public double Cooldown { get; set; }
    public double FacingAngle { get; set; }
    public double SwingFlashTimer { get; set; }
    public int Side { get; init; }
}

public sealed class AlpineEventLog
{
    public readonly List<string> Toasts = new();
    public readonly List<(Vector3d From, Vector3d To)> BallistaBolts = new();
    public readonly List<Vector3d> DustBursts = new();
    public readonly List<Vector3d> FireBursts = new();
    public readonly List<RubblePiece> NewRubblePieces = new();
    public readonly List<int> RemovedWallIds = new();
    public readonly List<AlpineWallBlock> AddedWallBlocks = new();
    public bool WallMeshDirty;
    public bool TerrainDirty;
}

public sealed record AlpineWaveRecon(int Wave, string Summary, int TotalEnemies, bool HasBoss, int PreferredSide);

/// <summary>
/// Pure-C# simulation for Alpine Citadel ("Belagerung Alpin"):
///   - 200 m stepped mountainside amphitheater climbing from -18 m chasm to 194 m glacial dam
///   - Dedicated vertical traps (zero self-demolition of castle walls!)
///   - 3D cliff-fall physics, avalanche rubble barricades, rolling millstones, collapsible viaducts,
///     steep-slope glacial sluices & ice, downhill boiling pitch + burning waterfalls
///   - Full Brotato Castellan & Quartermaster Shop synergy wiring + kill-source attribution.
/// </summary>
public sealed class AlpineSimulation
{
    public const int TotalWaves = 5;
    public const double KeepMaxHp = 100.0;
    public const double Gravity = 24.0;

    private readonly Random rng;
    public readonly uint Seed;
    public readonly AlpineTerrain Terrain;
    public readonly AlpineFluids Fluids;
    public readonly AlpineFortress Fortress;
    public readonly AlpineNavGrid Nav;
    public AlpineBuildState Build { get; private set; }

    public AlpinePhase Phase { get; private set; } = AlpinePhase.Build;
    public int WaveNumber { get; private set; }
    public double KeepHp { get; private set; } = KeepMaxHp;
    public double WaveElapsed { get; private set; }
    public double SimClock { get; private set; }
    public int EnemiesSpawnedThisWave { get; private set; }
    public int EnemiesRemainingToSpawn { get; private set; }
    private double spawnTimer;
    private double navTimer;
    private int nextEntityId = 1;
    private int wallVersionSeen = -1;
    private int terrainVersionSeen = -1;

    public readonly List<AlpineEnemy> Enemies = new();
    public readonly List<AlpineBoulder> Boulders = new();
    public readonly AlpineSweeper[] Sweepers;
    public readonly AlpineBallista[] Ballistas;
    public readonly List<AlpineDefender> Defenders = new();
    public readonly Dictionary<AlpineKillSource, int> KillCounts = new();

    public readonly double[] RockslideCooldowns = new double[4];
    public readonly double[] MillstoneCooldowns = new double[4];
    public readonly double[] PitchCooldowns = new double[6];
    public double LivingScreeCooldown { get; private set; }

    public int TotalKills => KillCounts.Values.Sum();
    public int AliveEnemies => Enemies.Count(e => e.Alive);
    public int ActiveBallistaCount => Ballistas.Count(b => b.Enabled);
    public int TotalBreaches { get; private set; }
    public double TotalBreachedVolume { get; private set; }
    public int BridgesDropped { get; private set; }
    public int RockslidesTriggered { get; private set; }
    public int MillstonesLaunched { get; private set; }
    public int PitchPours { get; private set; }
    public bool AutoCommanderEnabled { get; set; }
    public bool FractureVisualRubble { get; set; } = true;

    private AlpineAutoCommander? autoCommander;

    public AlpineSimulation(uint seed = 7, AlpineCastellanId castellan = AlpineCastellanId.AvalancheWarden, bool autoCommanderEnabled = false)
    {
        Seed = seed;
        rng = new Random(unchecked((int)(seed * 73856093u + 19349663u)));
        Terrain = new AlpineTerrain(seed);
        Fluids = new AlpineFluids(Terrain);
        Fortress = new AlpineFortress(Terrain);
        Nav = new AlpineNavGrid();
        Build = new AlpineBuildState(castellan, seed);
        AutoCommanderEnabled = autoCommanderEnabled;

        foreach (AlpineKillSource ks in Enum.GetValues<AlpineKillSource>())
            KillCounts[ks] = 0;

        Sweepers = Terrain.LedgeSweepers.Select(a => new AlpineSweeper { Anchor = a }).ToArray();
        Ballistas = Terrain.BallistaMounts.Select(a => new AlpineBallista { Anchor = a }).ToArray();

        SyncFromBuild();
        RebuildNavigation();
        autoCommander = new AlpineAutoCommander(this);
    }

    public void SelectCastellan(AlpineCastellanId castellan)
    {
        Build = new AlpineBuildState(castellan, Seed);
        SyncFromBuild();
        autoCommander = new AlpineAutoCommander(this);
    }

    public void SyncFromBuild()
    {
        Fortress.GateDurabilityMultiplier = Build.Castellan.GateDurabilityMult + Build.BonusGateHp;
        Fluids.SnowmeltMultiplier = 1.0
            + (Build.Castellan.Id == AlpineCastellanId.GlacierEngineer ? 1.6 : 0.0)
            + (Build.HasRelic(AlpineRelicId.SnowmeltSurge) ? 0.6 : 0.0)
            + Build.SynergyTier(AlpineTag.Hydraulic) * 0.25;
        Fluids.ApplyIceOnCascades = Build.Castellan.Id == AlpineCastellanId.GlacierEngineer || Build.HasRelic(AlpineRelicId.GlacialRunoff);
        Fluids.OilOnWaterfallEnabled = Build.HasRelic(AlpineRelicId.OilOnWaterfall);
        Fluids.PitchEvapMultiplier = Build.SynergyTier(AlpineTag.Pyro) >= 2 ? 0.65 : 1.0;

        int targetBallistas = Build.Castellan.AllowBallistas
            ? Math.Min(Ballistas.Length, Build.Castellan.StartingBallistas + Build.BonusBallistas)
            : 0;
        for (int i = 0; i < Ballistas.Length; i++)
            Ballistas[i].Enabled = i < targetBallistas;

        bool sweepersActive = Build.Castellan.Id == AlpineCastellanId.ViaductMarshal || Build.HasRelic(AlpineRelicId.CounterweightFury) || Build.SynergyTier(AlpineTag.Abyss) >= 2;
        foreach (var sw in Sweepers)
            sw.Active = sweepersActive;

        int targetDefenders = Build.Castellan.AllowStaffDefenders
            ? Math.Min(10, Build.Castellan.StartingDefenders + Build.BonusDefenders)
            : 0;
        while (Defenders.Count < targetDefenders)
        {
            int idx = Defenders.Count;
            int side = idx % 2;
            double sx = side == 0 ? -1.0 : 1.0;
            // Station Staff Defenders right on narrow bridge heads & hairpin cliff ledges!
            Vector3d home = idx < 2
                ? new Vector3d(sx * 72.0, AlpineTerrain.BridgeNorthY + 8.0, AlpineTerrain.Tier1Z)
                : idx < 4
                    ? new Vector3d(sx * 108.0, -36.0, Terrain.SampleHeight(sx * 108.0, -36.0))
                    : new Vector3d(sx * 52.0, 102.0, Terrain.SampleHeight(sx * 52.0, 102.0));
            Defenders.Add(new AlpineDefender { Id = nextEntityId++, HomePos = home, Pos = home, Side = side });
        }
        while (Defenders.Count > targetDefenders)
            Defenders.RemoveAt(Defenders.Count - 1);
    }

    public void RebuildNavigation()
    {
        Nav.Rebuild(Terrain, Fortress, Fluids);
        wallVersionSeen = Fortress.Version;
        terrainVersionSeen = Terrain.Version;
        navTimer = 0.0;
    }

    public AlpineWaveRecon GetNextWaveRecon()
    {
        int next = Math.Min(TotalWaves, WaveNumber + 1);
        int prefSide = (next + (int)Seed) % 2;
        return next switch
        {
            1 => new AlpineWaveRecon(1, "Vanguard: Raiders & Shieldbearers climbing both viaducts", 22, false, prefSide),
            2 => new AlpineWaveRecon(2, "Breachers: Battering Rams + Powder Runners", 30, false, prefSide),
            3 => new AlpineWaveRecon(3, "Underminers: Sappers & Siege Climbers on switchbacks", 38, false, prefSide),
            4 => new AlpineWaveRecon(4, "Heavy Column: Armored Rams, Sappers & Shieldwall", 46, false, prefSide),
            _ => new AlpineWaveRecon(5, "Final Assault: Alpine Colossus Boss + Full Siege Train", 54, true, prefSide)
        };
    }

    public void StartNextWave(AlpineEventLog? ev = null)
    {
        if (Phase != AlpinePhase.Build) return;
        SyncFromBuild();
        if (WaveNumber > 0)
        {
            Fluids.RefillSnowmeltBetweenWaves(0.28);
            if (Build.HasRelic(AlpineRelicId.OneWayBridges))
                Fortress.RebuildAllBridges();
        }

        WaveNumber++;
        Phase = AlpinePhase.WaveActive;
        WaveElapsed = 0.0;
        EnemiesSpawnedThisWave = 0;
        EnemiesRemainingToSpawn = GetNextWaveReconForWave(WaveNumber);
        spawnTimer = 0.1;

        for (int i = 0; i < 4; i++)
        {
            RockslideCooldowns[i] = 0.0;
            MillstoneCooldowns[i] = 0.0;
        }
        Array.Clear(PitchCooldowns, 0, PitchCooldowns.Length);

        // Auto-pour initial cliffside warning oil/ice when playing those Castellans
        ev?.Toasts.Add($"Wave {WaveNumber}/{TotalWaves} — {Build.Castellan.Name}!");
    }

    private static int GetNextWaveReconForWave(int w) => w switch
    {
        1 => 22,
        2 => 30,
        3 => 38,
        4 => 46,
        _ => 54
    };

    public bool TriggerRockslide(int chuteIdx, AlpineEventLog? ev = null)
    {
        if (!Build.Castellan.AllowRockslides) return false;
        if (chuteIdx < 0 || chuteIdx >= Terrain.RockslideChutes.Length) return false;
        if (RockslideCooldowns[chuteIdx] > 0.0) return false;

        var anchor = Terrain.RockslideChutes[chuteIdx];
        bool doubleVolley = Build.HasRelic(AlpineRelicId.DoubleChute) || Build.SynergyTier(AlpineTag.Avalanche) >= 1;
        RockslideCooldowns[chuteIdx] = doubleVolley ? 5.2 : 6.5;
        RockslidesTriggered++;

        double massMult = Build.Castellan.Id == AlpineCastellanId.AvalancheWarden ? 1.75 : 1.0;
        double dmg = (125.0 + Build.BonusRockslideDamage + Build.SynergyTier(AlpineTag.Avalanche) * 35.0) * massMult;
        double rad = (3.4 + Build.SynergyTier(AlpineTag.Avalanche) * 0.45) * (Build.Castellan.Id == AlpineCastellanId.AvalancheWarden ? 1.30 : 1.0);
        int count = doubleVolley ? 5 : 3;

        // Build real interlocking fracture shards from a quarry block via SolidFracture
        List<RubblePiece> shards;
        if (FractureVisualRubble)
        {
            var quarryBox = SiegeWall.CreateBeveledBox(new AxisAlignedBox3d(new Vector3d(-2.5, -2.5, -2.5), new Vector3d(2.5, 2.5, 2.5)));
            shards = SiegeWall.ShatterSolidFracture(quarryBox, Vector3d.Zero, 3.0, (int)Seed + RockslidesTriggered * 17, maxCells: count, isCollapse: false);
        }
        else
        {
            shards = new List<RubblePiece>();
        }

        for (int i = 0; i < count; i++)
        {
            double spreadX = (rng.NextDouble() - 0.5) * 14.0;
            double spreadY = (rng.NextDouble() - 0.5) * 10.0;
            var pos = anchor.Position + new Vector3d(spreadX, spreadY, -2.0 + i * 1.2);
            var dir = new Vector2d(anchor.FlowDir.x + (rng.NextDouble() - 0.5) * 0.40, anchor.FlowDir.y).Normalized;
            Boulders.Add(new AlpineBoulder
            {
                Id = nextEntityId++,
                IsMillstone = false,
                Pos = pos,
                Vel = new Vector3d(dir.x * 7.5, dir.y * 7.5, -10.0),
                Radius = rad * (0.95 + rng.NextDouble() * 0.35),
                Damage = dmg,
                Knockback = 18.0 * (1.0 + Build.BonusKnockback),
                Life = 9.0,
                VisualMesh = shards.Count > 0 ? shards[i % shards.Count].Mesh : null
            });
        }
        ev?.DustBursts.Add(anchor.Position);
        ev?.Toasts.Add($"Rockslide released: {anchor.Label}!");
        return true;
    }

    public bool LaunchMillstone(int chuteIdx, AlpineEventLog? ev = null)
    {
        if (!Build.Castellan.AllowMillstones) return false;
        if (chuteIdx < 0 || chuteIdx >= Terrain.MillstoneChutes.Length) return false;
        if (MillstoneCooldowns[chuteIdx] > 0.0) return false;

        var anchor = Terrain.MillstoneChutes[chuteIdx];
        MillstoneCooldowns[chuteIdx] = 5.2;
        MillstonesLaunched++;

        int extra = Build.BonusMillstones > 0 ? 1 : 0;
        int count = 1 + extra;
        double dmg = 135.0 + Build.BonusRockslideDamage + Build.SynergyTier(AlpineTag.Avalanche) * 30.0;
        for (int i = 0; i < count; i++)
        {
            var pos = anchor.Position + new Vector3d((i - extra * 0.5) * 6.0, 0.0, 1.5);
            Boulders.Add(new AlpineBoulder
            {
                Id = nextEntityId++,
                IsMillstone = true,
                Pos = pos,
                Vel = new Vector3d(anchor.FlowDir.x * 14.0, anchor.FlowDir.y * 14.0, 0.0),
                Radius = 3.2,
                Damage = dmg,
                Knockback = 26.0 * (1.0 + Build.BonusKnockback),
                Life = 12.0,
                HitsRemaining = 18
            });
        }
        ev?.DustBursts.Add(anchor.Position);
        return true;
    }

    public bool DropBridge(int side, AlpineEventLog? ev = null)
    {
        if (!Build.Castellan.AllowBridgeDrops) return false;
        bool fast = Build.HasRelic(AlpineRelicId.OneWayBridges);
        if (!Fortress.TryDropBridge(side, fast)) return false;

        BridgesDropped++;
        var spec = Fortress.Bridges[side].Spec;
        double pushMult = 1.0 + Build.BonusKnockback;

        // Every enemy standing on the dropping span plunges straight into the 44 m chasm!
        foreach (var e in Enemies)
        {
            if (!e.Alive) continue;
            if (spec.CenterX - spec.HalfWidth - 1.5 <= e.Pos.x &&
                e.Pos.x <= spec.CenterX + spec.HalfWidth + 1.5 &&
                e.Pos.y >= spec.SouthY - 1.0 &&
                e.Pos.y <= spec.NorthY + 1.0)
            {
                e.Airborne = true;
                e.FallStartZ = e.Pos.z;
                e.Vel = new Vector3d((rng.NextDouble() - 0.5) * 4.0 * pushMult, -3.0, -4.0);
                e.LastPushSource = AlpineKillSource.FallAbyss;
            }
        }
        RebuildNavigation();
        ev?.DustBursts.Add(new Vector3d(spec.CenterX, 0.5 * (spec.SouthY + spec.NorthY), spec.DeckZ));
        ev?.Toasts.Add($"{spec.Label} dropped!");
        return true;
    }

    public bool OpenSluice(int side, AlpineEventLog? ev = null)
    {
        if (!Build.Castellan.AllowSluices) return false;
        if (!Fluids.OpenSluice(side)) return false;
        var gate = Terrain.SluiceGates[side];
        ev?.DustBursts.Add(gate.Position);
        ev?.Toasts.Add($"{gate.Label} opened!");
        return true;
    }

    public bool BlowMainDam(AlpineEventLog? ev = null)
    {
        if (!Build.Castellan.AllowSluices) return false;
        if (!Fluids.BlowMainDam()) return false;
        ev?.TerrainDirty = true;
        ev?.DustBursts.Add(new Vector3d(Terrain.MainDamBreachCenter.x, Terrain.MainDamBreachCenter.y, AlpineTerrain.DamCrestZ));
        ev?.Toasts.Add("MAIN GLACIAL DAM BREACHED!");
        return true;
    }

    public bool PourPitch(int cauldronIdx, AlpineEventLog? ev = null)
    {
        if (!Build.Castellan.AllowPitch) return false;
        if (cauldronIdx < 0 || cauldronIdx >= Terrain.PitchCauldrons.Length) return false;
        if (PitchCooldowns[cauldronIdx] > 0.0) return false;

        var anchor = Terrain.PitchCauldrons[cauldronIdx];
        bool isAlch = Build.Castellan.Id == AlpineCastellanId.CliffAlchemist;
        PitchCooldowns[cauldronIdx] = isAlch ? 4.2 : 6.5;
        PitchPours++;

        double power = 1.0 + Build.BonusPitchPower + (isAlch ? 1.2 : 0.0) + Build.SynergyTier(AlpineTag.Pyro) * 0.35;
        Fluids.PourPitch(anchor.Position.xy, depth: 1.65 * Math.Min(2.4, power), radius: isAlch ? 26.0 : 16.0, igniteImmediately: true);
        ev?.FireBursts.Add(anchor.Position);
        return true;
    }

    public void Step(double dt, AlpineEventLog? ev = null)
    {
        SimClock += dt;
        for (int i = 0; i < 4; i++)
        {
            if (RockslideCooldowns[i] > 0.0) RockslideCooldowns[i] = Math.Max(0.0, RockslideCooldowns[i] - dt);
            if (MillstoneCooldowns[i] > 0.0) MillstoneCooldowns[i] = Math.Max(0.0, MillstoneCooldowns[i] - dt);
        }
        for (int i = 0; i < PitchCooldowns.Length; i++)
            if (PitchCooldowns[i] > 0.0) PitchCooldowns[i] = Math.Max(0.0, PitchCooldowns[i] - dt);
        if (LivingScreeCooldown > 0.0) LivingScreeCooldown = Math.Max(0.0, LivingScreeCooldown - dt);

        bool autoResetBridges = Build.Castellan.Id == AlpineCastellanId.ViaductMarshal || Build.HasRelic(AlpineRelicId.OneWayBridges);
        Fortress.StepBridges(dt, Build.HasRelic(AlpineRelicId.OneWayBridges), autoResetBridges);
        Fluids.Step(dt);

        if (Phase == AlpinePhase.Build && AutoCommanderEnabled && autoCommander != null)
        {
            autoCommander.DoBetweenWaveShopping(ev);
            StartNextWave(ev);
            return;
        }

        if (Phase != AlpinePhase.WaveActive) return;

        WaveElapsed += dt;
        navTimer += dt;
        if (wallVersionSeen != Fortress.Version || terrainVersionSeen != Terrain.Version || navTimer >= 1.25)
            RebuildNavigation();

        if (AutoCommanderEnabled && autoCommander != null)
            autoCommander.StepWave(dt, ev);

        StepSpawning(dt);
        StepBoulders(dt, ev);
        StepSweepers(dt, ev);
        StepBallistas(dt, ev);
        StepDefenders(dt, ev);
        StepEnemies(dt, ev);

        Enemies.RemoveAll(e => !e.Alive);

        if (KeepHp <= 0.0)
        {
            KeepHp = 0.0;
            Phase = AlpinePhase.Defeat;
            ev?.Toasts.Add("The High Alpine Keep has fallen!");
            return;
        }

        if (EnemiesRemainingToSpawn <= 0 && Enemies.Count == 0)
        {
            if (WaveNumber >= TotalWaves)
            {
                Phase = AlpinePhase.Victory;
                ev?.Toasts.Add($"Victory! {Build.Castellan.Name} held the Alpine Citadel!");
            }
            else
            {
                Phase = AlpinePhase.Build;
                int reward = 42 + WaveNumber * 12;
                Build.OnNextWaveBuildPhase(reward);
                ev?.Toasts.Add($"Wave {WaveNumber} cleared! +{reward} Stone for Quartermaster Shop.");
            }
        }
    }

    private void StepSpawning(double dt)
    {
        if (EnemiesRemainingToSpawn <= 0) return;
        spawnTimer -= dt;
        if (spawnTimer > 0.0) return;

        spawnTimer = Math.Max(0.28, 0.72 - WaveNumber * 0.07);
        int idx = EnemiesSpawnedThisWave++;
        EnemiesRemainingToSpawn--;

        int spawnSlot = idx % Terrain.EnemySpawnPoints.Length;
        int side = spawnSlot < 2 ? 0 : 1;
        var basePos = Terrain.EnemySpawnPoints[spawnSlot];
        var pos = new Vector3d(basePos.x + (rng.NextDouble() - 0.5) * 14.0, basePos.y + (rng.NextDouble() - 0.5) * 10.0, Terrain.SampleHeight(basePos.x, basePos.y));

        AlpineEnemyKind kind = PickEnemyKind(idx);
        var (hp, spd, mass) = EnemyStats(kind, WaveNumber);
        Enemies.Add(new AlpineEnemy
        {
            Id = nextEntityId++,
            Kind = kind,
            Side = side,
            Pos = pos,
            Hp = hp,
            MaxHp = hp,
            Speed = spd,
            Mass = mass
        });
    }

    private AlpineEnemyKind PickEnemyKind(int idx)
    {
        if (WaveNumber == TotalWaves && idx == 12) return AlpineEnemyKind.BossColossus;
        if (WaveNumber >= 4 && idx % 10 == 4) return AlpineEnemyKind.BatteringRam;
        if (WaveNumber >= 3 && idx % 8 == 3) return AlpineEnemyKind.Sapper;
        if (WaveNumber >= 2 && idx % 9 == 5) return AlpineEnemyKind.BatteringRam;
        if (WaveNumber >= 2 && idx % 7 == 2) return AlpineEnemyKind.PowderRunner;
        if (WaveNumber >= 3 && idx % 6 == 1) return AlpineEnemyKind.SiegeClimber;
        if (idx % 4 == 0) return AlpineEnemyKind.ShieldBearer;
        return AlpineEnemyKind.Raider;
    }

    private static (double Hp, double Speed, double Mass) EnemyStats(AlpineEnemyKind kind, int wave)
    {
        double scale = 1.0 + (wave - 1) * 0.16;
        return kind switch
        {
            AlpineEnemyKind.ShieldBearer => (190.0 * scale, 10.5, 1.4),
            AlpineEnemyKind.BatteringRam => (420.0 * scale, 8.8, 3.2),
            AlpineEnemyKind.Sapper => (135.0 * scale, 12.0, 0.9),
            AlpineEnemyKind.SiegeClimber => (145.0 * scale, 13.8, 0.85),
            AlpineEnemyKind.PowderRunner => (95.0 * scale, 16.5, 0.8),
            AlpineEnemyKind.BossColossus => (1250.0 * scale, 7.6, 4.5),
            _ => (115.0 * scale, 13.0, 1.0)
        };
    }

    private void StepBoulders(double dt, AlpineEventLog? ev)
    {
        for (int i = Boulders.Count - 1; i >= 0; i--)
        {
            var b = Boulders[i];
            b.Life -= dt;
            if (b.Life <= 0.0 || b.HitsRemaining <= 0)
            {
                if (!b.IsMillstone && b.Pos.y < 140.0)
                {
                    Terrain.AddRubbleMound(b.Pos.xy, 6.0, 32.0);
                    ev?.TerrainDirty = true;
                }
                Boulders.RemoveAt(i);
                continue;
            }

            var grad = Terrain.SampleGradient(b.Pos.x, b.Pos.y);
            double iceBoost = Fluids.SampleIceTimer(b.Pos.x, b.Pos.y) > 0.0 ? 1.75 : 1.0;
            // Accelerate downhill along steep alpine gradient!
            double accel = b.IsMillstone ? 22.0 : 18.0;
            b.Vel = new Vector3d(
                b.Vel.x - grad.x * accel * iceBoost * dt,
                b.Vel.y - grad.y * accel * iceBoost * dt,
                b.Vel.z - Gravity * dt);

            b.Pos += b.Vel * dt;
            double g = Terrain.SampleHeight(b.Pos.x, b.Pos.y);
            if (b.Pos.z - b.Radius <= g)
            {
                b.Pos = new Vector3d(b.Pos.x, b.Pos.y, g + b.Radius);
                if (b.Vel.z < -6.0)
                {
                    b.Vel = new Vector3d(b.Vel.x * 0.90, b.Vel.y * 0.90, -b.Vel.z * 0.28);
                    ev?.DustBursts.Add(b.Pos);
                }
                else
                {
                    b.Vel = new Vector3d(b.Vel.x * 0.97, b.Vel.y * 0.97, 0.0);
                }
            }

            double hSpd = Math.Sqrt(b.Vel.x * b.Vel.x + b.Vel.y * b.Vel.y);
            if (hSpd > 38.0)
            {
                double s = 38.0 / hSpd;
                b.Vel = new Vector3d(b.Vel.x * s, b.Vel.y * s, b.Vel.z);
            }
            b.SpinAngle += hSpd * dt / Math.Max(0.5, b.Radius);

            double hitR = b.Radius + 4.8;
            double hitR2 = hitR * hitR;
            var killSrc = b.IsMillstone ? AlpineKillSource.Millstone : AlpineKillSource.Avalanche;
            foreach (var e in Enemies)
            {
                if (!e.Alive) continue;
                if (e.Pos.DistanceSquared(b.Pos) > hitR2) continue;
                if (Math.Abs(e.Pos.z - b.Pos.z) > b.Radius + 6.0) continue;

                ApplyEnemyDamage(e, b.Damage, killSrc, ev);
                double kb = b.Knockback / Math.Max(0.7, e.Mass);
                var pushDir = hSpd > 1.0 ? new Vector2d(b.Vel.x, b.Vel.y).Normalized : new Vector2d(0.0, -1.0);
                // Bias push sideways on cliffs so millstones knock foes into the abyss!
                var perp = new Vector2d(-pushDir.y, pushDir.x) * (e.Pos.x >= 0 ? 1.0 : -1.0);
                var launch = (pushDir * 0.55 + perp * 0.65).Normalized;
                LaunchEnemy(e, new Vector3d(launch.x * kb, launch.y * kb, 8.5), killSrc);
                b.HitsRemaining--;
                if (b.HitsRemaining <= 0) break;
            }
        }
    }

    private void StepSweepers(double dt, AlpineEventLog? ev)
    {
        double speedMult = (Build.HasRelic(AlpineRelicId.CounterweightFury) || Build.Castellan.Id == AlpineCastellanId.ViaductMarshal) ? 2.0 : 1.0;
        double pushMult = (1.0 + Build.BonusKnockback) * speedMult;

        foreach (var sw in Sweepers)
        {
            if (!sw.Active) continue;
            sw.Angle = Math.Sin(SimClock * 1.9 * speedMult + sw.Anchor.Id * 1.3) * 1.15;
            if (sw.Cooldown > 0.0) { sw.Cooldown -= dt; continue; }

            var hit = Enemies.FirstOrDefault(e => e.Alive && !e.Airborne && e.Pos.xy.Distance(sw.Anchor.Position.xy) < 13.5 && Math.Abs(e.Pos.z - sw.Anchor.Position.z) < 8.0);
            if (hit == null) continue;

            sw.Cooldown = 2.6 / speedMult;
            var dir = sw.Anchor.FlowDir;
            foreach (var e in Enemies)
            {
                if (!e.Alive || e.Airborne) continue;
                if (e.Pos.xy.Distance(sw.Anchor.Position.xy) > 15.0 || Math.Abs(e.Pos.z - sw.Anchor.Position.z) > 9.0) continue;
                ApplyEnemyDamage(e, 40.0 * speedMult, AlpineKillSource.FallAbyss, ev);
                double kb = 22.0 * pushMult / Math.Max(0.8, e.Mass);
                LaunchEnemy(e, new Vector3d(dir.x * kb, dir.y * kb, 10.5), AlpineKillSource.FallAbyss);
            }
        }
    }

    private void StepBallistas(double dt, AlpineEventLog? ev)
    {
        double range = 165.0;
        double fireInterval = (Build.Castellan.Id == AlpineCastellanId.EyrieArchitect ? 0.62 : 0.95)
            / (1.0 + Build.SynergyTier(AlpineTag.Bastion) * 0.25);
        double dmg = (Build.HasRelic(AlpineRelicId.KillBoxSlits) ? 148.0 : 98.0) * (1.0 + Build.SynergyTier(AlpineTag.Bastion) * 0.22);

        var candidates = new List<(AlpineBallista Bal, AlpineEnemy Target)>();
        var segments = new List<(Vector3d From, Vector3d To)>();

        foreach (var bal in Ballistas)
        {
            if (bal.ShotFlashTimer > 0.0) bal.ShotFlashTimer = Math.Max(0.0, bal.ShotFlashTimer - dt);
            if (!bal.Enabled) continue;
            if (bal.Cooldown > 0.0) { bal.Cooldown -= dt; continue; }

            var targets = Enemies
                .Where(e => e.Alive && e.Pos.Distance(bal.Anchor.Position) <= range)
                .OrderByDescending(e => e.Pos.y)
                .Take(4)
                .ToList();
            foreach (var target in targets)
            {
                candidates.Add((bal, target));
                segments.Add((bal.Anchor.Position, target.Pos + new Vector3d(0.0, 0.0, 2.2)));
            }
        }

        if (segments.Count == 0) return;
        // Real 3D line-of-sight occlusion via geometry3Sharp MeshBatchQueries.IntersectBatch!
        var blocked = Fortress.BatchLineOfSightBlocked3D(segments);
        var fired = new HashSet<AlpineBallista>();
        for (int i = 0; i < candidates.Count; i++)
        {
            if (blocked[i]) continue;
            var (bal, target) = candidates[i];
            if (!target.Alive || !fired.Add(bal)) continue;
            bal.Cooldown = fireInterval;
            bal.LastTarget = target.Pos;
            bal.ShotFlashTimer = 0.22;
            ApplyEnemyDamage(target, dmg, AlpineKillSource.Ballista, ev);
            ev?.BallistaBolts.Add((bal.Anchor.Position, target.Pos + new Vector3d(0.0, 0.0, 2.2)));
        }
    }

    private void StepDefenders(double dt, AlpineEventLog? ev)
    {
        bool ffMagnet = Build.HasRelic(AlpineRelicId.FriendlyFireMagnet);
        double kbMult = (1.0 + Build.BonusKnockback)
            * (Build.Castellan.Id == AlpineCastellanId.ViaductMarshal ? 2.0 : 1.0)
            * (ffMagnet ? 1.85 : 1.0);

        foreach (var d in Defenders)
        {
            if (d.SwingFlashTimer > 0.0) d.SwingFlashTimer = Math.Max(0.0, d.SwingFlashTimer - dt);
            if (d.Cooldown > 0.0) d.Cooldown -= dt;

            bool cleanup = EnemiesRemainingToSpawn == 0 && AliveEnemies <= 5;
            double pursueR = Build.Castellan.Id == AlpineCastellanId.ViaductMarshal
                ? (cleanup ? 220.0 : 78.0)
                : 44.0;
            var target = Enemies
                .Where(e => e.Alive && !e.Airborne && e.Pos.Distance(d.HomePos) <= pursueR)
                .OrderBy(e => e.Pos.Distance(d.Pos))
                .FirstOrDefault();

            var goal = target != null ? target.Pos : d.HomePos;
            var toGoal = goal.xy - d.Pos.xy;
            if (toGoal.Length > 3.2)
            {
                var step = toGoal.Normalized * Math.Min(toGoal.Length, 19.0 * dt);
                double nx = d.Pos.x + step.x, ny = d.Pos.y + step.y;
                d.Pos = new Vector3d(nx, ny, Terrain.SampleHeight(nx, ny));
                d.FacingAngle = Math.Atan2(toGoal.y, toGoal.x);
            }

            if (target != null && d.Cooldown <= 0.0 && target.Pos.xy.Distance(d.Pos.xy) <= 7.5)
            {
                d.Cooldown = 1.05;
                d.SwingFlashTimer = 0.25;
                double meleeDmg = ffMagnet ? 12.0 : 58.0;
                ApplyEnemyDamage(target, meleeDmg, AlpineKillSource.StaffMelee, ev);

                // Parry-launch enemy sideways off the cliff edge or into allies for friendly-fire chain kills!
                double pushSign = d.Side == 0 ? -1.0 : 1.0;
                var launchDir = new Vector2d(pushSign * 0.90, -0.44).Normalized;
                double spd = 21.0 * kbMult / Math.Max(0.75, target.Mass);
                LaunchEnemy(target, new Vector3d(launchDir.x * spd, launchDir.y * spd, 11.0), AlpineKillSource.FallAbyss);

                // Friendly-fire bowling into nearby enemies
                foreach (var other in Enemies)
                {
                    if (!other.Alive || other.Id == target.Id) continue;
                    if (other.Pos.Distance(target.Pos) < 10.5)
                    {
                        ApplyEnemyDamage(other, ffMagnet ? 85.0 : 42.0, AlpineKillSource.FriendlyFire, ev);
                        LaunchEnemy(other, new Vector3d(launchDir.x * spd * 0.55, launchDir.y * spd * 0.55, 7.5), AlpineKillSource.FriendlyFire);
                    }
                }
            }
        }
    }

    private void StepEnemies(double dt, AlpineEventLog? ev)
    {
        bool bottomless = Build.HasRelic(AlpineRelicId.BottomlessChasm);
        bool thorns = Build.HasRelic(AlpineRelicId.RubbleThorns);
        double waterForceMult = (1.0 + Build.BonusWaterForce)
            * (Build.Castellan.Id == AlpineCastellanId.GlacierEngineer ? 1.85 : 1.0)
            * (1.0 + Build.SynergyTier(AlpineTag.Hydraulic) * 0.30);
        double pitchDpsMult = (1.0 + Build.BonusPitchPower)
            * (Build.Castellan.Id == AlpineCastellanId.CliffAlchemist ? 2.2 : 1.0)
            * (1.0 + Build.SynergyTier(AlpineTag.Pyro) * 0.30);

        foreach (var e in Enemies)
        {
            if (!e.Alive) continue;

            // Enemies flung past the outer cliff wings fall into the mountain abyss
            if (Math.Abs(e.Pos.x) > 225.0 || e.Pos.y < -280.0 || e.Pos.y > 260.0)
            {
                ApplyEnemyDamage(e, 9999.0, e.LastPushSource, ev);
                continue;
            }

            // Airborne parabolic fall & lethal cliff-impact physics
            if (e.Airborne)
            {
                e.Vel = new Vector3d(e.Vel.x * Math.Pow(0.88, dt), e.Vel.y * Math.Pow(0.88, dt), e.Vel.z - Gravity * dt);
                e.Pos += e.Vel * dt;
                double ground = Terrain.SampleHeight(e.Pos.x, e.Pos.y);
                if (Fortress.IsOnWalkableBridge(e.Pos.x, e.Pos.y, out double bridgeZ) && e.Vel.z < 0.0 && e.Pos.z >= bridgeZ - 2.0)
                    ground = Math.Max(ground, bridgeZ);

                if (e.Pos.z <= ground)
                {
                    double drop = Math.Max(0.0, e.FallStartZ - ground);
                    e.Pos = new Vector3d(e.Pos.x, e.Pos.y, ground);
                    e.Airborne = false;
                    e.Vel = Vector3d.Zero;
                    double threshold = bottomless ? 6.5 : 11.0;
                    if (drop >= threshold)
                    {
                        double dmg = (drop - threshold + 4.0) * (bottomless ? 38.0 : 28.0);
                        ApplyEnemyDamage(e, dmg, e.LastPushSource == AlpineKillSource.Water ? AlpineKillSource.Water : AlpineKillSource.FallAbyss, ev);
                        ev?.DustBursts.Add(e.Pos);
                    }
                }
                continue;
            }

            // Fluid & rubble hazards: enemies on intact viaduct bridges (44 m above chasm floor) are immune to pitch, fire, water, ice, and thorns below!
            bool onIntactBridge = Fortress.IsOnWalkableBridge(e.Pos.x, e.Pos.y, out _);
            bool aboveGroundFluids = onIntactBridge || (e.Pos.z > Terrain.SampleHeight(e.Pos.x, e.Pos.y) + 6.0);
            double pitchD = aboveGroundFluids ? 0.0 : Fluids.SamplePitchDepth(e.Pos.x, e.Pos.y);
            double fireT = aboveGroundFluids ? 0.0 : Fluids.SampleFireTimer(e.Pos.x, e.Pos.y);
            if (fireT > 0.0)
            {
                e.BurnTimer = Math.Max(e.BurnTimer, 3.6);
                ApplyEnemyDamage(e, 105.0 * pitchDpsMult * dt, AlpineKillSource.PitchFire, ev);
                if (!e.Alive) continue;
            }
            else if (e.BurnTimer > 0.0)
            {
                e.BurnTimer = Math.Max(0.0, e.BurnTimer - dt);
                ApplyEnemyDamage(e, 24.0 * pitchDpsMult * dt, AlpineKillSource.PitchFire, ev);
                if (!e.Alive) continue;
            }

            double waterD = aboveGroundFluids ? 0.0 : Fluids.SampleWaterDepth(e.Pos.x, e.Pos.y);
            if (waterD > 0.14)
            {
                var wv = Fluids.SampleWaterVelocity(e.Pos.x, e.Pos.y);
                double wSpd = wv.Length;
                if (wSpd > 1.8)
                {
                    double depthFactor = Math.Clamp((waterD - 0.10) / 0.45, 0.15, 1.0);
                    double push = Math.Min(28.0, wSpd * 0.95 * waterForceMult * depthFactor / Math.Max(0.7, e.Mass));
                    double px = e.Pos.x + wv.x / wSpd * push * dt;
                    double py = e.Pos.y + wv.y / wSpd * push * dt;
                    double nextG = Terrain.SampleHeight(px, py);
                    if (nextG < e.Pos.z - 2.0)
                    {
                        var src = (fireT > 0.0 || e.BurnTimer > 0.0) ? AlpineKillSource.PitchFire : AlpineKillSource.Water;
                        LaunchEnemy(e, new Vector3d(wv.x / wSpd * 12.0, wv.y / wSpd * 12.0, 3.0), src);
                        continue;
                    }
                    e.Pos = new Vector3d(px, py, nextG);
                }
                if (fireT <= 0.0 && e.BurnTimer <= 0.0)
                    ApplyEnemyDamage(e, (42.0 + waterD * 34.0) * waterForceMult * dt, AlpineKillSource.Water, ev);
                if (!e.Alive) continue;
            }

            if (thorns && !aboveGroundFluids && Terrain.Rubble[AlpineNavGrid.WorldToCell(e.Pos.x), AlpineNavGrid.WorldToCell(e.Pos.y)] > 0.25)
            {
                ApplyEnemyDamage(e, 26.0 * dt, AlpineKillSource.Avalanche, ev);
                if (!e.Alive) continue;
            }

            // Compute ground speed modifiers (glacial ice, sticky pitch)
            double speedMult = 1.0;
            if (pitchD > 0.08) speedMult *= 0.42;
            if (!aboveGroundFluids && Fluids.SampleIceTimer(e.Pos.x, e.Pos.y) > 0.0) speedMult *= 0.45;

            // Realistic enemy siege behavior at intact closed gates (no enemy may ghost through an intact gate!)
            if (e.AttackCooldown > 0.0) e.AttackCooldown -= dt;
            if (Fortress.IsPointNearIntactGate(e.Pos, 9.5, out var gate) && gate != null && e.Pos.y <= gate.Bounds.Max.y + 1.0)
            {
                double gx = Math.Clamp(e.Pos.x, gate.Bounds.Min.x + 3.5, gate.Bounds.Max.x - 3.5);
                if (e.AttackCooldown <= 0.0)
                {
                    if (e.Kind == AlpineEnemyKind.BossColossus)
                    {
                        e.AttackCooldown = 2.4;
                        var start = new Vector3d(gx, gate.Bounds.Min.y - 3.5, e.Pos.z + 2.6);
                        var into = new Vector3d(gx, gate.Bounds.Max.y + 3.5, e.Pos.z + 2.6);
                        var res = Fortress.ApplySweptBreach(start, into, 3.0, 3.2, nextEntityId++, Terrain);
                        RecordBreachResult(res, e.Side, ev);
                        if (res.BreachedVolume <= 0.5)
                            Fortress.MarkGateBreached(gate.Tier, gate.Side);
                    }
                    else if (e.Kind is AlpineEnemyKind.BatteringRam or AlpineEnemyKind.Sapper)
                    {
                        e.AttackCooldown = 4.0;
                        var start = new Vector3d(gx, gate.Bounds.Min.y - 3.5, e.Pos.z + 2.5);
                        var into = new Vector3d(gx, gate.Bounds.Max.y + 3.5, e.Pos.z + 2.5);
                        var res = Fortress.ApplySweptBreach(start, into, 2.2, 2.6, nextEntityId++, Terrain);
                        RecordBreachResult(res, e.Side, ev);
                        if (res.BreachedVolume <= 0.5)
                            Fortress.MarkGateBreached(gate.Tier, gate.Side);
                    }
                    else if (e.Kind == AlpineEnemyKind.PowderRunner)
                    {
                        double stressAdd = 0.85 / Math.Max(0.45, Fortress.GateDurabilityMultiplier);
                        gate.FractureStress += stressAdd;
                        var hitPt = new Vector3d(gx, gate.Bounds.Min.y + 1.0, e.Pos.z + 2.0);
                        var res = Fortress.ApplyChipImpact(hitPt, 3.8, nextEntityId++, Terrain);
                        RecordBreachResult(res, e.Side, ev);
                        if (gate.FractureStress >= 1.5)
                        {
                            var bRes = Fortress.ApplySweptBreach(
                                new Vector3d(gx, gate.Bounds.Min.y - 3.5, e.Pos.z + 2.5),
                                new Vector3d(gx, gate.Bounds.Max.y + 3.5, e.Pos.z + 2.5),
                                2.4, 2.8, nextEntityId++, Terrain);
                            RecordBreachResult(bRes, e.Side, ev);
                            Fortress.MarkGateBreached(gate.Tier, gate.Side);
                        }
                        ev?.FireBursts.Add(hitPt);
                        e.Hp = 0.0;
                    }
                    else
                    {
                        e.AttackCooldown = 2.6;
                        double prevStress = gate.FractureStress;
                        gate.FractureStress += 0.26 / Math.Max(0.45, Fortress.GateDurabilityMultiplier);
                        if (prevStress < 0.75 && gate.FractureStress >= 0.75)
                        {
                            var res = Fortress.ApplyChipImpact(new Vector3d(gx, gate.Bounds.Min.y + 1.0, e.Pos.z + 2.0), 3.0, nextEntityId++, Terrain);
                            RecordBreachResult(res, e.Side, ev);
                        }
                        else if (gate.FractureStress >= 1.5)
                        {
                            var bRes = Fortress.ApplySweptBreach(
                                new Vector3d(gx, gate.Bounds.Min.y - 3.5, e.Pos.z + 2.5),
                                new Vector3d(gx, gate.Bounds.Max.y + 3.5, e.Pos.z + 2.5),
                                2.2, 2.6, nextEntityId++, Terrain);
                            RecordBreachResult(bRes, e.Side, ev);
                            Fortress.MarkGateBreached(gate.Tier, gate.Side);
                        }
                    }
                }
                continue;
            }

            if (e.Pos.xy.Distance(e.LastCheckPos) < 1.8 * dt)
                e.StuckTimer += dt;
            else
            {
                e.StuckTimer = 0.0;
                e.LastCheckPos = e.Pos.xy;
            }

            double stepLen = e.Speed * speedMult * dt;
            double nx, ny, nz;
            Vector2d desiredDir;
            if (e.StuckTimer >= 2.5)
            {
                Vector2d stuckTarget;
                if (e.Pos.y < AlpineTerrain.BridgeSouthY + 6.0 && !Fortress.Bridges[e.Side].IsWalkable && Math.Abs(e.Pos.x) < 166.0)
                    stuckTarget = new Vector2d(e.Side == 0 ? -176.0 : 176.0, -188.0);
                else if (e.Pos.y < AlpineTerrain.Tier1WallY - 2.0)
                    stuckTarget = new Vector2d(e.Side == 0 ? -72.0 : 72.0, AlpineTerrain.Tier1WallY);
                else if (e.Pos.y < AlpineTerrain.Tier2WallY - 2.0)
                    stuckTarget = new Vector2d(0.0, AlpineTerrain.Tier2WallY);
                else
                    stuckTarget = new Vector2d(0.0, AlpineTerrain.KeepCenterY);

                desiredDir = stuckTarget - e.Pos.xy;
                if (desiredDir.LengthSquared > 1e-4) desiredDir.Normalize();
                else desiredDir = new Vector2d(0.0, 1.0);
                stepLen = Math.Max(stepLen, e.Speed * dt * 0.75);
                ResolveSafeStep(e, desiredDir, stepLen, out nx, out ny, out nz);
            }
            else
            {
                // Follow Dijkstra amphitheater flow field up bridges (or outer goat trails if dropped) -> switchbacks -> Keep
                desiredDir = Nav.SampleFlow(e.Pos.x, e.Pos.y);
                if (e.Pos.y < AlpineTerrain.BridgeSouthY + 6.0 && e.Pos.y > -220.0 && !Fortress.Bridges[e.Side].IsWalkable && Math.Abs(e.Pos.x) < 166.0)
                {
                    double trailX = e.Side == 0 ? -176.0 : 176.0;
                    desiredDir = new Vector2d(trailX - e.Pos.x, -188.0 - e.Pos.y).Normalized;
                }
                ResolveSafeStep(e, desiredDir, stepLen, out nx, out ny, out nz);
            }

            e.Pos = new Vector3d(nx, ny, nz);

            // Reached High Alpine Keep plateau!
            if (e.Pos.y >= AlpineTerrain.KeepCenterY - 14.0 && Math.Abs(e.Pos.x) < 38.0 && e.Pos.z >= AlpineTerrain.Tier3Z - 6.0)
            {
                double keepDmg = e.Kind switch
                {
                    AlpineEnemyKind.BossColossus => 24.0,
                    AlpineEnemyKind.BatteringRam => 12.0,
                    AlpineEnemyKind.PowderRunner => 10.0,
                    _ => 5.5
                };
                KeepHp = Math.Max(0.0, KeepHp - keepDmg);
                e.Hp = 0.0;
                ev?.DustBursts.Add(e.Pos);
            }
        }
    }

    private void RecordBreachResult(AlpineBreachResult res, int side, AlpineEventLog? ev)
    {
        if (res.BreachedVolume <= 0.5) return;
        TotalBreaches++;
        TotalBreachedVolume += res.BreachedVolume;
        ev?.WallMeshDirty = true;
        ev?.RemovedWallIds.AddRange(res.RemovedIds);
        ev?.AddedWallBlocks.AddRange(res.AddedBlocks);
        ev?.NewRubblePieces.AddRange(res.Rubble);
        if (Build.HasRelic(AlpineRelicId.LivingScree) && LivingScreeCooldown <= 0.0)
        {
            LivingScreeCooldown = 5.0;
            TriggerRockslide(side, ev);
        }
    }

    private void ResolveSafeStep(AlpineEnemy e, Vector2d desiredDir, double stepLen, out double nx, out double ny, out double nz)
    {
        bool TryPoint(double px, double py, out double pz)
        {
            px = Math.Clamp(px, -AlpineTerrain.HalfExtent + 8.0, AlpineTerrain.HalfExtent - 8.0);
            py = Math.Clamp(py, -AlpineTerrain.HalfExtent + 8.0, AlpineTerrain.HalfExtent - 8.0);
            if (Fortress.IsBlockedBySolidWall(px, py, pad: 0.4) || Fortress.IsBlockedByIntactGate(px, py, out _, padY: 0.6))
            {
                pz = 0.0;
                return false;
            }
            if (Fortress.IsOnWalkableBridge(px, py, out double deckZ))
            {
                pz = deckZ;
                return true;
            }
            double gz = Terrain.SampleHeight(px, py);
            // Refuse stepping into the open chasm floor (keep south abutment lip z ~24m traversable to back out)
            if (Terrain.IsInChasm(px, py) && gz < 12.0)
            {
                pz = 0.0;
                return false;
            }
            if (gz < e.Pos.z - 8.0)
            {
                pz = 0.0;
                return false;
            }
            pz = gz;
            return true;
        }

        // 1. Full desired step
        if (TryPoint(e.Pos.x + desiredDir.x * stepLen, e.Pos.y + desiredDir.y * stepLen, out double zFull))
        {
            nx = Math.Clamp(e.Pos.x + desiredDir.x * stepLen, -AlpineTerrain.HalfExtent + 8.0, AlpineTerrain.HalfExtent - 8.0);
            ny = Math.Clamp(e.Pos.y + desiredDir.y * stepLen, -AlpineTerrain.HalfExtent + 8.0, AlpineTerrain.HalfExtent - 8.0);
            nz = zFull;
            return;
        }

        // 2. Axis-separated Y-only slide (clears bastion outer corners)
        if (Math.Abs(desiredDir.y) > 0.05)
        {
            double ty = e.Pos.y + Math.Sign(desiredDir.y) * stepLen;
            if (TryPoint(e.Pos.x, ty, out double zY))
            {
                nx = e.Pos.x;
                ny = Math.Clamp(ty, -AlpineTerrain.HalfExtent + 8.0, AlpineTerrain.HalfExtent - 8.0);
                nz = zY;
                return;
            }
        }

        // 3. Axis-separated X-only slide (slides along curtain walls toward gates)
        if (Math.Abs(desiredDir.x) > 0.05)
        {
            double tx = e.Pos.x + Math.Sign(desiredDir.x) * stepLen;
            if (TryPoint(tx, e.Pos.y, out double zX))
            {
                nx = Math.Clamp(tx, -AlpineTerrain.HalfExtent + 8.0, AlpineTerrain.HalfExtent - 8.0);
                ny = e.Pos.y;
                nz = zX;
                return;
            }
        }

        // 4. Explicit lateral slide toward nearest gate opening or south goat trail
        double slideTargetX = e.Pos.y < AlpineTerrain.BridgeSouthY + 6.0
            ? (e.Pos.x < 0 ? -176.0 : 176.0)
            : e.Pos.y < AlpineTerrain.Tier1WallY - 2.0
                ? (e.Pos.x < 0 ? -72.0 : 72.0)
                : 0.0;
        double slideSign = Math.Abs(slideTargetX - e.Pos.x) < 2.0 ? 0.0 : Math.Sign(slideTargetX - e.Pos.x);
        if (slideSign != 0.0 && TryPoint(e.Pos.x + slideSign * stepLen, e.Pos.y, out double zSlide))
        {
            nx = Math.Clamp(e.Pos.x + slideSign * stepLen, -AlpineTerrain.HalfExtent + 8.0, AlpineTerrain.HalfExtent - 8.0);
            ny = e.Pos.y;
            nz = zSlide;
            return;
        }
        // If trapped on south chasm lip, step south onto solid valley ground
        if (e.Pos.y < AlpineTerrain.BridgeSouthY + 6.0 && e.Pos.y > -192.0 && TryPoint(e.Pos.x, e.Pos.y - stepLen, out double zBack))
        {
            nx = e.Pos.x;
            ny = e.Pos.y - stepLen;
            nz = zBack;
            return;
        }

        // Stay safely in place rather than phasing through intact masonry or dropping off a bridge
        nx = e.Pos.x;
        ny = e.Pos.y;
        nz = Fortress.IsOnWalkableBridge(e.Pos.x, e.Pos.y, out double curDeckZ) ? curDeckZ : Terrain.SampleHeight(e.Pos.x, e.Pos.y);
    }

    private void LaunchEnemy(AlpineEnemy e, Vector3d vel, AlpineKillSource src)
    {
        if (!e.Airborne)
            e.FallStartZ = e.Pos.z;
        e.Airborne = true;
        e.Vel = vel;
        e.LastPushSource = src;
    }

    private void ApplyEnemyDamage(AlpineEnemy e, double dmg, AlpineKillSource source, AlpineEventLog? ev)
    {
        if (!e.Alive) return;
        e.Hp -= dmg;
        if (e.Hp > 0.0) return;
        e.Hp = 0.0;
        KillCounts[source] = KillCounts.TryGetValue(source, out int c) ? c + 1 : 1;

        if (source == AlpineKillSource.PitchFire && Build.HasRelic(AlpineRelicId.MountainEcho))
        {
            ev?.FireBursts.Add(e.Pos);
            foreach (var other in Enemies)
            {
                if (!other.Alive || other.Id == e.Id) continue;
                if (other.Pos.Distance(e.Pos) < 12.0)
                {
                    var outDir = (other.Pos.xy - e.Pos.xy);
                    if (outDir.LengthSquared < 1e-4) outDir = new Vector2d(1.0, 0.0);
                    outDir.Normalize();
                    LaunchEnemy(other, new Vector3d(outDir.x * 16.0, outDir.y * 16.0, 9.0), AlpineKillSource.PitchFire);
                }
            }
        }
    }
}
