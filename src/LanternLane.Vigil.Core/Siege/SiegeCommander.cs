using g3;

namespace LanternLane.Vigil.Core.Siege;

public enum SiegeDoctrine
{
    Balanced = 0,
    BastionTraps = 1,
    FloodAttrition = 2,
    SortieCommand = 3
}

public enum CommanderPrepOrder
{
    FortifyBreaches = 0,
    MusterGarrison = 1,
    ArmTowerTraps = 2
}

public sealed record CommanderLogEntry(double Time, int Wave, string Text);

/// <summary>
/// Deterministic autonomous fortress commander for <see cref="SiegeMode.Commander"/> ("Belagerung Auto").
/// During active waves, 100% of artillery targeting, tower-trap detonation, sluice flood cycles,
/// masonry breach repairs, rubble-ramp clearing, ring-by-ring garrison fallback, and counter-sorties
/// run hands-free using the simulation's real physics, prices, and cooldowns.
/// </summary>
public sealed class SiegeCommander
{
    public const int MaxLogEntries = 8;
    public const double MusterBundleCost = 58.0;
    public const double ArmTrapsCost = 20.0;

    private readonly Random rng;
    private readonly List<CommanderLogEntry> autoLog = new();
    private readonly Dictionary<int, Vector2d> prevEnemyPos = new();
    private readonly Dictionary<int, Vector2d> enemyVel = new();
    private readonly Dictionary<int, double> towerShotCooldown = new();
    private readonly HashSet<int> wavePreNotchedTowers = new();
    private readonly int[] flankActiveRing = { 1, 1, 1, 1 };

    private double clock;
    private int lastSeenWave = -1;
    private double sluiceEvalTimer = 0.6;
    private double nwHoldTimer;
    private double seHoldTimer;
    private double nwCooldown;
    private double seCooldown;
    private double masonTimer = 2.4;
    private double pioneerTimer = 5.5;
    private double garrisonTimer = 0.8;
    private double recruitCooldown = 3.5;
    private double sortieCooldown = 7.0;
    private double autoBastionBonusTimer = 4.2;
    private int wavePreNotchCount;
    private int waveAutoBlocks;
    private int activeSortieDistrictId;
    private double activeSortieTimer;

    public bool Enabled { get; set; } = true;
    public SiegeDoctrine Doctrine { get; set; } = SiegeDoctrine.Balanced;
    public FlankDir? FocusFlank { get; set; }

    public IReadOnlyList<CommanderLogEntry> AutoLog => autoLog;

    public int ArtilleryShots { get; private set; }
    public int TowerTrapShots { get; private set; }
    public int AutoBlocksPlaced { get; private set; }
    public int SluiceCycles { get; private set; }
    public int RubbleClears { get; private set; }
    public int GarrisonOrders { get; private set; }
    public int SortiesLaunched { get; private set; }
    public int PrepOrdersExecuted { get; private set; }

    public SiegeCommander(uint seed)
    {
        rng = new Random(unchecked((int)(seed * 1597334677u + 3812015801u)));
    }

    public static string DoctrineTitle(SiegeDoctrine d) => d switch
    {
        SiegeDoctrine.BastionTraps => "Bollwerk & Fallen",
        SiegeDoctrine.FloodAttrition => "Flut & Zermürbung",
        SiegeDoctrine.SortieCommand => "Ausfall & Sturm",
        _ => "Ausgewogen"
    };

    public static string DoctrineSubtitle(SiegeDoctrine d) => d switch
    {
        SiegeDoctrine.BastionTraps => "Turmfallen · Frühe Mauerreparatur · Fokus auf Rammböcke & Türme",
        SiegeDoctrine.FloodAttrition => "Schleusen-Zyklen · Graben-Beschuss · Pioniere räumen Rampen",
        SiegeDoctrine.SortieCommand => "Große Garnison · Vorland-Ausfälle · Geordneter Ring-Rückzug",
        _ => "Rundum-Artillerie · Solides Mauerwerk · Dosierte Flutwellen"
    };

    public static string FocusLabel(FlankDir? flank) => flank switch
    {
        FlankDir.North => "Fokus: Nord",
        FlankDir.East => "Fokus: Ost",
        FlankDir.South => "Fokus: Süd",
        FlankDir.West => "Fokus: West",
        _ => "Fokus: Rundum 360°"
    };

    public static string FlankShort(FlankDir f) => f switch
    {
        FlankDir.North => "Nord",
        FlankDir.East => "Ost",
        FlankDir.South => "Süd",
        _ => "West"
    };

    public static string PrepOrderTitle(CommanderPrepOrder order) => order switch
    {
        CommanderPrepOrder.FortifyBreaches => "Tore & Breschen stützen",
        CommanderPrepOrder.MusterGarrison => "Wächter-Aufgebot (+2)",
        _ => "Turmfallen vorspannen"
    };

    public static double PrepOrderCost(CommanderPrepOrder order, SiegeSimulation sim) => order switch
    {
        CommanderPrepOrder.FortifyBreaches => sim.Waves.Progression.BlockStoneCost * 2.0,
        CommanderPrepOrder.MusterGarrison => MusterBundleCost,
        _ => ArmTrapsCost
    };

    public static double StoneReserve(SiegeDoctrine d) => d switch
    {
        SiegeDoctrine.BastionTraps => 18.0,
        SiegeDoctrine.FloodAttrition => 42.0,
        SiegeDoctrine.SortieCommand => 64.0,
        _ => 34.0
    };

    public void CycleFocusFlank()
    {
        FocusFlank = FocusFlank switch
        {
            null => FlankDir.North,
            FlankDir.North => FlankDir.East,
            FlankDir.East => FlankDir.South,
            FlankDir.South => FlankDir.West,
            _ => null
        };
    }

    private void Log(int wave, string text)
    {
        if (autoLog.Count > 0 && autoLog[^1].Text == text)
            return;
        autoLog.Add(new CommanderLogEntry(clock, wave, text));
        while (autoLog.Count > MaxLogEntries)
            autoLog.RemoveAt(0);
    }

    /// <summary>Executes one calm between-wave preparation decree at fair stone cost.</summary>
    public bool TryExecutePrepOrder(CommanderPrepOrder order, SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        if (sim.Waves.Phase != SiegePhase.Build)
            return false;

        switch (order)
        {
            case CommanderPrepOrder.FortifyBreaches:
            {
                double unitCost = sim.Waves.Progression.BlockStoneCost;
                if (sim.Waves.StoneBudget < unitCost) return false;
                int placed = 0;
                for (int i = 0; i < 2; i++)
                {
                    if (sim.Waves.StoneBudget < unitCost) break;
                    Vector3d spot;
                    if (!TryFindBestBreachToPatch(sim, out spot))
                    {
                        var flank = PickPreferredPrepFlank(sim, i);
                        var u = SiegeTerrain.FlankUnit(flank);
                        var t = new Vector2d(-u.y, u.x);
                        double r = sim.Terrain.ActiveOuterRadius - 2.6;
                        var xy = u * r + t * (i == 0 ? -5.0 : 5.0);
                        if (HasRepairPatchNear(sim.Wall, xy, 4.5))
                            continue;
                        spot = new Vector3d(xy.x, xy.y, sim.Terrain.TierZ(1) + 3.8);
                    }
                    if (!sim.TrySpendStone(unitCost)) break;
                    var block = sim.PlaceBlock(spot);
                    events?.PlacedBlocks.Add(block);
                    if (events != null) events.TerrainChanged = true;
                    AutoBlocksPlaced++;
                    placed++;
                }
                if (placed == 0) return false;
                PrepOrdersExecuted++;
                string msg = $"Erlass: {placed} Strebepfeiler gesetzt (-{placed * unitCost:0} m³)";
                Log(sim.Waves.WaveNumber, msg);
                events?.Toasts.Add(msg);
                return true;
            }

            case CommanderPrepOrder.MusterGarrison:
            {
                int cap = sim.Mode.IsGrandLayout() ? 20 : SiegeWaveDirector.MaxStaffDefenders;
                int room = cap - sim.Waves.AliveDefenderCount;
                if (room <= 0) return false;
                int toSpawn = Math.Min(2, room);
                double cost = toSpawn == 2 ? MusterBundleCost : MusterBundleCost * 0.5;
                if (!sim.TrySpendStone(cost)) return false;

                for (int i = 0; i < toSpawn; i++)
                {
                    var flank = PickPreferredPrepFlank(sim, i);
                    var u = SiegeTerrain.FlankUnit(flank);
                    var t = new Vector2d(-u.y, u.x);
                    var xy = u * (sim.Terrain.ActiveOuterRadius - 18.0) + t * (i == 0 ? -6.0 : 6.0);
                    var pos = new Vector3d(xy.x, xy.y, sim.Terrain.SampleHeight(xy.x, xy.y));
                    sim.Waves.SpawnOrRallyDefender(pos, sim.Terrain);
                }
                PrepOrdersExecuted++;
                GarrisonOrders++;
                string msg = $"Erlass: +{toSpawn} Stabwächter gemustert (-{cost:0} m³)";
                Log(sim.Waves.WaveNumber, msg);
                events?.Toasts.Add(msg);
                return true;
            }

            case CommanderPrepOrder.ArmTowerTraps:
            {
                if (sim.Waves.StoneBudget < ArmTrapsCost) return false;
                int armed = TryPreNotchOuterTowers(sim, maxTowers: 2, events);
                if (armed <= 0) return false;
                sim.TrySpendStone(ArmTrapsCost);
                PrepOrdersExecuted++;
                string msg = $"Erlass: {armed} Turmfalle{(armed == 1 ? "" : "n")} vorgespannt (-{ArmTrapsCost:0} m³)";
                Log(sim.Waves.WaveNumber, msg);
                events?.Toasts.Add(msg);
                return true;
            }
        }

        return false;
    }

    /// <summary>Performs doctrine-guided pre-wave maintenance within reserve limits, then starts the next wave.</summary>
    public void StartWaveWithAutoPrep(SiegeSimulation sim, SiegeStepEvents? events = null)
    {
        if (Enabled && sim.Waves.Phase == SiegePhase.Build)
        {
            PerformAutomaticBuildMaintenance(sim, events);
        }
        sim.Waves.StartNextWave(sim.Terrain, sim.Wall, events);
        if (Enabled)
            OnWaveBegan(sim, events);
    }

    private void PerformAutomaticBuildMaintenance(SiegeSimulation sim, SiegeStepEvents? events)
    {
        // Reseal open dams if reservoir dropped below 55% so full flood head builds before contact
        if (sim.NwDamBreached && sim.Water.ReservoirChargeFraction(true) < 0.55 && sim.ToggleNorthwestDam(events))
        {
            if (events != null) events.TerrainChanged = true;
            SluiceCycles++;
        }
        if (sim.SeDamBreached && sim.Water.ReservoirChargeFraction(false) < 0.55 && sim.ToggleSoutheastDam(events))
        {
            if (events != null) events.TerrainChanged = true;
            SluiceCycles++;
        }

        double reserve = StoneReserve(Doctrine);
        double blockCost = sim.Waves.Progression.BlockStoneCost;

        // Automatically patch up to 3 open breaches between waves while respecting doctrine reserve
        for (int i = 0; i < 3; i++)
        {
            if (sim.Waves.StoneBudget - blockCost < reserve) break;
            if (!TryFindBestBreachToPatch(sim, out var spot)) break;
            if (!sim.TrySpendStone(blockCost)) break;
            var b = sim.PlaceBlock(spot);
            events?.PlacedBlocks.Add(b);
            if (events != null) events.TerrainChanged = true;
            AutoBlocksPlaced++;
            Log(sim.Waves.WaveNumber, $"Vorbereitung: Bresche Ring {b.Tier} ({FlankShort(b.Flank)}) geschlossen");
        }

        if (Doctrine == SiegeDoctrine.BastionTraps && sim.Waves.StoneBudget - ArmTrapsCost >= reserve + 10.0)
        {
            int armed = TryPreNotchOuterTowers(sim, maxTowers: 1, events);
            if (armed > 0)
            {
                sim.TrySpendStone(ArmTrapsCost);
                Log(sim.Waves.WaveNumber, "Vorbereitung: Äußere Turmfalle vorgespannt");
            }
        }
        else if (Doctrine == SiegeDoctrine.SortieCommand)
        {
            double guardCost = sim.Waves.Progression.StaffGuardCost;
            if (sim.Waves.AliveDefenderCount < 8 && sim.Waves.StoneBudget - guardCost >= reserve)
            {
                var flank = PickPreferredPrepFlank(sim, 0);
                var xy = SiegeTerrain.FlankUnit(flank) * (sim.Terrain.ActiveOuterRadius - 16.0);
                var pos = new Vector3d(xy.x, xy.y, sim.Terrain.SampleHeight(xy.x, xy.y));
                var (spawned, _) = sim.DeployOrRallyStaffDefender(pos);
                if (spawned)
                {
                    GarrisonOrders++;
                    Log(sim.Waves.WaveNumber, $"Vorbereitung: Verstärkung am {FlankShort(flank)}-Tor");
                }
            }
        }
    }

    private FlankDir PickPreferredPrepFlank(SiegeSimulation sim, int slot)
    {
        if (FocusFlank.HasValue && slot == 0)
            return FocusFlank.Value;
        var recon = sim.Waves.GetNextWaveRecon();
        if (recon.Flanks.Length > 0)
            return recon.Flanks[slot % recon.Flanks.Length];
        return (FlankDir)(slot % 4);
    }

    private int TryPreNotchOuterTowers(SiegeSimulation sim, int maxTowers, SiegeStepEvents? events)
    {
        var recon = sim.Waves.GetNextWaveRecon();
        var preferredFlanks = new List<FlankDir>();
        if (FocusFlank.HasValue) preferredFlanks.Add(FocusFlank.Value);
        foreach (var f in recon.Flanks)
            if (!preferredFlanks.Contains(f)) preferredFlanks.Add(f);
        foreach (FlankDir f in Enum.GetValues<FlankDir>())
            if (!preferredFlanks.Contains(f)) preferredFlanks.Add(f);

        var candidates = sim.Wall.Blocks
            .Where(b => b.IsTower && b.Tier == 1 && !b.IsDamaged && b.Stability == null)
            .OrderBy(b => preferredFlanks.IndexOf(b.Flank))
            .ThenBy(b => Math.Min(Math.Abs(b.Bounds.Center.x), Math.Abs(b.Bounds.Center.y)))
            .ThenBy(b => b.Id)
            .ToList();

        int armed = 0;
        double baseZ = sim.Terrain.TierZ(1);
        double[] offsets = { 3.35, 3.65, 3.05 };
        double[] radii = { 4.25, 3.95, 4.45 };

        foreach (var tower in candidates)
        {
            if (armed >= maxTowers) break;
            var center = tower.Bounds.Center;
            var radial = center.xy.LengthSquared > 1.0 ? center.xy.Normalized : new Vector2d(0, 1);

            for (int k = 0; k < offsets.Length; k++)
            {
                var notchPt = new Vector3d(center.x + radial.x * offsets[k], center.y + radial.y * offsets[k], baseZ + 2.45);
                int seed = unchecked((int)(sim.Seed * 131u + (uint)tower.Id * 17u + (uint)k));
                var res = sim.Wall.ComputeImpact(notchPt, radii[k], seed, sim.Terrain, isPlayerShot: true);
                bool anyTopple = res.Rubble.Any(r => r.IsTopple);
                if (anyTopple || res.CollapsedCount > 0)
                    continue;
                bool stressed = res.AddedOrUpdatedBlocks.Any(ab =>
                    ab.IsTower && ab.Stability is { IsUnstable: false, StressFraction: >= 0.34 });
                if (!stressed)
                    continue;

                if (sim.Wall.TryCommitImpact(res))
                {
                    sim.RecordImpact(res, events);
                    events?.CommittedWallImpacts.Add(res);
                    if (events != null) events.TerrainChanged = true;
                    wavePreNotchedTowers.Add(tower.Id);
                    armed++;
                    break;
                }
            }
        }
        return armed;
    }

    private void OnWaveBegan(SiegeSimulation sim, SiegeStepEvents? events)
    {
        lastSeenWave = sim.Waves.WaveNumber;
        wavePreNotchCount = 0;
        waveAutoBlocks = 0;
        wavePreNotchedTowers.Clear();
        prevEnemyPos.Clear();
        enemyVel.Clear();
        towerShotCooldown.Clear();
        for (int i = 0; i < 4; i++) flankActiveRing[i] = 1;
        Log(sim.Waves.WaveNumber, $"Welle {sim.Waves.WaveNumber}: Doktrin '{DoctrineTitle(Doctrine)}' · {FocusLabel(FocusFlank)}");
        StepGarrison(sim, events ?? new SiegeStepEvents(), forceInitial: true);
    }

    public void Step(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
        if (!Enabled || dt <= 0.0) return;
        clock += dt;

        if (sim.Waves.Phase != SiegePhase.WaveActive)
            return;

        if (lastSeenWave != sim.Waves.WaveNumber)
        {
            // Also handles callers (tests, SiegeMeasure) that invoked Waves.StartNextWave directly
            if (sim.NwDamBreached && sim.Water.ReservoirChargeFraction(true) < 0.45 && sim.ToggleNorthwestDam(events))
            {
                events.TerrainChanged = true;
                SluiceCycles++;
            }
            if (sim.SeDamBreached && sim.Water.ReservoirChargeFraction(false) < 0.45 && sim.ToggleSoutheastDam(events))
            {
                events.TerrainChanged = true;
                SluiceCycles++;
            }
            OnWaveBegan(sim, events);
        }

        UpdateEnemyVelocities(dt, sim);
        TickCooldowns(dt);

        StepArtillery(dt, sim, events);
        StepSluices(dt, sim, events);
        StepMasons(dt, sim, events);
        StepPioneers(dt, sim, events);
        StepGarrisonLoop(dt, sim, events);
    }

    private void UpdateEnemyVelocities(double dt, SiegeSimulation sim)
    {
        double invDt = 1.0 / Math.Max(0.005, dt);
        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive)
            {
                prevEnemyPos.Remove(e.Id);
                enemyVel.Remove(e.Id);
                continue;
            }
            var cur = e.Pos.xy;
            if (e.Launched || e.Scaling)
            {
                prevEnemyPos[e.Id] = cur;
                enemyVel[e.Id] = Vector2d.Zero;
                continue;
            }
            if (prevEnemyPos.TryGetValue(e.Id, out var prev))
            {
                var raw = (cur - prev) * invDt;
                double len = raw.Length;
                if (len > 14.5) raw = raw * (14.5 / len);
                var old = enemyVel.GetValueOrDefault(e.Id);
                enemyVel[e.Id] = old * 0.55 + raw * 0.45;
            }
            prevEnemyPos[e.Id] = cur;
        }
    }

    private void TickCooldowns(double dt)
    {
        nwCooldown = Math.Max(0.0, nwCooldown - dt);
        seCooldown = Math.Max(0.0, seCooldown - dt);
        recruitCooldown = Math.Max(0.0, recruitCooldown - dt);
        sortieCooldown = Math.Max(0.0, sortieCooldown - dt);
        if (activeSortieTimer > 0.0)
        {
            activeSortieTimer = Math.Max(0.0, activeSortieTimer - dt);
            if (activeSortieTimer <= 0.0)
                activeSortieDistrictId = 0;
        }

        if (towerShotCooldown.Count > 0)
        {
            var keys = towerShotCooldown.Keys.ToList();
            foreach (int k in keys)
            {
                double next = towerShotCooldown[k] - dt;
                if (next <= 0.0) towerShotCooldown.Remove(k);
                else towerShotCooldown[k] = next;
            }
        }
    }

    private static double EstimateFlightTime(Vector3d origin, Vector3d target)
    {
        double dist = origin.Distance(target);
        return Math.Clamp(0.85 + dist * 0.0085, 0.90, 2.15);
    }

    private void StepArtillery(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
        bool hasBeacon = sim.Waves.HasDistrictPerk(DistrictPerk.WatchBeacon);
        double maxEngageR = sim.Mode.IsGrandLayout()
            ? (hasBeacon ? 520.0 : 485.0)
            : 245.0;

        // Secondary Auto-Bastions upgrade volley against high-priority bosses / catapults / siege towers
        if (sim.Waves.Progression.Has(SiegeUpgradeId.AutoBastions))
        {
            autoBastionBonusTimer -= dt;
            if (autoBastionBonusTimer <= 0.0)
            {
                int rank = sim.Waves.Progression.Rank(SiegeUpgradeId.AutoBastions);
                autoBastionBonusTimer = Math.Max(4.2, 7.6 - rank * 1.0);
                if (TryPickHighValueSecondaryTarget(sim, maxEngageR, out var secTarget))
                {
                    var secFlank = SiegeTerrain.ClassifyFlank(secTarget.x, secTarget.y);
                    secTarget = ApplySectorAimScatter(sim, secTarget, secFlank);
                    var secOrigin = sim.NextTrebuchetOrigin(secTarget);
                    events.CommanderShots.Add(new CommanderShotRequest(secOrigin, secTarget, SiegeSimulation.DefaultCraterRadius, HitsWall: false));
                    ArtilleryShots++;
                }
            }
        }

        if (!sim.CanFireTrebuchet)
            return;

        // 1. Highest tactical payoff: detonate a pre-stressed watchtower onto heavy enemies / clusters at its landing zone!
        if (TryPickTowerTrapDetonation(sim, out var trapOrigin, out var trapTarget, out var trapFlank))
        {
            sim.TryConsumeTrebuchetReload(ReloadSecondsForFlank(sim, trapFlank));
            events.CommanderShots.Add(new CommanderShotRequest(trapOrigin, trapTarget, SiegeSimulation.DefaultCraterRadius + 0.9, HitsWall: true, IsTowerTrap: true));
            ArtilleryShots++;
            TowerTrapShots++;
            Log(sim.Waves.WaveNumber, $"Turmfalle ausgelöst ({FlankShort(trapFlank)}-Sektor)!");
            return;
        }

        // 2. Opportunistic foreland pre-notching: while enemies are still marching far outside the moat, pre-notch an outer watchtower!
        int desiredPreNotches = Doctrine == SiegeDoctrine.BastionTraps ? 2 : Doctrine == SiegeDoctrine.Balanced ? 1 : 0;
        if (wavePreNotchCount < desiredPreNotches
            && sim.Waves.AliveCatapultCount == 0
            && TryPickForelandTowerPreNotch(sim, out var notchOrigin, out var notchTarget, out var notchFlank))
        {
            sim.TryConsumeTrebuchetReload(ReloadSecondsForFlank(sim, notchFlank));
            events.CommanderShots.Add(new CommanderShotRequest(notchOrigin, notchTarget, 4.25, HitsWall: true, IsTowerTrap: true));
            ArtilleryShots++;
            wavePreNotchCount++;
            Log(sim.Waves.WaveNumber, $"Turmfalle vorbereitet ({FlankShort(notchFlank)}-Mauer)");
            return;
        }

        // 3. Open-field salvo with moving-target velocity lead and friendly-wall safety check
        if (TryPickArtilleryTarget(sim, maxEngageR, out var origin, out var target, out string targetDesc))
        {
            var shotFlank = SiegeTerrain.ClassifyFlank(target.x, target.y);
            target = ApplySectorAimScatter(sim, target, shotFlank);
            origin = sim.NextTrebuchetOrigin(target);
            sim.TryConsumeTrebuchetReload(ReloadSecondsForFlank(sim, shotFlank));
            events.CommanderShots.Add(new CommanderShotRequest(origin, target, SiegeSimulation.DefaultCraterRadius, HitsWall: false));
            ArtilleryShots++;

            if (sim.Waves.Progression.Has(SiegeUpgradeId.TwinSalvo))
            {
                var scatter = PickWallSafeTwinOffset(sim, target);
                events.CommanderShots.Add(new CommanderShotRequest(origin, scatter, SiegeSimulation.DefaultCraterRadius, HitsWall: false));
                ArtilleryShots++;
            }

            if (targetDesc.Length > 0)
                Log(sim.Waves.WaveNumber, targetDesc);
        }
    }

    private bool IsFocusMisdirected(SiegeSimulation sim)
    {
        if (!FocusFlank.HasValue) return false;
        int total = 0, onFocus = 0;
        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive) continue;
            total++;
            if (e.Flank == FocusFlank.Value) onFocus++;
        }
        foreach (var c in sim.Waves.Catapults)
        {
            if (!c.Alive) continue;
            total += 2;
            if (c.Flank == FocusFlank.Value) onFocus += 2;
        }
        return total >= 4 && onFocus < total * 0.22;
    }

    private double ReloadSecondsForFlank(SiegeSimulation sim, FlankDir targetFlank)
    {
        double baseReload = (sim.Mode.IsGrandLayout() ? 6.3 : SiegeSimulation.TrebuchetReloadSeconds)
            * (sim.Works?.TrebuchetReloadScale() ?? 1.0);
        if (!FocusFlank.HasValue)
            return baseReload;
        if (targetFlank == FocusFlank.Value)
            return baseReload * 0.78;
        return baseReload * (IsFocusMisdirected(sim) ? 2.00 : 1.80);
    }

    private Vector3d ApplySectorAimScatter(SiegeSimulation sim, Vector3d target, FlankDir shotFlank)
    {
        if (sim.Waves.AliveEnemyCount <= 4)
            return target; // zero scatter during straggler mop-up
        double maxScatter = !FocusFlank.HasValue
            ? 2.6
            : shotFlank == FocusFlank.Value
                ? 1.1
                : (IsFocusMisdirected(sim) ? 15.0 : 13.0);
        double ang = rng.NextDouble() * Math.PI * 2.0;
        double dist = rng.NextDouble() * maxScatter;
        var cand = new Vector2d(target.x + Math.Cos(ang) * dist, target.y + Math.Sin(ang) * dist);
        if (IsSafeFromFriendlyWalls(sim.Wall, cand, 7.8))
            return new Vector3d(cand.x, cand.y, sim.Terrain.SampleHeight(cand.x, cand.y));
        return target;
    }

    private bool TryPickTowerTrapDetonation(SiegeSimulation sim, out Vector3d origin, out Vector3d target, out FlankDir flank)
    {
        origin = default;
        target = default;
        flank = FlankDir.North;

        var stressed = sim.Wall.GetStressedTowers(0.32);
        if (stressed.Count == 0)
            return false;

        double bestScore = Doctrine == SiegeDoctrine.BastionTraps ? 1.45 : 1.95;
        WallBlock? bestBlock = null;
        Vector3d bestTarget = default;
        Vector3d bestOrigin = default;

        foreach (var (block, info) in stressed)
        {
            if (towerShotCooldown.ContainsKey(block.Id))
                continue;

            var tipDir = info.TipDirection.LengthSquared > 1e-6
                ? info.TipDirection.Normalized
                : (block.Bounds.Center.xy.LengthSquared > 1.0 ? block.Bounds.Center.xy.Normalized : new Vector2d(0, 1));
            double reach = info.TowerHeight > 1.0 ? info.TowerHeight : 19.0;
            var landingXY = block.Bounds.Center.xy + tipDir * reach;
            var finishPt = new Vector3d(
                block.Bounds.Center.x + tipDir.x * 2.55,
                block.Bounds.Center.y + tipDir.y * 2.55,
                sim.Terrain.TierZ(block.Tier) + 2.2);
            var candOrigin = sim.NextTrebuchetOrigin(finishPt);
            double leadSeconds = EstimateFlightTime(candOrigin, finishPt) + SiegeSimulation.TowerFallDuration;

            double score = 0.0;
            foreach (var e in sim.Waves.Enemies)
            {
                if (!e.Alive || e.Launched) continue;
                var pred = PredictEnemyXY(e, leadSeconds, sim.Terrain);
                double d = Math.Min(pred.Distance(landingXY), e.Pos.xy.Distance(landingXY) * 1.12);
                if (d > 16.0) continue;
                double falloff = 1.0 - 0.35 * (d / 16.0);
                double w = e.IsBoss ? 6.0
                    : (e.Kind == EnemyKind.SiegeTower || e.Kind == EnemyKind.Breaker) ? 3.8
                    : (e.Kind == EnemyKind.BatteringRam || e.Kind == EnemyKind.ShieldBearer || e.Kind == EnemyKind.WarShaman) ? 2.1
                    : 1.05;
                score += w * falloff;
            }

            foreach (var def in sim.Waves.Defenders)
            {
                if (def.Alive && def.Pos.xy.Distance(landingXY) <= 13.0)
                    score -= 3.5;
            }

            if (FocusFlank.HasValue && block.Flank == FocusFlank.Value)
                score *= 1.35;

            if (score > bestScore)
            {
                bestScore = score;
                bestBlock = block;
                bestTarget = finishPt;
                bestOrigin = candOrigin;
            }
        }

        if (bestBlock == null)
            return false;

        towerShotCooldown[bestBlock.Id] = 4.2;
        origin = bestOrigin;
        target = bestTarget;
        flank = bestBlock.Flank;
        return true;
    }

    private bool TryPickForelandTowerPreNotch(SiegeSimulation sim, out Vector3d origin, out Vector3d target, out FlankDir flank)
    {
        origin = default;
        target = default;
        flank = FlankDir.North;

        double nearestEnemyR = double.PositiveInfinity;
        var flankCounts = new int[4];
        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive) continue;
            nearestEnemyR = Math.Min(nearestEnemyR, e.Pos.xy.Length);
            flankCounts[(int)e.Flank]++;
        }
        if (nearestEnemyR < sim.Terrain.ActiveMoatOuterR + 34.0 || double.IsInfinity(nearestEnemyR))
            return false;

        FlankDir bestFlank = FocusFlank ?? FlankDir.North;
        if (!FocusFlank.HasValue || flankCounts[(int)bestFlank] == 0)
        {
            int bestC = 0;
            for (int i = 0; i < 4; i++)
                if (flankCounts[i] > bestC) { bestC = flankCounts[i]; bestFlank = (FlankDir)i; }
            if (bestC == 0) return false;
        }

        // Skip if this flank already has a stressed outer tower
        if (sim.Wall.GetStressedTowers(0.30).Any(t => t.Block.Tier == 1 && t.Block.Flank == bestFlank))
            return false;

        var candidate = sim.Wall.Blocks
            .Where(b => b.IsTower && b.Tier == 1 && b.Flank == bestFlank && !b.IsDamaged && !wavePreNotchedTowers.Contains(b.Id))
            .OrderBy(b => Math.Abs(b.Bounds.Center.x) + Math.Abs(b.Bounds.Center.y))
            .FirstOrDefault();
        if (candidate == null)
            return false;

        var c = candidate.Bounds.Center;
        var radial = c.xy.LengthSquared > 1.0 ? c.xy.Normalized : SiegeTerrain.FlankUnit(bestFlank);
        var notchPt = new Vector3d(c.x + radial.x * 3.35, c.y + radial.y * 3.35, sim.Terrain.TierZ(1) + 2.45);
        wavePreNotchedTowers.Add(candidate.Id);
        towerShotCooldown[candidate.Id] = 3.5;
        origin = sim.NextTrebuchetOrigin(notchPt);
        target = notchPt;
        flank = bestFlank;
        return true;
    }

    private bool TryPickHighValueSecondaryTarget(SiegeSimulation sim, double maxEngageR, out Vector3d target)
    {
        target = default;
        var cat = sim.Waves.Catapults
            .Where(c => c.Alive && c.Pos.xy.Length <= maxEngageR + 24.0 && IsSafeFromFriendlyWalls(sim.Wall, c.Pos.xy, 8.5))
            .OrderBy(c => FocusFlank.HasValue && c.Flank == FocusFlank.Value ? 0 : 1)
            .ThenBy(c => c.Hp)
            .FirstOrDefault();
        if (cat != null)
        {
            target = cat.Pos;
            return true;
        }

        var heavy = sim.Waves.Enemies
            .Where(e => e.Alive && !e.Launched && (e.IsBoss || e.Kind == EnemyKind.SiegeTower || e.Kind == EnemyKind.WarShaman || e.Kind == EnemyKind.Breaker) && e.Pos.xy.Length <= maxEngageR)
            .OrderByDescending(e => e.IsBoss ? 3 : e.Kind == EnemyKind.SiegeTower ? 2 : 1)
            .ThenBy(e => e.Pos.xy.Length)
            .FirstOrDefault();
        if (heavy == null)
            return false;

        var origin = sim.NextTrebuchetOrigin(heavy.Pos);
        double tFlight = EstimateFlightTime(origin, heavy.Pos);
        var pred = PredictEnemyXY(heavy, tFlight * 0.85, sim.Terrain);
        if (!IsSafeFromFriendlyWalls(sim.Wall, pred, 8.5))
            pred = PushOutsideNearestWall(sim.Wall, pred, 9.0);
        if (!IsSafeFromFriendlyWalls(sim.Wall, pred, 7.5))
            return false;

        target = new Vector3d(pred.x, pred.y, sim.Terrain.SampleHeight(pred.x, pred.y));
        return true;
    }

    private bool TryPickArtilleryTarget(SiegeSimulation sim, double maxEngageR, out Vector3d origin, out Vector3d target, out string logDesc)
    {
        origin = default;
        target = default;
        logDesc = "";

        bool hasFoundry = sim.Waves.HasDistrictPerk(DistrictPerk.Foundry);
        bool hasBeacon = sim.Waves.HasDistrictPerk(DistrictPerk.WatchBeacon);
        double splashR = sim.Waves.Progression.TrebuchetSplashRadius(hasFoundry, hasBeacon) * 0.82;
        double splashR2 = splashR * splashR;

        var predicted = new List<(Vector2d Pos, double Weight, FlankDir Flank, string Label)>();

        foreach (var c in sim.Waves.Catapults)
        {
            if (!c.Alive || c.Pos.xy.Length > maxEngageR + 22.0) continue;
            double w = 5.2;
            if (Doctrine == SiegeDoctrine.BastionTraps) w *= 1.55;
            else if (Doctrine is SiegeDoctrine.FloodAttrition or SiegeDoctrine.SortieCommand) w *= 0.78;
            if (FocusFlank.HasValue)
                w *= c.Flank == FocusFlank.Value ? 1.85 : 0.36;
            predicted.Add((c.Pos.xy, w, c.Flank, $"Artillerie: Feind-Katapult ({FlankShort(c.Flank)})"));
        }

        double wallClearance = sim.Waves.AliveEnemyCount <= 4 ? 3.6 : 8.2;

        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive || e.Launched || e.Scaling) continue;
            double r = e.Pos.xy.Length;
            if (r > maxEngageR) continue;

            var estOrigin = sim.NextTrebuchetOrigin(e.Pos);
            double tFlight = EstimateFlightTime(estOrigin, e.Pos);
            var pred = PredictEnemyXY(e, tFlight * 0.86, sim.Terrain);
            if (!IsSafeFromFriendlyWalls(sim.Wall, pred, wallClearance + 0.3))
                pred = PushOutsideNearestWall(sim.Wall, pred, wallClearance + 0.6);

            double w = BaseThreatWeight(e);
            double urgency = 1.0 + Math.Clamp((sim.Terrain.ActiveMoatOuterR + 85.0 - r) / 230.0, 0.0, 0.95);
            w *= urgency;

            if (Doctrine == SiegeDoctrine.BastionTraps && (e.Kind == EnemyKind.SiegeTower || e.Kind == EnemyKind.Breaker || e.Kind == EnemyKind.BatteringRam))
                w *= 1.45;
            else if (Doctrine == SiegeDoctrine.FloodAttrition)
            {
                bool inMoatBand = r >= sim.Terrain.ActiveMoatInnerR - 8.0 && r <= sim.Terrain.ActiveMoatOuterR + 14.0;
                if (inMoatBand || (e.Kind == EnemyKind.PowderRunner && !e.FuseWet) || e.Kind == EnemyKind.WarShaman)
                    w *= 1.42;
            }
            else if (Doctrine == SiegeDoctrine.SortieCommand && (e.IsBoss || e.Kind == EnemyKind.WarShaman || e.Kind == EnemyKind.Grappler))
                w *= 1.45;

            if (FocusFlank.HasValue)
                w *= e.Flank == FocusFlank.Value ? 1.85 : 0.36;

            string lbl = e.IsBoss ? $"Artillerie: {SiegeWaveDirector.BossName(e.Kind)} ({FlankShort(e.Flank)})" : "";
            predicted.Add((pred, w, e.Flank, lbl));
        }

        if (predicted.Count == 0)
            return false;

        double bestScore = 0.0;
        Vector2d bestXY = default;
        string bestLabel = "";

        for (int i = 0; i < predicted.Count; i++)
        {
            var cand = predicted[i];
            if (!IsSafeFromFriendlyWalls(sim.Wall, cand.Pos, wallClearance))
                continue;

            double clusterScore = 0.0;
            Vector2d weightedPos = Vector2d.Zero;
            double posWeight = 0.0;
            for (int j = 0; j < predicted.Count; j++)
            {
                double d2 = predicted[j].Pos.DistanceSquared(cand.Pos);
                if (d2 > splashR2) continue;
                double falloff = 1.0 - 0.45 * Math.Sqrt(d2) / Math.Max(1.0, splashR);
                double contrib = predicted[j].Weight * falloff;
                clusterScore += contrib;
                weightedPos += predicted[j].Pos * contrib;
                posWeight += contrib;
            }

            // Avoid shelling right on top of dense friendly Kampfstab lines
            foreach (var def in sim.Waves.Defenders)
            {
                if (def.Alive && def.Pos.xy.Distance(cand.Pos) <= 7.0)
                    clusterScore *= 0.85;
            }

            var aimXY = posWeight > 1e-4 ? weightedPos / posWeight : cand.Pos;
            if (!IsSafeFromFriendlyWalls(sim.Wall, aimXY, wallClearance))
                aimXY = cand.Pos;

            if (clusterScore > bestScore)
            {
                bestScore = clusterScore;
                bestXY = aimXY;
                bestLabel = cand.Label;
            }
        }

        if (bestScore <= 0.0)
        {
            if (sim.Waves.AliveEnemyCount <= 3 && predicted.Count > 0)
            {
                var fallback = predicted.MaxBy(p => p.Weight);
                bestXY = PushOutsideNearestWall(sim.Wall, fallback.Pos, 2.5);
                bestLabel = fallback.Label;
            }
            else
            {
                return false;
            }
        }

        target = new Vector3d(bestXY.x, bestXY.y, sim.Terrain.SampleHeight(bestXY.x, bestXY.y));
        origin = sim.NextTrebuchetOrigin(target);
        logDesc = bestLabel;
        return true;
    }

    private Vector2d PredictEnemyXY(SiegeEnemy e, double seconds, SiegeTerrain terrain)
    {
        var vel = enemyVel.GetValueOrDefault(e.Id);
        var pred = e.Pos.xy + vel * seconds;
        double lim = terrain.WorldHalfExtent - 8.0;
        return new Vector2d(Math.Clamp(pred.x, -lim, lim), Math.Clamp(pred.y, -lim, lim));
    }

    private static double BaseThreatWeight(SiegeEnemy e)
    {
        if (e.IsBoss) return e.ExposedTimer > 0.0 ? 7.5 : 5.2;
        return e.Kind switch
        {
            EnemyKind.SiegeTower => 4.7,
            EnemyKind.WarShaman => 4.3,
            EnemyKind.Breaker => 3.9,
            EnemyKind.PowderRunner => e.FuseWet ? 1.4 : 3.7,
            EnemyKind.BatteringRam => 3.3,
            EnemyKind.ShieldBearer => 2.6,
            EnemyKind.Sapper => 2.4,
            EnemyKind.Grappler => 2.1,
            _ => 1.25
        };
    }

    private static bool IsSafeFromFriendlyWalls(SiegeWall wall, Vector2d xy, double clearance)
    {
        foreach (var b in wall.Blocks)
        {
            var box = b.Bounds;
            double dx = Math.Max(0.0, Math.Max(box.Min.x - xy.x, xy.x - box.Max.x));
            double dy = Math.Max(0.0, Math.Max(box.Min.y - xy.y, xy.y - box.Max.y));
            if (dx * dx + dy * dy < clearance * clearance)
                return false;
        }
        return true;
    }

    private static Vector2d PushOutsideNearestWall(SiegeWall wall, Vector2d xy, double clearance)
    {
        double r = xy.Length;
        var radial = r >= 1.0 ? xy / r : new Vector2d(0.0, 1.0);
        var tangent = new Vector2d(-radial.y, radial.x);
        double[] steps = { clearance, clearance + 3.5, clearance + 7.5, clearance + 12.0, clearance + 16.5 };
        Vector2d[] dirs = { radial, -radial, (radial + tangent * 0.5).Normalized, (radial - tangent * 0.5).Normalized, (-radial + tangent * 0.5).Normalized, (-radial - tangent * 0.5).Normalized };
        foreach (double d in steps)
        {
            foreach (var dir in dirs)
            {
                var cand = xy + dir * d;
                if (IsSafeFromFriendlyWalls(wall, cand, clearance * 0.92))
                    return cand;
            }
        }
        return xy;
    }

    private Vector3d PickWallSafeTwinOffset(SiegeSimulation sim, Vector3d primary)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            double ang = rng.NextDouble() * Math.PI * 2.0;
            double dist = 4.5 + rng.NextDouble() * 3.5;
            var cand = new Vector2d(primary.x + Math.Cos(ang) * dist, primary.y + Math.Sin(ang) * dist);
            if (IsSafeFromFriendlyWalls(sim.Wall, cand, 8.0))
                return new Vector3d(cand.x, cand.y, sim.Terrain.SampleHeight(cand.x, cand.y));
        }
        return primary;
    }

    private void StepSluices(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
        if (sim.NwDamBreached) nwHoldTimer = Math.Max(0.0, nwHoldTimer - dt);
        if (sim.SeDamBreached) seHoldTimer = Math.Max(0.0, seHoldTimer - dt);

        sluiceEvalTimer -= dt;
        if (sluiceEvalTimer > 0.0) return;
        sluiceEvalTimer = 1.0;

        double moatIn = sim.Terrain.ActiveMoatInnerR - 10.0;
        double moatOut = sim.Terrain.ActiveMoatOuterR + 30.0;
        double nwThreat = 0.0, seThreat = 0.0;

        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive || e.Launched || e.Scaling) continue;
            double r = e.Pos.xy.Length;
            if (r < moatIn || r > moatOut) continue;

            double w = e.Kind == EnemyKind.ShieldBearer ? 2.4
                : (e.Kind == EnemyKind.PowderRunner && !e.FuseWet) ? 2.4
                : e.IsBoss ? 2.0
                : SiegeWaveDirector.IsHeavyUnit(e.Kind) ? 1.4
                : 1.2;
            if (FocusFlank.HasValue && e.Flank == FocusFlank.Value)
                w *= 1.25;

            if (e.Flank is FlankDir.North or FlankDir.West) nwThreat += w;
            else seThreat += w;
        }

        double openThresh = Doctrine switch
        {
            SiegeDoctrine.FloodAttrition => 5.5,
            SiegeDoctrine.Balanced => 9.0,
            SiegeDoctrine.BastionTraps => 12.0,
            _ => 13.0
        };
        double minOpenCharge = Doctrine == SiegeDoctrine.FloodAttrition ? 0.52 : 0.72;
        double resealCd = Doctrine == SiegeDoctrine.FloodAttrition ? 26.0 : 45.0;
        double nwThresh = FocusFlank.HasValue && FocusFlank.Value is not (FlankDir.North or FlankDir.West) ? openThresh * 1.45 : openThresh;
        double seThresh = FocusFlank.HasValue && FocusFlank.Value is not (FlankDir.South or FlankDir.East) ? openThresh * 1.45 : openThresh;

        // NW Highland Reservoir sluice (North & West moat sectors)
        double nwCharge = sim.Water.ReservoirChargeFraction(isNorthwest: true);
        if (!sim.NwDamBreached)
        {
            if (nwCooldown <= 0.0 && nwCharge >= minOpenCharge && nwThreat >= nwThresh)
            {
                if (sim.ToggleNorthwestDam(events))
                {
                    events.TerrainChanged = true;
                    nwHoldTimer = Doctrine == SiegeDoctrine.FloodAttrition ? 13.5 : 10.5;
                    SluiceCycles++;
                    Log(sim.Waves.WaveNumber, "NW-Schleuse geöffnet — Flutwelle Nord/West!");
                }
            }
        }
        else if (nwHoldTimer <= 0.0 && (nwCharge <= 0.28 || nwThreat < 1.5))
        {
            if (sim.ToggleNorthwestDam(events))
            {
                events.TerrainChanged = true;
                nwCooldown = resealCd;
                SluiceCycles++;
                Log(sim.Waves.WaveNumber, "NW-Schleuse geschlossen (Stausee füllt nach)");
            }
        }

        // SE Highland Reservoir sluice (South & East moat sectors)
        double seCharge = sim.Water.ReservoirChargeFraction(isNorthwest: false);
        if (!sim.SeDamBreached)
        {
            if (seCooldown <= 0.0 && seCharge >= minOpenCharge && seThreat >= seThresh)
            {
                if (sim.ToggleSoutheastDam(events))
                {
                    events.TerrainChanged = true;
                    seHoldTimer = Doctrine == SiegeDoctrine.FloodAttrition ? 13.5 : 10.5;
                    SluiceCycles++;
                    Log(sim.Waves.WaveNumber, "SO-Schleuse geöffnet — Flutwelle Süd/Ost!");
                }
            }
        }
        else if (seHoldTimer <= 0.0 && (seCharge <= 0.28 || seThreat < 1.5))
        {
            if (sim.ToggleSoutheastDam(events))
            {
                events.TerrainChanged = true;
                seCooldown = resealCd;
                SluiceCycles++;
                Log(sim.Waves.WaveNumber, "SO-Schleuse geschlossen (Stausee füllt nach)");
            }
        }
    }

    private void StepMasons(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
        masonTimer -= dt;
        if (masonTimer > 0.0) return;

        bool hasTimber = sim.Waves.HasDistrictPerk(DistrictPerk.TimberMill);
        double baseCd = Doctrine switch
        {
            SiegeDoctrine.BastionTraps => 4.6,
            SiegeDoctrine.Balanced => 6.8,
            SiegeDoctrine.FloodAttrition => 9.4,
            _ => 10.4
        };
        masonTimer = baseCd * (hasTimber ? 0.82 : 1.0);

        int maxWavePatches = Doctrine switch
        {
            SiegeDoctrine.BastionTraps => 8,
            SiegeDoctrine.Balanced => 5,
            _ => 3
        };
        if (waveAutoBlocks >= maxWavePatches)
            return;

        double cost = sim.Waves.Progression.BlockStoneCost;
        if (sim.Waves.StoneBudget - cost < StoneReserve(Doctrine))
            return;

        if (!TryFindBestBreachToPatch(sim, out var patchSpot))
            return;

        if (!sim.TrySpendStone(cost))
            return;

        var block = sim.PlaceBlock(patchSpot);
        events.PlacedBlocks.Add(block);
        events.TerrainChanged = true;
        AutoBlocksPlaced++;
        waveAutoBlocks++;
        Log(sim.Waves.WaveNumber, $"Maurer schließen Bresche (Ring {block.Tier} {FlankShort(block.Flank)}, -{cost:0} m³)");
    }

    private bool TryFindBestBreachToPatch(SiegeSimulation sim, out Vector3d bestSpot)
    {
        bestSpot = default;
        var candidates = new List<(Vector3d Pos, int Tier, FlankDir Flank)>();

        foreach (var (pos, _) in sim.Wall.BreachSites)
        {
            double r = pos.xy.Length;
            int tier = sim.Terrain.Mode == SiegeMode.Toybox
                ? 1
                : sim.Terrain.Mode.IsGrandLayout()
                    ? (r > 127.0 ? 1 : r > 72.0 ? 2 : 3)
                    : (r > 88.0 ? 1 : r > 48.0 ? 2 : 3);
            var flank = SiegeTerrain.ClassifyFlank(pos.x, pos.y);
            if (FocusFlank.HasValue && tier < 3 && flank != FocusFlank.Value)
                continue;
            if (!sim.Nav.IsBlockedAt(pos.x, pos.y) && !HasRepairPatchNear(sim.Wall, pos.xy, 7.8))
                candidates.Add((new Vector3d(pos.x, pos.y, sim.Terrain.TierZ(tier) + 3.8), tier, flank));
        }

        int maxRings = sim.Terrain.ActiveRingCount;
        for (int tier = maxRings; tier >= 1; tier--)
        {
            double ringR = sim.Terrain.RingRadius(tier);
            double z = sim.Terrain.TierZ(tier) + 3.8;
            foreach (FlankDir f in Enum.GetValues<FlankDir>())
            {
                if (FocusFlank.HasValue && tier < 3 && f != FocusFlank.Value)
                    continue;
                if (!sim.Nav.HasBreachOnFlank(tier, f, sim.Terrain))
                    continue;
                if (TryLocateOpenRingGap(sim, tier, ringR, f, out var gapXY) && !HasRepairPatchNear(sim.Wall, gapXY, 7.8))
                    candidates.Add((new Vector3d(gapXY.x, gapXY.y, z), tier, f));
            }
        }

        if (candidates.Count == 0)
            return false;

        double bestScore = double.NegativeInfinity;
        foreach (var cand in candidates)
        {
            double score = cand.Tier == 3 ? 95.0 : cand.Tier == 2 ? 62.0 : 36.0;
            if (FocusFlank.HasValue)
                score += cand.Flank == FocusFlank.Value ? 48.0 : -24.0;

            double nearestEnemy = 400.0;
            foreach (var e in sim.Waves.Enemies)
            {
                if (!e.Alive) continue;
                double d = e.Pos.xy.Distance(cand.Pos.xy);
                if (d < nearestEnemy) nearestEnemy = d;
            }
            score += Math.Max(0.0, 42.0 - nearestEnemy * 0.22);

            if (score > bestScore)
            {
                bestScore = score;
                bestSpot = cand.Pos;
            }
        }

        return bestScore > double.NegativeInfinity;
    }

    private static bool TryLocateOpenRingGap(SiegeSimulation sim, int tier, double tierR, FlankDir flank, out Vector2d gapXY)
    {
        gapXY = default;
        bool toybox = sim.Terrain.Mode == SiegeMode.Toybox;
        bool commander = sim.Terrain.Mode.IsGrandLayout();
        int sides = toybox ? 12 : commander ? (tier == 1 ? 24 : tier == 2 ? 16 : 12) : (tier == 1 ? 16 : tier == 2 ? 12 : 8);
        double angleStep = Math.PI * 2.0 / sides;
        double baseAngle = flank switch
        {
            FlankDir.East => 0.0,
            FlankDir.North => Math.PI * 0.5,
            FlankDir.West => Math.PI,
            _ => -Math.PI * 0.5
        };

        // Prefer cardinal gate axis first, then sweep outward along the flank arc
        for (int k = 0; k <= 12; k++)
        {
            int sign = k % 2 == 0 ? 1 : -1;
            double offset = (k / 2) * (Math.PI / 48.0) * sign;
            double theta = baseAngle + offset;
            double rel = ((theta % angleStep) + angleStep) % angleStep;
            if (rel > angleStep * 0.5) rel -= angleStep;
            double polyR = tierR / Math.Cos(rel);
            double ux = Math.Cos(theta);
            double uy = Math.Sin(theta);
            bool isOpen = commander
                ? (!sim.Nav.IsBlockedAt(ux * (polyR - 3.1), uy * (polyR - 3.1))
                   && !sim.Nav.IsBlockedAt(ux * (polyR - 1.0), uy * (polyR - 1.0))
                   && !sim.Nav.IsBlockedAt(ux * (polyR + 1.0), uy * (polyR + 1.0))
                   && !sim.Nav.IsBlockedAt(ux * (polyR + 3.1), uy * (polyR + 3.1)))
                : !sim.Nav.IsBlockedAt(ux * polyR, uy * polyR);
            if (isOpen)
            {
                gapXY = new Vector2d(ux * polyR, uy * polyR);
                return true;
            }
        }
        return false;
    }

    private static bool HasRepairPatchNear(SiegeWall wall, Vector2d xy, double tol)
    {
        double tol2 = tol * tol;
        foreach (var b in wall.Blocks)
            if (b.IsRepairPatch && b.Bounds.Center.xy.DistanceSquared(xy) <= tol2)
                return true;
        return false;
    }

    private void StepPioneers(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
        pioneerTimer -= dt;
        if (pioneerTimer > 0.0) return;
        pioneerTimer = Doctrine == SiegeDoctrine.FloodAttrition ? 5.2 : 7.4;

        int cells = sim.Nav.GridCells;
        double bestScore = double.NegativeInfinity;
        Vector2d bestRamp = default;
        FlankDir bestFlank = FlankDir.North;
        bool found = false;

        for (int cy = 2; cy < cells - 2; cy++)
        {
            double y = sim.Terrain.CellCenterCoordAt(cy);
            for (int cx = 2; cx < cells - 2; cx++)
            {
                if (!sim.Nav.RubbleRamp[cx, cy]) continue;
                double x = sim.Terrain.CellCenterCoordAt(cx);
                var pt = new Vector2d(x, y);
                var flank = SiegeTerrain.ClassifyFlank(x, y);
                double r = pt.Length;
                double score = 300.0 - r;
                if (FocusFlank.HasValue && flank == FocusFlank.Value)
                    score += 45.0;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestRamp = pt;
                    bestFlank = flank;
                    found = true;
                }
            }
        }

        if (!found || !sim.TrySpendEarth(4.0))
            return;

        double brushR = sim.Waves.Progression.DigBrushRadius * 0.85;
        double brushD = Math.Min(3.2, sim.Waves.Progression.DigBrushDepth * 1.25);
        sim.Terrain.Dig(bestRamp, brushR, brushD, out double clearedRubble);
        if (clearedRubble > 0.0)
            sim.RecordRubbleSettled(clearedRubble * 0.55);
        sim.RebuildNavigation(rebuildVisibility: false);
        events.TerrainChanged = true;
        RubbleClears++;
        Log(sim.Waves.WaveNumber, $"Pioniere räumen Kletter-Rampe ({FlankShort(bestFlank)})");
    }

    private void StepGarrisonLoop(double dt, SiegeSimulation sim, SiegeStepEvents events)
    {
        garrisonTimer -= dt;
        if (garrisonTimer > 0.0) return;
        garrisonTimer = 1.6;
        StepGarrison(sim, events, forceInitial: false);
    }

    private void StepGarrison(SiegeSimulation sim, SiegeStepEvents events, bool forceInitial)
    {
        if (sim.Mode == SiegeMode.Toybox)
            return;

        var terrain = sim.Terrain;
        double outerR = terrain.RingRadius(1);
        double midR = terrain.RingRadius(2);
        double innerR = terrain.RingRadius(3);

        double baseFlankW = FocusFlank.HasValue ? 0.35 : 1.0;
        var flankWeight = new double[] { baseFlankW, baseFlankW, baseFlankW, baseFlankW };
        var flankInsideRing1 = new int[4];
        var flankInsideRing2 = new int[4];
        var flankTotal = new int[4];

        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive) continue;
            var f = SiegeTerrain.ClassifyFlank(e.Pos.x, e.Pos.y);
            int fi = (int)f;
            flankTotal[fi]++;
            double r = e.Pos.xy.Length;
            double unitW = e.IsBoss ? 4.5 : SiegeWaveDirector.IsHeavyUnit(e.Kind) ? 2.2 : 1.0;
            if (FocusFlank.HasValue && f != FocusFlank.Value)
                unitW *= 0.45;
            flankWeight[fi] += unitW;
            if (r < outerR - 8.0) flankInsideRing1[fi]++;
            if (r < midR - 6.0) flankInsideRing2[fi]++;
        }

        if (FocusFlank.HasValue)
            flankWeight[(int)FocusFlank.Value] += 11.5;

        // 1. Compute ring-by-ring defense line per flank
        var postRadius = new double[4];
        for (int fi = 0; fi < 4; fi++)
        {
            var f = (FlankDir)fi;
            int targetRing = 1;
            if (flankInsideRing2[fi] >= 1 || (sim.Nav.HasBreachOnFlank(2, f, terrain) && flankInsideRing1[fi] >= 2))
            {
                targetRing = 3;
                postRadius[fi] = Math.Max(15.0, innerR - 11.0);
            }
            else if (flankInsideRing1[fi] >= 2 || (sim.Nav.HasBreachOnFlank(1, f, terrain) && flankTotal[fi] >= 3))
            {
                targetRing = 2;
                postRadius[fi] = Math.Max(32.0, midR - 11.0);
            }
            else
            {
                var outpost = sim.Waves.Districts.FirstOrDefault(d => d.IsOutpost && d.Flank == f);
                if (Doctrine == SiegeDoctrine.SortieCommand
                    && outpost != null
                    && outpost.Owner != DistrictOwner.Enemy
                    && outpost.EnemiesInside is > 0 and <= 4
                    && !sim.Nav.HasBreachOnFlank(1, f, terrain))
                {
                    targetRing = 0;
                    postRadius[fi] = outpost.Center.xy.Length;
                }
                else
                {
                    targetRing = 1;
                    postRadius[fi] = Math.Max(46.0, outerR - 16.0);
                }
            }

            if (!forceInitial && targetRing > flankActiveRing[fi] && flankActiveRing[fi] > 0)
            {
                string ringName = targetRing == 2 ? "Wall Rose" : "Wall Sina";
                Log(sim.Waves.WaveNumber, $"Garnison {FlankShort(f)} zieht auf {ringName} zurück");
            }
            flankActiveRing[fi] = targetRing;
        }

        // 2. Assign living defenders across High Citadel emergency, active sorties, foreland outposts, and threatened rings
        var aliveDefs = sim.Waves.Defenders.Where(d => d.Alive).ToList();
        if (aliveDefs.Count > 0)
        {
            var activeSortieTarget = activeSortieTimer > 0.0 && activeSortieDistrictId > 0
                ? sim.Waves.Districts.FirstOrDefault(d => d.Id == activeSortieDistrictId && d.Owner != DistrictOwner.Defender)
                : null;
            if (activeSortieTarget == null && activeSortieDistrictId > 0)
            {
                activeSortieDistrictId = 0;
                activeSortieTimer = 0.0;
            }

            var forelandDefs = sim.Mode.IsGrandLayout()
                ? aliveDefs.Where(d => d.Pos.xy.Length > outerR + 8.0).ToList()
                : new List<SiegeStaffDefender>();
            var innerDefs = sim.Mode.IsGrandLayout()
                ? aliveDefs.Where(d => d.Pos.xy.Length <= outerR + 8.0).ToList()
                : aliveDefs;

            bool anyMoved = false;

            // 2a. Foreland sentries & sally detachments outside Wall Maria stay on Foreland Outposts
            if (forelandDefs.Count > 0)
            {
                var outposts = sim.Waves.Districts.Where(d => d.IsOutpost).ToList();
                var priorityOutpost = (activeSortieTarget is { IsOutpost: true } ? activeSortieTarget : null)
                    ?? outposts.Where(o => o.Owner != DistrictOwner.Defender && o.EnemiesInside <= 6).OrderBy(o => o.EnemiesInside).FirstOrDefault()
                    ?? outposts.OrderByDescending(o => o.EnemiesInside > 0 ? 2 : o.Owner == DistrictOwner.Defender ? 1 : 0).FirstOrDefault();

                for (int i = 0; i < forelandDefs.Count; i++)
                {
                    var fd = forelandDefs[i];
                    var curOutpost = outposts.OrderBy(o => o.Center.xy.DistanceSquared(fd.Pos.xy)).FirstOrDefault();
                    var destOutpost = (activeSortieTarget is { IsOutpost: true })
                        ? activeSortieTarget
                        : (curOutpost != null && curOutpost.Owner == DistrictOwner.Defender && curOutpost.EnemiesInside > 0)
                            ? curOutpost
                            : (priorityOutpost ?? curOutpost);
                    if (destOutpost == null) continue;
                    var u = SiegeTerrain.FlankUnit(destOutpost.Flank);
                    var t = new Vector2d(-u.y, u.x);
                    var post = destOutpost.Center.xy + t * (((i % 4) - 1.5) * 4.5);
                    if (fd.HomePos.xy.Distance(post) > 10.0)
                    {
                        fd.HomePos = new Vector3d(post.x, post.y, terrain.SampleHeight(post.x, post.y));
                        anyMoved = true;
                    }
                }
            }

            // 2b. Inner castle garrison across High Citadel emergency, active ward recapture, and ring lines
            if (innerDefs.Count > 0)
            {
                var desiredPosts = new List<Vector2d>(innerDefs.Count);

                // Emergency Citadel defense: whenever enemies enter the High Citadel capture circle, rush half the inner garrison to Keep!
                if (sim.Waves.CitadelEnemiesInside > 0)
                {
                    int citadelGuardCount = Math.Max(2, (innerDefs.Count + 1) / 2);
                    for (int i = 0; i < citadelGuardCount; i++)
                    {
                        double ang = i * (Math.PI * 2.0 / citadelGuardCount);
                        desiredPosts.Add(new Vector2d(Math.Cos(ang) * 12.0, Math.Sin(ang) * 12.0));
                    }
                }
                else if (activeSortieTarget is { IsOutpost: false })
                {
                    int wardSquad = Math.Min(innerDefs.Count, 4);
                    var u = SiegeTerrain.FlankUnit(activeSortieTarget.Flank);
                    var t = new Vector2d(-u.y, u.x);
                    for (int i = 0; i < wardSquad; i++)
                        desiredPosts.Add(activeSortieTarget.Center.xy + t * ((i - (wardSquad - 1) * 0.5) * 5.0));
                }

                int remaining = innerDefs.Count - desiredPosts.Count;
                if (remaining > 0)
                {
                    double totalW = flankWeight.Sum();
                    var slotsPerFlank = new int[4];
                    int assigned = 0;
                    for (int fi = 0; fi < 4; fi++)
                    {
                        int c = (int)Math.Floor(remaining * (flankWeight[fi] / Math.Max(1.0, totalW)));
                        slotsPerFlank[fi] = c;
                        assigned += c;
                    }
                    var rankedFlanks = Enumerable.Range(0, 4).OrderByDescending(fi => flankWeight[fi]).ToArray();
                    for (int rIdx = 0; assigned < remaining; rIdx++, assigned++)
                        slotsPerFlank[rankedFlanks[rIdx % 4]]++;

                    for (int fi = 0; fi < 4; fi++)
                    {
                        int count = slotsPerFlank[fi];
                        if (count <= 0) continue;
                        var f = (FlankDir)fi;
                        var u = SiegeTerrain.FlankUnit(f);
                        var t = new Vector2d(-u.y, u.x);
                        double rPost = flankActiveRing[fi] == 0 ? Math.Max(46.0, outerR - 14.0) : postRadius[fi];

                        for (int k = 0; k < count; k++)
                        {
                            double lateral = (k - (count - 1) * 0.5) * 7.5;
                            desiredPosts.Add(u * rPost + t * lateral);
                        }
                    }
                }

                var pool = new List<SiegeStaffDefender>(innerDefs);
                foreach (var post in desiredPosts)
                {
                    if (pool.Count == 0) break;
                    int bestIdx = 0;
                    double bestD2 = double.PositiveInfinity;
                    for (int i = 0; i < pool.Count; i++)
                    {
                        double d2 = pool[i].Pos.xy.DistanceSquared(post);
                        if (d2 < bestD2) { bestD2 = d2; bestIdx = i; }
                    }
                    var chosen = pool[bestIdx];
                    pool.RemoveAt(bestIdx);
                    if (chosen.HomePos.xy.Distance(post) > 11.0)
                    {
                        chosen.HomePos = new Vector3d(post.x, post.y, terrain.SampleHeight(post.x, post.y));
                        anyMoved = true;
                    }
                }
            }
            if (anyMoved) GarrisonOrders++;
        }

        // 3. Recruit replacement Kampfstab defenders when stone exceeds doctrine reserve
        int targetGarrison = Doctrine switch
        {
            SiegeDoctrine.SortieCommand => 13,
            SiegeDoctrine.Balanced => 9,
            _ => 8
        };
        double guardCost = sim.Waves.Progression.StaffGuardCost;
        double recruitReserve = StoneReserve(Doctrine) + (Doctrine == SiegeDoctrine.SortieCommand ? 6.0 : 22.0);
        if (!forceInitial
            && recruitCooldown <= 0.0
            && sim.Waves.AliveDefenderCount < targetGarrison
            && sim.Waves.StoneBudget - guardCost >= recruitReserve)
        {
            int topFlankIdx = Enumerable.Range(0, 4).OrderByDescending(fi => flankWeight[fi]).First();
            var topFlank = (FlankDir)topFlankIdx;
            var xy = SiegeTerrain.FlankUnit(topFlank) * Math.Min(postRadius[topFlankIdx], outerR - 14.0);
            var pos = new Vector3d(xy.x, xy.y, terrain.SampleHeight(xy.x, xy.y));
            var (spawned, _) = sim.DeployOrRallyStaffDefender(pos);
            if (spawned)
            {
                recruitCooldown = Doctrine == SiegeDoctrine.SortieCommand ? 4.2 : 6.8;
                GarrisonOrders++;
                Log(sim.Waves.WaveNumber, $"Stabwächter rekrutiert ({FlankShort(topFlank)}, -{guardCost:0} m³)");
            }
        }

        // 4. Automated counter-sortie to recapture lost castle wards or foreland outposts
        if (!forceInitial && sortieCooldown <= 0.0 && sim.Waves.CitadelEnemiesInside == 0)
        {
            int maxEnemyGuard = Doctrine == SiegeDoctrine.SortieCommand ? 7 : 4;
            var lostTarget = sim.Waves.Districts
                .Where(d => d.Id != 5 && d.Owner == DistrictOwner.Enemy && d.EnemiesInside <= maxEnemyGuard)
                .OrderByDescending(d => !d.IsOutpost)
                .ThenBy(d => d.EnemiesInside)
                .FirstOrDefault();

            if (lostTarget != null)
            {
                bool freeHorn = sim.Waves.Progression.Relics.StolenWarhorn && sim.Waves.Progression.FreeCounterAttackReady;
                double counterCost = sim.Waves.Progression.CounterAttackCost;
                double extraPad = Doctrine == SiegeDoctrine.SortieCommand ? 0.0 : 20.0;
                if (freeHorn || sim.Waves.StoneBudget - counterCost >= StoneReserve(Doctrine) + extraPad)
                {
                    var (launched, ok) = sim.LaunchCounterAttack(events, lostTarget);
                    if (ok && launched != null)
                    {
                        activeSortieDistrictId = launched.Id;
                        activeSortieTimer = 22.0;
                        sortieCooldown = Doctrine == SiegeDoctrine.SortieCommand ? 9.5 : 14.5;
                        SortiesLaunched++;
                        Log(sim.Waves.WaveNumber, $"Ausfall gestartet auf {launched.Name}!");
                    }
                }
            }
        }
    }
}
