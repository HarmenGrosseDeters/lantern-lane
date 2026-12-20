using g3;

namespace LanternLane.Core.World;

public sealed record RectBox(double MinX, double MinY, double MaxX, double MaxY)
{
    public double Width => MaxX - MinX;
    public double Height => MaxY - MinY;
    public Vector2d Center => new((MinX + MaxX) * 0.5, (MinY + MaxY) * 0.5);
    public Polygon2d ToPolygonCCW() => Geometry.GeometryHelpers.CreateRectCCW(MinX, MinY, MaxX, MaxY);

    public bool Contains(Vector2d pt) =>
        pt.x >= MinX && pt.x <= MaxX && pt.y >= MinY && pt.y <= MaxY;
}

public sealed record RoomDef(string Id, string DisplayName, RectBox Bounds, string Theme);

public sealed record WallDef(string Id, RectBox Bounds, bool IsExterior);

public sealed record DoorDef(string Id, string Label, RectBox Bounds, bool Barrable, bool IsSecret = false, bool RequiresUvUnlock = false)
{
    public Vector2d InteractPoint => Bounds.Center;
}

public sealed record FurnitureDef(
    string Id,
    string Kind,
    RectBox Bounds,
    bool BlocksLight,
    bool BlocksSight,
    bool BlocksNav);

public sealed record HidingSpotDef(string Id, string Label, RectBox Bounds, Vector2d ExitPoint);

public sealed record FlourPatchDef(string Id, RectBox Bounds)
{
    public Polygon2d ToPolygonCCW() => Bounds.ToPolygonCCW();
}

public sealed record MirrorDef(string Id, string Label, Vector2d Center, double HalfWidth, double InitialAngleRad);

public sealed record UvRuneDef(string Id, Vector2d Position, string Symbol, string HintText);

public sealed record BookSwitchDef(string Id, string ColorName, Vector2d Position);

public sealed record CrateSpawnDef(string Id, double Width, double Height, Vector2d InitialCenter);

public sealed record PaintingDef(string Id, string Label, Vector2d Position, double InitialTiltDeg);

public sealed record BatteryPickupDef(string Id, Vector2d Position);

/// <summary>
/// Pure geometry definition of a playable floor in Lantern Lane.
/// Coordinates are in meters (origin bottom-left, +Y up).
/// </summary>
public sealed class FloorPlan
{
    public string Name { get; }
    public double Width { get; }
    public double Height { get; }
    public RectBox WalkableBounds { get; }
    public RectBox SafeZone { get; }
    public Vector2d LighterSpawn { get; }
    public Vector2d TinkererSpawn { get; }
    public Vector2d GhostSpawn { get; }
    public Vector2d RecommendedTrapSpot { get; }

    public IReadOnlyList<RoomDef> Rooms { get; }
    public IReadOnlyList<WallDef> Walls { get; }
    public IReadOnlyList<DoorDef> Doors { get; }
    public IReadOnlyList<FurnitureDef> Furniture { get; }
    public IReadOnlyList<HidingSpotDef> HidingSpots { get; }
    public IReadOnlyList<FlourPatchDef> FlourPatches { get; }
    public IReadOnlyList<Vector2d> PatrolWaypoints { get; }

    // Expanded mystery/puzzle elements (optional on the classic 5-room MVP layout).
    public IReadOnlyList<MirrorDef> Mirrors { get; }
    public IReadOnlyList<UvRuneDef> UvRunes { get; }
    public IReadOnlyList<BookSwitchDef> Books { get; }
    public IReadOnlyList<CrateSpawnDef> Crates { get; }
    public IReadOnlyList<BatteryPickupDef> Batteries { get; }
    public Vector2d? ChargingStation { get; }
    public Vector2d? FuseBoxPosition { get; }
    public PaintingDef? CrookedPainting { get; }
    public Vector2d? MusicBoxSpawn { get; }
    public string? SecretDoorId { get; }
    public IReadOnlyList<Vector2d> PoweredLights { get; }

    public FloorPlan(
        string name,
        double width,
        double height,
        RectBox walkableBounds,
        RectBox safeZone,
        Vector2d lighterSpawn,
        Vector2d tinkererSpawn,
        Vector2d ghostSpawn,
        Vector2d recommendedTrapSpot,
        IReadOnlyList<RoomDef> rooms,
        IReadOnlyList<WallDef> walls,
        IReadOnlyList<DoorDef> doors,
        IReadOnlyList<FurnitureDef> furniture,
        IReadOnlyList<HidingSpotDef> hidingSpots,
        IReadOnlyList<FlourPatchDef> flourPatches,
        IReadOnlyList<Vector2d> patrolWaypoints,
        IReadOnlyList<MirrorDef>? mirrors = null,
        IReadOnlyList<UvRuneDef>? uvRunes = null,
        IReadOnlyList<BookSwitchDef>? books = null,
        IReadOnlyList<CrateSpawnDef>? crates = null,
        IReadOnlyList<BatteryPickupDef>? batteries = null,
        Vector2d? chargingStation = null,
        Vector2d? fuseBoxPosition = null,
        PaintingDef? crookedPainting = null,
        Vector2d? musicBoxSpawn = null,
        string? secretDoorId = null,
        IReadOnlyList<Vector2d>? poweredLights = null)
    {
        Name = name;
        Width = width;
        Height = height;
        WalkableBounds = walkableBounds;
        SafeZone = safeZone;
        LighterSpawn = lighterSpawn;
        TinkererSpawn = tinkererSpawn;
        GhostSpawn = ghostSpawn;
        RecommendedTrapSpot = recommendedTrapSpot;
        Rooms = rooms;
        Walls = walls;
        Doors = doors;
        Furniture = furniture;
        HidingSpots = hidingSpots;
        FlourPatches = flourPatches;
        PatrolWaypoints = patrolWaypoints;

        Mirrors = mirrors ?? Array.Empty<MirrorDef>();
        UvRunes = uvRunes ?? Array.Empty<UvRuneDef>();
        Books = books ?? Array.Empty<BookSwitchDef>();
        Crates = crates ?? Array.Empty<CrateSpawnDef>();
        Batteries = batteries ?? Array.Empty<BatteryPickupDef>();
        ChargingStation = chargingStation;
        FuseBoxPosition = fuseBoxPosition;
        CrookedPainting = crookedPainting;
        MusicBoxSpawn = musicBoxSpawn;
        SecretDoorId = secretDoorId;
        PoweredLights = poweredLights ?? Array.Empty<Vector2d>();
    }

    public List<Polygon2d> CollectLightOccluders(IReadOnlySet<string> barredDoorIds)
    {
        var list = new List<Polygon2d>(Walls.Count + Furniture.Count + barredDoorIds.Count);
        foreach (var w in Walls)
            list.Add(w.Bounds.ToPolygonCCW());
        foreach (var d in Doors)
        {
            if (barredDoorIds.Contains(d.Id))
                list.Add(d.Bounds.ToPolygonCCW());
        }
        foreach (var f in Furniture)
        {
            if (f.BlocksLight)
                list.Add(f.Bounds.ToPolygonCCW());
        }
        return list;
    }

    public List<Polygon2d> CollectSightOccluders(IReadOnlySet<string> barredDoorIds)
    {
        var list = new List<Polygon2d>(Walls.Count + Furniture.Count + barredDoorIds.Count);
        foreach (var w in Walls)
            list.Add(w.Bounds.ToPolygonCCW());
        foreach (var d in Doors)
        {
            if (barredDoorIds.Contains(d.Id))
                list.Add(d.Bounds.ToPolygonCCW());
        }
        foreach (var f in Furniture)
        {
            if (f.BlocksSight)
                list.Add(f.Bounds.ToPolygonCCW());
        }
        return list;
    }

    public List<Polygon2d> CollectNavObstacles(IReadOnlySet<string> barredDoorIds, IEnumerable<RectBox>? extraObstacles = null)
    {
        var list = new List<Polygon2d>(Walls.Count + Furniture.Count + barredDoorIds.Count);
        foreach (var w in Walls)
            list.Add(w.Bounds.ToPolygonCCW());
        foreach (var d in Doors)
        {
            if (barredDoorIds.Contains(d.Id))
                list.Add(d.Bounds.ToPolygonCCW());
        }
        foreach (var f in Furniture)
        {
            if (f.BlocksNav)
                list.Add(f.Bounds.ToPolygonCCW());
        }
        if (extraObstacles != null)
        {
            foreach (var extra in extraObstacles)
                list.Add(extra.ToPolygonCCW());
        }
        return list;
    }

    public List<RectBox> CollectSolidColliders(IReadOnlySet<string> barredDoorIds, IEnumerable<RectBox>? extraObstacles = null)
    {
        var list = new List<RectBox>(Walls.Count + Furniture.Count + barredDoorIds.Count);
        foreach (var w in Walls)
            list.Add(w.Bounds);
        foreach (var d in Doors)
        {
            if (barredDoorIds.Contains(d.Id))
                list.Add(d.Bounds);
        }
        foreach (var f in Furniture)
        {
            if (f.BlocksNav)
                list.Add(f.Bounds);
        }
        if (extraObstacles != null)
            list.AddRange(extraObstacles);
        return list;
    }

    public List<Polygon2d> CollectHidingPolygons()
    {
        var list = new List<Polygon2d>(HidingSpots.Count);
        foreach (var h in HidingSpots)
            list.Add(h.Bounds.ToPolygonCCW());
        return list;
    }
}
