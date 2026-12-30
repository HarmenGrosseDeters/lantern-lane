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
/// Pure-C# simulation coordinator for the Castle Siege vertical slice.
/// Connects SiegeTerrain, SiegeWater, SiegeWall, SiegeNavGrid, SiegeWaveDirector, ballistics, and telemetry.
/// </summary>
public sealed class SiegeSimulation
{
    public const double DefaultCraterRadius = 1.48;
    public const double BlockStoneCost = 9.0;

    public readonly uint Seed;
    public readonly SiegeTerrain Terrain;
    public readonly SiegeWater Water;
    public readonly SiegeWall Wall;
    public readonly SiegeNavGrid Nav;
    public readonly SiegeWaveDirector Waves;
    public readonly Vector3d CatapultOrigin;
    public readonly Vector3d KeepPos;
    public readonly Vector3d PlayerCatapultOrigin;

    public int Hits { get; private set; }
    public int BlocksPlaced { get; private set; }
    public double TotalBreachedVolume { get; private set; }
    public int TotalCollapsedCount { get; private set; }
    public double LastBooleanMs { get; private set; }

    private int shotSeq;
    private double navRefreshTimer;

    public SiegeSimulation(uint seed = 7)
    {
        Seed = seed;
        Terrain = new SiegeTerrain(seed);
        Water = new SiegeWater(Terrain);
        Wall = new SiegeWall(SiegeTerrain.PlateauZ);
        Nav = new SiegeNavGrid();
        Waves = new SiegeWaveDirector(seed);
        Waves.InitArchers(Wall);
        Waves.InitDefenders(Terrain);

        double catZ = Terrain.SampleHeight(Terrain.CatapultSpot.x, Terrain.CatapultSpot.y);
        CatapultOrigin = new Vector3d(Terrain.CatapultSpot.x, Terrain.CatapultSpot.y, catZ + 2.35);

        KeepPos = new Vector3d(0.0, -10.5, SiegeTerrain.PlateauZ);
        PlayerCatapultOrigin = new Vector3d(0.0, -7.75, SiegeTerrain.PlateauZ + 5.55);

        RebuildNavigation();
    }

    public (bool Spawned, bool Ok) DeployOrRallyStaffDefender(Vector3d pos)
    {
        bool needsSpawn = Waves.AliveDefenderCount < SiegeWaveDirector.MaxStaffDefenders;
        if (needsSpawn && !TrySpendStone(SiegeWaveDirector.StaffDefenderCost))
            return (false, false);
        bool spawned = Waves.SpawnOrRallyDefender(pos, Terrain);
        return (spawned, true);
    }

    public void RebuildNavigation()
    {
        Nav.RebuildWallMask(Wall, Terrain);
        Nav.RebuildFlowField(Terrain, Water);
        Waves.SyncArchers(Wall);
        navRefreshTimer = 0.0;
    }

    public ShotPlan PlanShot(Vector3d target, bool hitsWall, double radius = DefaultCraterRadius) =>
        PlanShotFrom(CatapultOrigin, target, hitsWall, isEnemy: false, radius);

    public ShotPlan PlanShotFrom(Vector3d origin, Vector3d target, bool hitsWall, bool isEnemy, double radius = DefaultCraterRadius)
    {
        int id = ++shotSeq;
        double dist = origin.Distance(target);
        double flight = Math.Clamp(0.65 + dist * 0.018, 0.72, 1.25);
        double arc = Math.Clamp(4.2 + dist * 0.16, 4.8, 10.2);
        return new ShotPlan(id, origin, target, flight, arc, radius, unchecked((int)(Seed * 97 + id * 31)), hitsWall, isEnemy);
    }

    public static Vector3d SampleArc(in ShotPlan shot, double u)
    {
        double t = Math.Clamp(u, 0.0, 1.0);
        var p = Vector3d.Lerp(shot.Start, shot.Target, t);
        p.z += 4.0 * shot.ArcHeight * t * (1.0 - t);
        return p;
    }

    public void RecordImpact(WallImpactResult result)
    {
        Hits++;
        TotalBreachedVolume += result.BreachedVolume;
        TotalCollapsedCount += result.CollapsedCount;
        LastBooleanMs = result.ElapsedMs;
        RebuildNavigation();
    }

    public double ImpactTerrain(Vector3d target, double radius = 2.6, double depth = 2.4)
    {
        Hits++;
        double vol = Terrain.Dig(target.xy, radius, depth);
        RebuildNavigation();
        return vol;
    }

    public int ApplyBoulderSplash(Vector3d center, double radius, double damage, SiegeStepEvents? events = null) =>
        Waves.ApplySplash(center, radius, damage, events);

    public void BreachDam()
    {
        Terrain.Dig(Terrain.DamSaddle, 3.6, 3.5);
        Terrain.Dig(new Vector2d(Terrain.DamSaddle.x, Terrain.DamSaddle.y - 1.4), 2.8, 2.2);
        Terrain.Dig(Terrain.MoatPlug, 2.6, 1.8);
    }

    public void ConnectMoatToRiver()
    {
        var p0 = new Vector2d(Terrain.MoatPlug.x, 3.1);
        var p1 = new Vector2d(Terrain.MoatPlug.x, Terrain.RiverCenterY(Terrain.MoatPlug.x));
        for (int i = 0; i <= 5; i++)
            Terrain.Dig(Vector2d.Lerp(p0, p1, i / 5.0), 2.1, 2.2);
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
        var block = Wall.AddBlock(center, Terrain);
        RebuildNavigation();
        return block;
    }

    public void StepWater(double dt) => Water.Step(dt);

    public SiegeStepEvents StepBattle(double dt)
    {
        navRefreshTimer += dt;
        if (navRefreshTimer >= 0.55)
        {
            Nav.RebuildFlowField(Terrain, Water);
            navRefreshTimer = 0.0;
        }
        return Waves.Step(dt, Terrain, Water, Wall, Nav, KeepPos);
    }
}
