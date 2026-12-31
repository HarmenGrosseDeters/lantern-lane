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
    bool IsEnemy = false);

/// <summary>
/// Pure-C# simulation coordinator for the 512x512 m 360-degree Concentric Citadel Siege.
/// Connects SiegeTerrain, SiegeWater, 3-ring SiegeWall, SiegeNavGrid, Tactical SiegeWaveDirector
/// (with 3 Boss archetypes), 4 corner Citadel Trebuchets, and dual NW/SE high waterfall dams.
/// </summary>
public sealed class SiegeSimulation
{
    public const double DefaultCraterRadius = 4.6;
    public const double BlockStoneCost = 20.0;
    public const double TrebuchetReloadSeconds = 5.0;
    public const double TowerFallDuration = 1.45;

    public readonly record struct PendingTowerFall(
        Vector3d Origin,
        Vector3d ToppleDir,
        double TowerHeight,
        Vector3d LandingPoint,
        double RemainingSeconds);

    public readonly uint Seed;
    public readonly SiegeTerrain Terrain;
    public readonly SiegeWater Water;
    public readonly SiegeWall Wall;
    public readonly SiegeNavGrid Nav;
    public readonly SiegeWaveDirector Waves;
    public readonly Vector3d CatapultOrigin;
    public readonly Vector3d KeepPos;
    public readonly Vector3d[] TrebuchetOrigins;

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

    private int shotSeq;
    private double navRefreshTimer;

    public Vector3d PlayerCatapultOrigin => TrebuchetOrigins[0];

    public bool TryConsumeTrebuchetReload()
    {
        if (!CanFireTrebuchet) return false;
        TrebuchetReloadRemaining = TrebuchetReloadSeconds;
        return true;
    }

    public SiegeSimulation(uint seed = 7)
    {
        Seed = seed;
        Terrain = new SiegeTerrain(seed);
        Water = new SiegeWater(Terrain);
        Wall = new SiegeWall(SiegeTerrain.Tier1Z);
        Nav = new SiegeNavGrid();
        Waves = new SiegeWaveDirector(seed);
        Waves.InitArchers(Wall);
        Waves.InitDefenders(Terrain);

        double catZ = Terrain.SampleHeight(Terrain.CatapultSpot.x, Terrain.CatapultSpot.y);
        CatapultOrigin = new Vector3d(Terrain.CatapultSpot.x, Terrain.CatapultSpot.y, catZ + 6.0);

        KeepPos = new Vector3d(0.0, 0.0, SiegeTerrain.Tier3Z);
        TrebuchetOrigins = new[]
        {
            new Vector3d(0.0, 18.0, SiegeTerrain.Tier3Z + 22.0),  // North bastion
            new Vector3d(18.0, 0.0, SiegeTerrain.Tier3Z + 22.0),  // East bastion
            new Vector3d(0.0, -18.0, SiegeTerrain.Tier3Z + 22.0), // South bastion
            new Vector3d(-18.0, 0.0, SiegeTerrain.Tier3Z + 22.0)  // West bastion
        };

        RebuildNavigation();
    }

    public Vector3d NextTrebuchetOrigin(Vector3d? toward = null)
    {
        if (toward == null) return TrebuchetOrigins[0];
        var flank = SiegeTerrain.ClassifyFlank(toward.Value.x, toward.Value.y);
        return TrebuchetOrigins[(int)flank];
    }

    public (bool Spawned, bool Ok) DeployOrRallyStaffDefender(Vector3d pos)
    {
        bool needsSpawn = Waves.AliveDefenderCount < SiegeWaveDirector.MaxStaffDefenders;
        if (needsSpawn && !TrySpendStone(SiegeWaveDirector.StaffDefenderCost))
            return (false, false);
        bool spawned = Waves.SpawnOrRallyDefender(pos, Terrain);
        return (spawned, true);
    }

    public (SiegeDistrict? Target, bool Ok) LaunchCounterAttack(SiegeStepEvents? events = null)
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
        var target = Waves.LaunchCounterAttack(Terrain, events);
        if (usedFree)
            events?.Toasts.Add($"Kriegshorn-Gegenangriff auf {target.Name}! (FREI)");
        return (target, true);
    }

    public void RebuildNavigation()
    {
        Nav.RebuildWallMask(Wall, Terrain);
        Nav.RebuildFlowField(Terrain, Water);
        Waves.SyncArchers(Wall);
        navRefreshTimer = 0.0;
    }

    public ShotPlan PlanShot(Vector3d target, bool hitsWall, double radius = DefaultCraterRadius) =>
        PlanShotFrom(NextTrebuchetOrigin(target), target, hitsWall, isEnemy: false, radius);

    public ShotPlan PlanShotFrom(Vector3d origin, Vector3d target, bool hitsWall, bool isEnemy, double radius = DefaultCraterRadius)
    {
        int id = ++shotSeq;
        double dist = origin.Distance(target);
        double flight = Math.Clamp(0.85 + dist * 0.0085, 0.90, 2.15);
        double arc = Math.Clamp(16.0 + dist * 0.14, 18.0, 44.0);
        return new ShotPlan(id, origin, target, flight, arc, radius, unchecked((int)(Seed * 97 + id * 31)), hitsWall, isEnemy);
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

        var topplePieces = result.Rubble.Where(p => p.IsTopple).ToList();

        // Physics-Combo Reward: Wall-Collapse Crush damages/kills enemies caught beneath non-topple collapsing masonry!
        if (result.CollapsedCount > topplePieces.Count || (topplePieces.Count == 0 && result.BreachedVolume > 120.0))
        {
            int crushed = Waves.ApplyCollapseCrush(result.HitPoint, 20.0, events);
            if (crushed > 0)
                events?.CrushImpacts.Add(result.HitPoint);
        }

        // Toppling towers deal their crush damage when they land, as far out as the tower is tall!
        foreach (var piece in topplePieces)
        {
            double reach = piece.TowerHeight > 1.0 ? piece.TowerHeight : 18.0;
            var dir = piece.ToppleDir.LengthSquared > 1e-6 ? piece.ToppleDir.Normalized : new Vector3d(1.0, 0.0, 0.0);
            var landingXY = piece.Centroid.xy + dir.xy * reach;
            var landing = new Vector3d(landingXY.x, landingXY.y, Terrain.SampleHeight(landingXY.x, landingXY.y));
            pendingTowerFalls.Add(new PendingTowerFall(piece.Centroid, dir, reach, landing, TowerFallDuration));
        }

        RebuildNavigation();
    }

    public void RecordRubbleSettled(double volume)
    {
        if (volume <= 0.0) return;
        if (!Waves.HasDistrictPerk(DistrictPerk.Quarry) && !Waves.Progression.Has(SiegeUpgradeId.MasterMasons))
            return;
        double salvaged = Math.Min(5.0, volume * 0.15);
        Waves.StoneBudget += salvaged;
        Waves.RecordRubbleSalvage(salvaged);
    }

    public double ImpactTerrain(Vector3d target, double radius = 9.0, double depth = 4.5)
    {
        Hits++;
        double vol = Terrain.Dig(target.xy, radius, depth);
        RebuildNavigation();
        return vol;
    }

    public int ApplyBoulderSplash(Vector3d center, double radius, double damage, SiegeStepEvents? events = null) =>
        Waves.ApplySplash(center, radius, damage, events);

    /// <summary>Breaches the Northwest High Mountain Reservoir dam rim so water cascades straight into the N/W circular moat!</summary>
    public void BreachDam()
    {
        var start = new Vector2d(-144.0, 138.0);
        var end = new Vector2d(-92.0, 92.0);
        for (int i = 0; i <= 9; i++)
        {
            double t = i / 9.0;
            var pt = Vector2d.Lerp(start, end, t);
            double targetZ = 10.5 * (1.0 - t) + 0.3 * t;
            double curZ = Terrain.SampleHeight(pt.x, pt.y);
            if (curZ > targetZ)
                Terrain.Dig(pt, 24.0, curZ - targetZ + 2.5);
        }
        NwDamBreached = true;
    }

    /// <summary>Breaches the Southeast High Mountain Reservoir dam rim so water cascades straight into the S/E circular moat!</summary>
    public void BreachMiddleDam()
    {
        var start = new Vector2d(144.0, -138.0);
        var end = new Vector2d(92.0, -92.0);
        for (int i = 0; i <= 9; i++)
        {
            double t = i / 9.0;
            var pt = Vector2d.Lerp(start, end, t);
            double targetZ = 10.0 * (1.0 - t) + 0.3 * t;
            double curZ = Terrain.SampleHeight(pt.x, pt.y);
            if (curZ > targetZ)
                Terrain.Dig(pt, 24.0, curZ - targetZ + 2.5);
        }
        SeDamBreached = true;
    }

    public bool ToggleNorthwestDam(SiegeStepEvents? events = null)
    {
        if (!NwDamBreached)
        {
            BreachDam();
            events?.Toasts.Add("Nordwest-Damm gesprengt — Flutwelle im Ringgraben!");
            return true;
        }
        if (!Waves.Progression.CanResealDams(Waves.HasDistrictPerk(DistrictPerk.Waterworks)))
        {
            events?.Toasts.Add("Damm bereits gesprengt! (II Ost-Bezirk / Eisenschleusen nötig)");
            return false;
        }
        if (Terrain.RestoreDamRim(isNorthwest: true))
        {
            NwDamBreached = false;
            events?.Toasts.Add("NW-Schleuse geschlossen — Wasserwerk staut wieder!");
            return true;
        }
        return false;
    }

    public bool ToggleSoutheastDam(SiegeStepEvents? events = null)
    {
        if (!SeDamBreached)
        {
            BreachMiddleDam();
            events?.Toasts.Add("Südost-Damm gesprengt — Flutwelle von Süden!");
            return true;
        }
        if (!Waves.Progression.CanResealDams(Waves.HasDistrictPerk(DistrictPerk.Waterworks)))
        {
            events?.Toasts.Add("Damm bereits gesprengt! (II Ost-Bezirk / Eisenschleusen nötig)");
            return false;
        }
        if (Terrain.RestoreDamRim(isNorthwest: false))
        {
            SeDamBreached = false;
            events?.Toasts.Add("SO-Schleuse geschlossen — Wasserwerk staut wieder!");
            return true;
        }
        return false;
    }

    public void ConnectMoatToRiver()
    {
        var p0 = new Vector2d(0.0, 130.0);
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

    public WallBlock PlaceBlock(Vector3d center)
    {
        BlocksPlaced++;
        bool isBasalt = Waves.Progression.Has(SiegeUpgradeId.BasaltMasonry);
        var block = Wall.AddBlock(center, Terrain, isBasalt);
        RebuildNavigation();
        return block;
    }

    public void StepWater(double dt) =>
        Water.Step(dt, Waves.Progression.SpringRefillMultiplier(Waves.HasDistrictPerk(DistrictPerk.Waterworks)));

    public SiegeStepEvents StepBattle(double dt)
    {
        double clampedDt = Math.Clamp(dt, 0.0, 0.1);
        TrebuchetReloadRemaining = Math.Max(0.0, TrebuchetReloadRemaining - clampedDt);
        navRefreshTimer += dt;
        if (navRefreshTimer >= 1.2)
        {
            Nav.RebuildFlowField(Terrain, Water);
            navRefreshTimer = 0.0;
        }
        var events = Waves.Step(dt, Terrain, Water, Wall, Nav, KeepPos);
        for (int i = pendingTowerFalls.Count - 1; i >= 0; i--)
        {
            var fall = pendingTowerFalls[i];
            double left = fall.RemainingSeconds - clampedDt;
            if (left <= 0.0)
            {
                pendingTowerFalls.RemoveAt(i);
                Waves.ApplyTowerToppleCrush(fall.LandingPoint, 15.0, events);
                events.CrushImpacts.Add(fall.LandingPoint);
            }
            else
            {
                pendingTowerFalls[i] = fall with { RemainingSeconds = left };
            }
        }
        return events;
    }
}
