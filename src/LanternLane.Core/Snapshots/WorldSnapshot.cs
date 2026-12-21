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
    LampMode LampMode,
    double Battery,
    bool IsFlickering,
    bool IsHidden,
    string? HiddenInSpotId,
    bool SeenByGhost,
    bool IsSneaking,
    bool IsRunning,
    double TemperatureC,
    bool BreathVisible,
    int EmfLevel,
    IReadOnlyList<GeneralPolygon2d> LightCone,
    IReadOnlyList<GeneralPolygon2d> ReflectedCones,
    Polygon2d NoisePolygon,
    string? NearbyPrompt);

public sealed record GhostSnapshot(
    string Id,
    string Name,
    string Personality,
    Vector2d Position,
    Vector2d Forward,
    GhostState State,
    bool IsLitByFlashlight,
    IReadOnlyList<GeneralPolygon2d> VisibilityPolygons,
    IReadOnlyList<Vector2d> CurrentPath);

public sealed record TrapSnapshot(
    TrapKind Kind,
    string Name,
    TrapState State,
    Vector2d Position,
    double TriggerRadius);

public sealed record MirrorSnapshot(string Id, string Label, Vector2d A, Vector2d B, Vector2d Center, Vector2d Normal, double AngleRad);

public sealed record UvRuneSnapshot(string Id, Vector2d Position, string Symbol, string HintText, bool Revealed);

public sealed record BookSwitchSnapshot(string Id, string ColorName, Vector2d Position, bool PressedCorrectly);

public sealed record BatterySnapshot(string Id, Vector2d Position, bool Collected);

public sealed record MusicBoxSnapshot(Vector2d Position, bool Active, bool Carried, Polygon2d NoisePolygon);

public sealed record PuzzleSnapshot(
    bool FuseRepaired,
    bool PaintingStraightened,
    bool SecretPassageOpen,
    bool UvLockRevealed,
    IReadOnlyList<string> TargetBookOrder,
    IReadOnlyList<string> EnteredBookOrder);

public sealed record NotebookSnapshot(
    IReadOnlySet<ClueType> DiscoveredClues,
    IReadOnlySet<ClueType> CheckedClues,
    IReadOnlyList<string> CandidateGhostIds,
    TrapKind SelectedTrap,
    IReadOnlySet<ClueType>? RuledOutClues = null);

/// <summary>
/// Read-only frame snapshot consumed by both the Blazor WebAssembly and Godot 4.8 renderers.
/// </summary>
public sealed record WorldSnapshot(
    string FloorName,
    double Width,
    double Height,
    double ElapsedTime,
    int Seed,
    RunStatus RunStatus,
    double ScareMeter,
    int ScareResets,
    int EvidenceCount,
    int SaltCharges,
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
    IReadOnlyList<SaltLineState> SaltLines,
    IReadOnlyList<MirrorSnapshot> Mirrors,
    IReadOnlyList<CrateState> Crates,
    IReadOnlyList<UvRuneSnapshot> UvRunes,
    IReadOnlyList<BookSwitchSnapshot> Books,
    IReadOnlyList<BatterySnapshot> Batteries,
    Vector2d? ChargingStation,
    Vector2d? FuseBoxPosition,
    double PaintingTiltDeg,
    Vector2d? PaintingPosition,
    MusicBoxSnapshot? MusicBox,
    IReadOnlyList<Vector2d> PoweredLights,
    IReadOnlyList<ColdCell> ColdCells,
    PuzzleSnapshot Puzzles,
    NotebookSnapshot Notebook,
    IReadOnlyList<PlayerSnapshot> Players,
    GhostSnapshot Ghost,
    TrapSnapshot Trap,
    IReadOnlyList<NavTriangleView> NavTriangles,
    IReadOnlyList<SimEvent> RecentEvents,
    IReadOnlySet<string>? FrozenDoorIds = null);
