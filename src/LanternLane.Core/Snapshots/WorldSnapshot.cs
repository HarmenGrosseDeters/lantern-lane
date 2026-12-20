using g3;
using LanternLane.Core.Geometry;
using LanternLane.Core.Simulation;
using LanternLane.Core.World;

namespace LanternLane.Core.Snapshots;

public sealed record NavTriangleView(Vector2d A, Vector2d B, Vector2d C);

public sealed record PlayerSnapshot(
    int Id,
    PlayerRole Role,
    string Name,
    Vector2d Position,
    Vector2d Aim,
    bool FlashlightOn,
    bool IsHidden,
    string? HiddenInSpotId,
    bool SeenByGhost,
    IReadOnlyList<GeneralPolygon2d> LightCone,
    string? NearbyPrompt);

public sealed record GhostSnapshot(
    string Name,
    Vector2d Position,
    Vector2d Forward,
    GhostState State,
    bool IsLitByFlashlight,
    IReadOnlyList<GeneralPolygon2d> VisibilityPolygons,
    IReadOnlyList<Vector2d> CurrentPath);

public sealed record TrapSnapshot(
    string Name,
    TrapState State,
    Vector2d Position,
    double TriggerRadius);

/// <summary>
/// Read-only frame snapshot consumed by the Godot renderer (or any headless preview/test harness).
/// </summary>
public sealed record WorldSnapshot(
    string FloorName,
    double Width,
    double Height,
    double ElapsedTime,
    RunStatus RunStatus,
    double ScareMeter,
    int ScareResets,
    int EvidenceCount,
    int NavMeshVersion,
    int NavMeshTriangleCount,
    RectBox SafeZone,
    Vector2d RecommendedTrapSpot,
    IReadOnlyList<RoomDef> Rooms,
    IReadOnlyList<WallDef> Walls,
    IReadOnlyList<DoorDef> Doors,
    IReadOnlySet<string> BarredDoorIds,
    IReadOnlyList<FurnitureDef> Furniture,
    IReadOnlyList<HidingSpotDef> HidingSpots,
    IReadOnlyList<Polygon2d> FlourPatches,
    IReadOnlyList<FlourFootprint> Footprints,
    IReadOnlyList<PlayerSnapshot> Players,
    GhostSnapshot Ghost,
    TrapSnapshot Trap,
    IReadOnlyList<NavTriangleView> NavTriangles,
    IReadOnlyList<SimEvent> RecentEvents);
