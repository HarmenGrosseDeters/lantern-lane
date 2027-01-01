using g3;

namespace LanternLane.Vigil.Core.Siege;

public sealed record ShotPlan(
    int Id,
    Vector3d Start,
    Vector3d Target,
    double FlightTime,
    double ArcHeight,
    double CraterRadius,
    int Seed,
    bool HitsWall,
    bool IsEnemy = false,
    bool IsDirectKeepShot = false);

/// <summary>
/// Pure-C# simulation coordinator for both siege modes:
///   - Citadel: 512x512 m 360-degree 3-ring fortress with districts, bosses, upgrades, and dual dams.
///   - Toybox:  tight 1-ring "Kleine Festung" focused on 4 physical verbs and fewer, heavier threats.
/// </summary>
public sealed class SiegeSimulation
{
    public const double DefaultCraterRadius = 4.6;
    public const double BlockStoneCost = 20.0;
    public const double TrebuchetReloadSeconds = 5.0;
    public const double TowerFallDuration = 1.45;
    public const double ToyboxTimberCost = 18.0;
    public const double ToyboxBasaltCost = 28.0;

    public readonly record struct PendingTowerFall(
        Vector3d Origin,
        Vector3d ToppleDir,
        double TowerHeight,
        Vector3d LandingPoint,
        double RemainingSeconds,
        bool IsPlayerTriggered = false);

    public readonly uint Seed;
    public readonly SiegeMode Mode;
    public readonly SiegeTerrain Terrain;
    public readonly SiegeWater Water;
    public readonly SiegeWall Wall;
    public readonly SiegeNavGrid Nav;
    public readonly SiegeVisibility Visibility;
    public readonly SiegeWaveDirector Waves;
    public readonly SiegeCommander Commander;
    public readonly SiegeWorksState? Works;
    public readonly Vector3d CatapultOrigin;
    public readonly Vector3d KeepPos;
    public readonly Vector3d[] TrebuchetOrigins;
    public bool AutoDecideAll { get; set; }
    public ISiegeWorksPolicy? WorksPolicy { get; set; }
    private readonly Random worksPolicyRng;

    public int Hits { get; private set; }
    public int BlocksPlaced { get; private set; }
    public double TotalBreachedVolume { get; private set; }
    public int TotalCollapsedCount { get; private set; }
    public double LastBooleanMs { get; private set; }
    public bool NwDamBreached { get; private set; }
    public bool SeDamBreached { get; private set; }
    public double TrebuchetReloadRemaining { get; private set; }
    public bool CanFireTrebuchet => TrebuchetReloadRemaining <= 0.0;

    private readonly List<PendingTowerFall> pendingTowerFalls = new();
    public IReadOnlyList<PendingTowerFall> PendingTowerFalls => pendingTowerFalls;

    public readonly bool UseBackgroundNavigation;
    private readonly LatestAsyncRunner<FlowFieldInput, FlowFieldResult> flowRunner = new(SiegeNavGrid.ComputeFlowField);
    private readonly LatestAsyncRunner<VisibilityInput, VisibilityResult> visibilityRunner = new(SiegeVisibility.Compute);

    public bool HasPendingBackgroundWork => flowRunner.IsBusy || visibilityRunner.IsBusy;

    private int shotSeq;
    private double navRefreshTimer;

    public Vector3d PlayerCatapultOrigin => TrebuchetOrigins[0];

    public bool TryConsumeTrebuchetReload(double? customSeconds = null)
    {
        if (!CanFireTrebuchet) return false;
        TrebuchetReloadRemaining = customSeconds ?? TrebuchetReloadSeconds;
        return true;
    }

    public SiegeSimulation(uint seed = 7, SiegeMode mode = SiegeMode.Citadel, bool useBackgroundNavigation = false)
    {
        Seed = seed;
        Mode = mode;
        UseBackgroundNavigation = useBackgroundNavigation;
        worksPolicyRng = new Random(unchecked((int)(seed * 3266489917u + 668265263u)));
        Terrain = new SiegeTerrain(seed, mode);
        Water = new SiegeWater(Terrain);
        Wall = new SiegeWall(SiegeTerrain.Tier1Z, mode);
        Nav = new SiegeNavGrid(Terrain);
        Visibility = new SiegeVisibility();
        Waves = new SiegeWaveDirector(seed, mode);
        Commander = new SiegeCommander(seed);
        if (mode == SiegeMode.SiegeWorks)
        {
            Works = new SiegeWorksState(seed, Terrain);
            WorksPolicy = FocusedSiegeWorksPolicy.CreateBalanced();
            Works.ApplyPassiveModifiers(this);
        }
        Waves.InitArchers(Wall);
        Waves.InitDefenders(Terrain);

        double catZ = Terrain.SampleHeight(Terrain.CatapultSpot.x, Terrain.CatapultSpot.y);
        CatapultOrigin = new Vector3d(Terrain.CatapultSpot.x, Terrain.CatapultSpot.y, catZ + 6.0);

        KeepPos = new Vector3d(0.0, 0.0, Terrain.KeepBaseZ);
        double trebR = mode == SiegeMode.Toybox ? 11.5 : mode.IsGrandLayout() ? 25.0 : 18.0;
        double trebZ = mode == SiegeMode.Toybox
            ? Terrain.KeepBaseZ + 14.5
            : mode.IsGrandLayout()
                ? SiegeTerrain.CommanderTier3Z + 23.5
                : SiegeTerrain.Tier3Z + 22.0;
        TrebuchetOrigins = new[]
        {
            new Vector3d(0.0, trebR, trebZ),   // North bastion
            new Vector3d(trebR, 0.0, trebZ),   // East bastion
            new Vector3d(0.0, -trebR, trebZ),  // South bastion
            new Vector3d(-trebR, 0.0, trebZ)   // West bastion
        };

        // Initial load always builds navigation and visibility directly so frame 0 is valid.
        RebuildNavigationDirect();
    }

    public Vector3d NextTrebuchetOrigin(Vector3d? toward = null)
    {
        if (toward == null) return TrebuchetOrigins[0];
        var flank = SiegeTerrain.ClassifyFlank(toward.Value.x, toward.Value.y);
        return TrebuchetOrigins[(int)flank];
    }

    public (bool Spawned, bool Ok) DeployOrRallyStaffDefender(Vector3d pos)
    {
        int cap = Mode.IsGrandLayout() ? 20 : SiegeWaveDirector.MaxStaffDefenders;
        bool needsSpawn = Waves.AliveDefenderCount < cap;
        if (needsSpawn && !TrySpendStone(Waves.Progression.StaffGuardCost))
            return (false, false);
        bool spawned = Waves.SpawnOrRallyDefender(pos, Terrain);
        return (spawned, true);
    }

    public (SiegeDistrict? Target, bool Ok) LaunchCounterAttack(SiegeStepEvents? events = null, SiegeDistrict? preferredTarget = null)
    {
        bool usedFree = false;
        if (Waves.Progression.Relics.StolenWarhorn && Waves.Progression.FreeCounterAttackReady)
        {
            Waves.Progression.FreeCounterAttackReady = false;
            usedFree = true;
        }
        else if (!TrySpendStone(Waves.Progression.CounterAttackCost))
        {
            return (null, false);
        }
        var target = Waves.LaunchCounterAttack(Terrain, events, preferredTarget);
        if (usedFree)
            events?.Toasts.Add($"Kriegshorn-Gegenangriff auf {target.Name}! (FREI)");
        return (target, true);
    }

    private void RebuildNavigationDirect()
    {
        Nav.RebuildWallMask(Wall, Terrain);
        Nav.RebuildFlowField(Terrain, Water);
        Water.SyncWallBarriers(Wall, Nav);
        Visibility.Rebuild(Wall, Terrain, Nav);
        Waves.SyncArchers(Wall);
        navRefreshTimer = 0.0;
    }

    public void RequestFlowFieldRebuild()
    {
        var input = Nav.CaptureFlowFieldInput(Terrain, Water);
        flowRunner.Request(input);
    }

    public void RequestVisibilityRebuild()
    {
        var input = SiegeVisibility.CaptureInput(Wall, Terrain);
        visibilityRunner.Request(input);
    }

    public void PumpBackgroundWork()
    {
        if (flowRunner.TryTakeCompleted(out var flow))
            Nav.ApplyFlowField(flow);
        if (visibilityRunner.TryTakeCompleted(out var vis))
            Visibility.Apply(vis, Nav);
    }

    public void WaitForBackgroundWork()
    {
        flowRunner.WaitForIdle(Nav.ApplyFlowField);
        visibilityRunner.WaitForIdle(vis => Visibility.Apply(vis, Nav));
    }

    public void CancelBackgroundWork()
    {
        flowRunner.CancelAll();
        visibilityRunner.CancelAll();
    }

    public void RebuildNavigation(bool rebuildVisibility = true)
    {
        Nav.RebuildWallMask(Wall, Terrain);
        Water.SyncWallBarriers(Wall, Nav);
        Waves.SyncArchers(Wall);
        if (UseBackgroundNavigation)
        {
            RequestFlowFieldRebuild();
            if (rebuildVisibility) RequestVisibilityRebuild();
        }
        else
        {
            Nav.RebuildFlowField(Terrain, Water);
            if (rebuildVisibility) Visibility.Rebuild(Wall, Terrain, Nav);
        }
        navRefreshTimer = 0.0;
    }

    public ShotPlan PlanShot(Vector3d target, bool hitsWall, double radius = DefaultCraterRadius) =>
        PlanShotFrom(NextTrebuchetOrigin(target), target, hitsWall, isEnemy: false, radius);

    public ShotPlan PlanShotFrom(Vector3d origin, Vector3d target, bool hitsWall, bool isEnemy, double radius = DefaultCraterRadius, bool isDirectKeepShot = false)
    {
        int id = ++shotSeq;
        double dist = origin.Distance(target);
        double flight = Math.Clamp(0.85 + dist * 0.0085, 0.90, 2.15);
        double arc = Math.Clamp(16.0 + dist * 0.14, 18.0, 44.0);
        return new ShotPlan(id, origin, target, flight, arc, radius, unchecked((int)(Seed * 97 + id * 31)), hitsWall, isEnemy, isDirectKeepShot);
    }

    public static Vector3d SampleArc(in ShotPlan shot, double u)
    {
        double t = Math.Clamp(u, 0.0, 1.0);
        var p = Vector3d.Lerp(shot.Start, shot.Target, t);
        p.z += 4.0 * shot.ArcHeight * t * (1.0 - t);
        return p;
    }

    public void RecordImpact(WallImpactResult result, SiegeStepEvents? events = null)
    {
        Hits++;
        TotalBreachedVolume += result.BreachedVolume;
        TotalCollapsedCount += result.CollapsedCount;
        LastBooleanMs = result.ElapsedMs;
        Works?.ObserveWallImpact(result, this, events);

        var topplePieces = result.Rubble.Where(p => p.IsTopple).ToList();

        // Feature 2: Deposit permanent battlefield rubble mounds (barricades, ramps, moat dams) immediately
        // and queue toppling towers so their crush damage applies when they land at full tower-height reach!
        foreach (var piece in topplePieces)
        {
            double reach = piece.TowerHeight > 1.0 ? piece.TowerHeight : 18.0;
            var dir = piece.ToppleDir.LengthSquared > 1e-6 ? piece.ToppleDir.Normalized : new Vector3d(1.0, 0.0, 0.0);
            var landingXY = piece.Centroid.xy + dir.xy * reach;
            var landing = new Vector3d(landingXY.x, landingXY.y, Terrain.SampleHeight(landingXY.x, landingXY.y));
            Terrain.AddRubbleMound(landing.xy, radius: 9.0, volume: piece.Volume * 0.30);
            pendingTowerFalls.Add(new PendingTowerFall(piece.Centroid, dir, reach, landing, TowerFallDuration, piece.IsPlayerTriggered));
        }

        if (result.CollapsedCount > topplePieces.Count)
            Terrain.AddRubbleMound(result.HitPoint.xy, radius: 6.5, volume: Math.Min(result.BreachedVolume * 0.14, 120.0));

        // Physics-Combo Reward: Wall-Collapse Crush damages/kills enemies caught beneath collapsing or heavily breached masonry!
        // With 128-voxel carve tracking in approximate mode, repeat hits at the same spot yield BreachedVolume == 0,
        // so both exact and approximate modes apply identical fresh-breach masonry crush.
        if (result.CollapsedCount > topplePieces.Count || (topplePieces.Count == 0 && result.BreachedVolume > 120.0))
        {
            int crushed = Waves.ApplyCollapseCrush(result.HitPoint, 20.0, events);
            if (crushed > 0)
                events?.CrushImpacts.Add(result.HitPoint);
        }

        // In opt-in approximate mode, a non-destructive hit leaves all block Bounds and Meshes identical,
        // so skipping nav/visibility rebuilds changes nothing while avoiding redundant full-grid work.
        if (Wall.ApproximateWallImpacts
            && result.RemovedBlockIds.Count == result.AddedOrUpdatedBlocks.Count
            && result.CollapsedCount == 0
            && topplePieces.Count == 0
            && !result.NavOpeningChanged)
            return;

        // Update nav mask first so DetectAndTriggerSpillwaySurge sees exact newly opened cells!
        Nav.RebuildWallMask(Wall, Terrain);
        if (result.RemovedBlockIds.Count > 0 || result.BreachedVolume > 5.0)
        {
            var (triggered, surgeDir, headDiff) = Water.DetectAndTriggerSpillwaySurge(result.HitPoint.xy, Wall, Nav);
            if (triggered)
            {
                events?.SpillwaySurges.Add((result.HitPoint, surgeDir));
                Waves.ApplySpillwaySurge(result.HitPoint.xy, surgeDir, headDiff, events);
            }
        }
        else
        {
            Water.SyncWallBarriers(Wall, Nav);
        }

        if (UseBackgroundNavigation)
        {
            RequestFlowFieldRebuild();
            RequestVisibilityRebuild();
            navRefreshTimer = 0.0;
        }
        else if (!Wall.FractureVisualRubble && result.RemovedBlockIds.Count == 0 && navRefreshTimer < 0.75)
        {
            navRefreshTimer = Math.Max(navRefreshTimer, 0.75);
        }
        else
        {
            Nav.RebuildFlowField(Terrain, Water);
            Visibility.Rebuild(Wall, Terrain, Nav);
            navRefreshTimer = 0.0;
        }
        Waves.SyncArchers(Wall);
    }

    public void RecordRubbleSettled(double volume)
    {
        if (volume <= 0.0) return;
        if ((Mode == SiegeMode.Citadel || Mode.IsGrandLayout())
            && !Waves.HasDistrictPerk(DistrictPerk.Quarry)
            && !Waves.Progression.Has(SiegeUpgradeId.MasterMasons))
            return;
        double salvaged = Math.Min(5.0, volume * 0.15);
        if (Mode.IsGrandLayout())
        {
            double remaining = Math.Max(0.0, Waves.Progression.WaveRubbleSalvageCap - Waves.WaveRubbleSalvaged);
            salvaged = Math.Min(salvaged, remaining);
            if (salvaged <= 0.0) return;
        }
        Waves.StoneBudget += salvaged;
        Waves.RecordRubbleSalvage(salvaged);
    }

    public double ImpactTerrain(Vector3d target, double radius = 9.0, double depth = 4.5)
    {
        Hits++;
        double vol = Terrain.Dig(target.xy, radius, depth, out double clearedRubble);
        if (!Mode.IsGrandLayout())
        {
            RebuildNavigation(rebuildVisibility: false);
            return vol;
        }
        if (clearedRubble > 0.0)
        {
            Nav.RebuildWallMask(Wall, Terrain);
            Water.SyncWallBarriers(Wall, Nav);
        }
        if (UseBackgroundNavigation)
            RequestFlowFieldRebuild();
        else
            navRefreshTimer = Math.Max(navRefreshTimer, 0.95);
        return vol;
    }

    public int ApplyBoulderSplash(Vector3d center, double radius, double damage, SiegeStepEvents? events = null) =>
        Waves.ApplySplash(center, radius, damage, events);

    /// <summary>Breaches the Northwest High Mountain Reservoir dam rim so water cascades straight into the circular moat!</summary>
    public void BreachDam()
    {
        var start = Mode == SiegeMode.Toybox
            ? new Vector2d(-68.0, 66.0)
            : Mode.IsGrandLayout()
                ? new Vector2d(-240.0, 230.0)
                : new Vector2d(-144.0, 138.0);
        var end = Mode == SiegeMode.Toybox
            ? new Vector2d(-48.0, 48.0)
            : Mode.IsGrandLayout()
                ? new Vector2d(-136.0, 136.0)
                : new Vector2d(-92.0, 92.0);
        double brush = Mode == SiegeMode.Toybox ? 14.0 : Mode.IsGrandLayout() ? 30.0 : 24.0;
        double startZ = Mode == SiegeMode.Toybox ? 8.0 : Mode.IsGrandLayout() ? 14.5 : 10.5;
        int steps = Mode.IsGrandLayout() ? 12 : 9;
        for (int i = 0; i <= steps; i++)
        {
            double t = i / (double)steps;
            var pt = Vector2d.Lerp(start, end, t);
            double targetZ = startZ * (1.0 - t) + 0.3 * t;
            double curZ = Terrain.SampleHeight(pt.x, pt.y);
            if (curZ > targetZ)
                Terrain.Dig(pt, brush, curZ - targetZ + 2.5);
        }
        NwDamBreached = true;
    }

    /// <summary>Breaches the Southeast High Mountain Reservoir dam rim so water cascades straight into the circular moat!</summary>
    public void BreachMiddleDam()
    {
        var start = Mode == SiegeMode.Toybox
            ? new Vector2d(68.0, -66.0)
            : Mode.IsGrandLayout()
                ? new Vector2d(240.0, -230.0)
                : new Vector2d(144.0, -138.0);
        var end = Mode == SiegeMode.Toybox
            ? new Vector2d(48.0, -48.0)
            : Mode.IsGrandLayout()
                ? new Vector2d(136.0, -136.0)
                : new Vector2d(92.0, -92.0);
        double brush = Mode == SiegeMode.Toybox ? 14.0 : Mode.IsGrandLayout() ? 30.0 : 24.0;
        double startZ = Mode == SiegeMode.Toybox ? 7.5 : Mode.IsGrandLayout() ? 13.8 : 10.0;
        int steps = Mode.IsGrandLayout() ? 12 : 9;
        for (int i = 0; i <= steps; i++)
        {
            double t = i / (double)steps;
            var pt = Vector2d.Lerp(start, end, t);
            double targetZ = startZ * (1.0 - t) + 0.3 * t;
            double curZ = Terrain.SampleHeight(pt.x, pt.y);
            if (curZ > targetZ)
                Terrain.Dig(pt, brush, curZ - targetZ + 2.5);
        }
        SeDamBreached = true;
    }

    public bool ToggleNorthwestDam(SiegeStepEvents? events = null)
    {
        if (!NwDamBreached)
        {
            BreachDam();
            if (events != null) events.TerrainChanged = true;
            events?.Toasts.Add("Nordwest-Damm gesprengt — Flutwelle im Ringgraben!");
            return true;
        }
        bool canReseal = Mode == SiegeMode.Toybox || Waves.Progression.CanResealDams(Waves.HasDistrictPerk(DistrictPerk.Waterworks));
        if (!canReseal)
        {
            events?.Toasts.Add("Damm bereits gesprengt! (II Ost-Bezirk / Eisenschleusen nötig)");
            return false;
        }
        if (Terrain.RestoreDamRim(isNorthwest: true))
        {
            NwDamBreached = false;
            if (events != null) events.TerrainChanged = true;
            events?.Toasts.Add("NW-Schleuse geschlossen — Wasser staut wieder!");
            return true;
        }
        return false;
    }

    public bool ToggleSoutheastDam(SiegeStepEvents? events = null)
    {
        if (!SeDamBreached)
        {
            BreachMiddleDam();
            if (events != null) events.TerrainChanged = true;
            events?.Toasts.Add("Südost-Damm gesprengt — Flutwelle von Süden!");
            return true;
        }
        bool canReseal = Mode == SiegeMode.Toybox || Waves.Progression.CanResealDams(Waves.HasDistrictPerk(DistrictPerk.Waterworks));
        if (!canReseal)
        {
            events?.Toasts.Add("Damm bereits gesprengt! (II Ost-Bezirk / Eisenschleusen nötig)");
            return false;
        }
        if (Terrain.RestoreDamRim(isNorthwest: false))
        {
            SeDamBreached = false;
            if (events != null) events.TerrainChanged = true;
            events?.Toasts.Add("SO-Schleuse geschlossen — Wasser staut wieder!");
            return true;
        }
        return false;
    }

    /// <summary>Reseals the NW or SE dam rim cleanly (used by Siege Works flood counter-work).</summary>
    public bool ResealDam(bool isNorthwest, SiegeStepEvents? events = null)
    {
        if (isNorthwest && !NwDamBreached) return true;
        if (!isNorthwest && !SeDamBreached) return true;
        if (!Terrain.RestoreDamRim(isNorthwest)) return false;
        if (isNorthwest) NwDamBreached = false;
        else SeDamBreached = false;
        if (events != null) events.TerrainChanged = true;
        return true;
    }

    public void ConnectMoatToRiver()
    {
        var p0 = new Vector2d(0.0, Terrain.ActiveMoatInnerR + 9.0);
        var p1 = new Vector2d(0.0, Terrain.RiverCenterY(0.0));
        for (int i = 0; i <= 4; i++)
            Terrain.Dig(Vector2d.Lerp(p0, p1, i / 4.0), 10.0, 5.5);
    }

    public bool TrySpendStone(double volume)
    {
        if (Waves.SandboxMode) return true;
        if (Waves.StoneBudget < volume) return false;
        Waves.StoneBudget -= volume;
        return true;
    }

    public bool TrySpendEarth(double volume)
    {
        if (Waves.SandboxMode) return true;
        if (Waves.EarthBudget <= 0.01) return false;
        Waves.EarthBudget = Math.Max(0.0, Waves.EarthBudget - volume);
        return true;
    }

    public WallBlock PlaceBlock(Vector3d center, bool forceBasalt = false)
    {
        BlocksPlaced++;
        bool isBasalt = forceBasalt || Waves.Progression.Has(SiegeUpgradeId.BasaltMasonry);
        var block = Wall.AddBlock(center, Terrain, isBasalt);
        RebuildNavigation(rebuildVisibility: true);
        return block;
    }

    public void StepWater(double dt)
    {
        double refill = Mode == SiegeMode.Toybox
            ? 1.5
            : Waves.Progression.SpringRefillMultiplier(
                Waves.HasDistrictPerk(DistrictPerk.Waterworks),
                Waves.HasDistrictPerk(DistrictPerk.RiverWeir));
        if (Works != null)
            refill *= Works.ReservoirRefillBonus();
        Water.Step(dt, refill);
    }

    public SiegeStepEvents StepBattle(double dt)
    {
        double clampedDt = Math.Clamp(dt, 0.0, 0.1);
        TrebuchetReloadRemaining = Math.Max(0.0, TrebuchetReloadRemaining - clampedDt);
        navRefreshTimer += dt;
        if (navRefreshTimer >= 1.2)
        {
            if (UseBackgroundNavigation) RequestFlowFieldRebuild();
            else Nav.RebuildFlowField(Terrain, Water);
            navRefreshTimer = 0.0;
        }
        var events = Waves.Step(dt, Terrain, Water, Wall, Nav, KeepPos, Visibility);
        if (Mode.IsGrandLayout() && (Works == null || Works.Phase == SiegeWorksPhase.Assault))
            Commander.Step(clampedDt, this, events);

        for (int i = pendingTowerFalls.Count - 1; i >= 0; i--)
        {
            var fall = pendingTowerFalls[i];
            double left = fall.RemainingSeconds - clampedDt;
            if (left <= 0.0)
            {
                pendingTowerFalls.RemoveAt(i);
                Waves.ApplyTowerToppleCrush(fall.LandingPoint, 15.0, events, fall.IsPlayerTriggered);
                events.CrushImpacts.Add(fall.LandingPoint);
            }
            else
            {
                pendingTowerFalls[i] = fall with { RemainingSeconds = left };
            }
        }
        return events;
    }

    /// <summary>
    /// Advances a timer-free <see cref="SiegeMode.SiegeWorks"/> simulation step.
    /// When <see cref="AutoDecideAll"/> is true, every Parley decision resolves deterministically
    /// on the same tick via <see cref="WorksPolicy"/> with zero pausing.
    /// </summary>
    public SiegeStepEvents StepSiegeWorks(double dt)
    {
        if (Works == null)
            throw new InvalidOperationException("StepSiegeWorks requires SiegeMode.SiegeWorks");

        double clampedDt = Math.Clamp(dt, 0.0, 0.1);
        var events = new SiegeStepEvents();

        if (Works.Phase is SiegeWorksPhase.Victory or SiegeWorksPhase.Defeat)
            return events;

        if (Works.Phase == SiegeWorksPhase.Crisis)
        {
            if (Works.CrisisAutoResolve || AutoDecideAll)
                Works.AutoResolveActiveCrisis(this, WorksPolicy, worksPolicyRng, events);
            return events;
        }

        if (Works.Phase == SiegeWorksPhase.Parley)
        {
            if (AutoDecideAll)
                ResolveParleyAutomatically(events);
            return events;
        }

        StepWater(clampedDt);

        if (Works.Phase == SiegeWorksPhase.Digging)
        {
            if (AutoDecideAll && WorksPolicy != null)
            {
                WorksPolicy.ConfigureForCycle(this, Works);
                WorksPolicy.StepDiggingActions(this, Works, worksPolicyRng, events);
            }
            Works.Step(clampedDt, this, events);
            return events;
        }

        // Assault phase
        if (AutoDecideAll && WorksPolicy != null)
            WorksPolicy.ConfigureForCycle(this, Works);
        Works.Step(clampedDt, this, events);
        if (Works.Phase == SiegeWorksPhase.Crisis)
        {
            if (Works.CrisisAutoResolve || AutoDecideAll)
                Works.AutoResolveActiveCrisis(this, WorksPolicy, worksPolicyRng, events);
            else
                return events;
        }

        var battleEvents = StepBattle(clampedDt);
        // Merge Works events into battle events so PowderRunner explosions, ram hits, splashes, and toasts are never dropped.
        battleEvents.Arrows.InsertRange(0, events.Arrows);
        battleEvents.SapperDigs.InsertRange(0, events.SapperDigs);
        battleEvents.Splashes.InsertRange(0, events.Splashes);
        battleEvents.EnemyShots.InsertRange(0, events.EnemyShots);
        battleEvents.RamHits.InsertRange(0, events.RamHits);
        battleEvents.StaffParries.InsertRange(0, events.StaffParries);
        battleEvents.StaffLaunches.InsertRange(0, events.StaffLaunches);
        battleEvents.FriendlyFireHits.InsertRange(0, events.FriendlyFireHits);
        battleEvents.BossSlams.InsertRange(0, events.BossSlams);
        battleEvents.PowderExplosions.InsertRange(0, events.PowderExplosions);
        battleEvents.AutoTrebuchetShots.InsertRange(0, events.AutoTrebuchetShots);
        battleEvents.CommanderShots.InsertRange(0, events.CommanderShots);
        battleEvents.PlacedBlocks.InsertRange(0, events.PlacedBlocks);
        battleEvents.CommittedWallImpacts.InsertRange(0, events.CommittedWallImpacts);
        battleEvents.CrushImpacts.InsertRange(0, events.CrushImpacts);
        battleEvents.SpillwaySurges.InsertRange(0, events.SpillwaySurges);
        battleEvents.Toasts.InsertRange(0, events.Toasts);
        battleEvents.KeepDamaged |= events.KeepDamaged;
        battleEvents.TerrainChanged |= events.TerrainChanged;
        battleEvents.CitadelIntrusionAlarm |= events.CitadelIntrusionAlarm;
        Works.PostBattleStep(this, battleEvents);

        if (Works.Phase == SiegeWorksPhase.Crisis && (Works.CrisisAutoResolve || AutoDecideAll))
            Works.AutoResolveActiveCrisis(this, WorksPolicy, worksPolicyRng, battleEvents);

        if (Works.Phase == SiegeWorksPhase.Parley && AutoDecideAll)
            ResolveParleyAutomatically(battleEvents);

        return battleEvents;
    }

    internal bool ChooseCrisisOrderViaPolicy(SiegeCrisisState crisis) =>
        Works != null && WorksPolicy != null
            ? WorksPolicy.ChooseCrisisOrder(this, Works, crisis, worksPolicyRng)
            : true;

    private void ResolveParleyAutomatically(SiegeStepEvents events)
    {
        if (Works == null || Works.Phase != SiegeWorksPhase.Parley) return;

        if (Works.Parley.Step == SiegeWorksParleyStep.Herald)
        {
            var choice = WorksPolicy != null
                ? WorksPolicy.ChooseHerald(this, Works, worksPolicyRng)
                : HeraldChoice.Refuse;
            if (!Works.ApplyHeraldChoice(choice, this, events))
                Works.ApplyHeraldChoice(HeraldChoice.Refuse, this, events);
        }
        if (Works.Phase != SiegeWorksPhase.Parley) return;

        if (Works.Parley.Step == SiegeWorksParleyStep.Draft)
        {
            if (WorksPolicy != null)
                WorksPolicy.ResolveDraft(this, Works, worksPolicyRng);
            if (Works.Parley.Step == SiegeWorksParleyStep.Draft)
                Works.ApplyDraftSkip(events);
        }
        if (Works.Parley.Step == SiegeWorksParleyStep.Build)
        {
            WorksPolicy?.ResolveBuild(this, Works, worksPolicyRng);
            Works.FinishParley(this, events);
        }
    }
}
