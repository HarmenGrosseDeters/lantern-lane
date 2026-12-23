using System.Text.Json.Serialization;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.World;

public sealed record RoomZoneDef(string Id, string Title, AxisAlignedBox2d Bounds, string AmbientHint);

public sealed class LevelExitEntity
{
    public int Id { get; init; }
    public string Name { get; init; } = "Ausgang";
    public Vector2d Position { get; init; }
    public double Radius { get; init; } = 1.6;
    public string? TargetLevelId { get; init; }
    public bool RequiresBossDefeated { get; init; }
    public bool RequiresAllEnemiesDefeated { get; init; }
    public bool CompletesGame { get; init; } = true;
}

public sealed record WorldBlueprint(
    Polygon2d OuterBoundary,
    Vector2d PlayerSpawn,
    List<LevelObstacle> Obstacles,
    List<GhostEntity> Ghosts,
    List<ShrineEntity> Shrines,
    List<ShortcutLeverEntity> Levers,
    List<WorldPickup> Pickups,
    List<MirrorPrismEntity> PermanentMirrors,
    List<RoomZoneDef> Rooms,
    List<LevelExitEntity>? Exits = null,
    string LevelId = "chapel",
    string LevelTitle = "Die Alte Kapelle",
    string? InitialBanner = null,
    bool VictoryOnBossBanish = true);

public sealed class LevelShapeDef
{
    /// <summary>"rect", "octagon", or "polygon".</summary>
    [JsonRequired]
    public string Type { get; set; } = "polygon";

    /// <summary>[x0, y0, x1, y1] when Type == "rect".</summary>
    public double[]? Rect { get; set; }

    /// <summary>[cx, cy] when Type == "octagon".</summary>
    public double[]? Center { get; set; }

    /// <summary>Radius when Type == "octagon".</summary>
    public double? Radius { get; set; }

    /// <summary>Explicit ring vertices [[x0, y0], [x1, y1], ...] when Type == "polygon".</summary>
    public List<double[]>? Points { get; set; }

    public Vector2d[] ToVertices()
    {
        if (string.IsNullOrWhiteSpace(Type))
            throw new InvalidOperationException("Shape 'type' must be 'rect', 'octagon', or 'polygon'.");

        switch (Type.Trim().ToLowerInvariant())
        {
            case "rect":
                if (Rect == null || Rect.Length != 4)
                    throw new InvalidOperationException("Rect shape requires 4 numbers [x0, y0, x1, y1].");
                if (Rect.Any(v => !double.IsFinite(v)))
                    throw new InvalidOperationException("Rect shape coordinates must be finite.");
                return new[]
                {
                    new Vector2d(Rect[0], Rect[1]),
                    new Vector2d(Rect[2], Rect[1]),
                    new Vector2d(Rect[2], Rect[3]),
                    new Vector2d(Rect[0], Rect[3])
                };

            case "octagon":
                if (Center == null || Center.Length != 2 || !Radius.HasValue)
                    throw new InvalidOperationException("Octagon shape requires center [cx, cy] and radius.");
                if (!double.IsFinite(Center[0]) || !double.IsFinite(Center[1]) || !double.IsFinite(Radius.Value) || Radius.Value <= 0.0)
                    throw new InvalidOperationException($"Octagon radius must be finite and > 0 (got {Radius.Value}).");
                var pts = new Vector2d[8];
                double cx = Center[0], cy = Center[1], r = Radius.Value;
                for (int i = 0; i < 8; i++)
                {
                    double a = (Math.PI * 2.0 * i / 8.0) + Math.PI / 8.0;
                    pts[i] = new Vector2d(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r);
                }
                return pts;

            case "polygon":
                if (Points == null || Points.Count == 0)
                    return Array.Empty<Vector2d>();
                var polyPts = new Vector2d[Points.Count];
                for (int i = 0; i < Points.Count; i++)
                {
                    var p = Points[i];
                    if (p == null || p.Length != 2)
                        throw new InvalidOperationException($"Polygon vertex #{i} must have exactly 2 coordinates [x, y].");
                    polyPts[i] = new Vector2d(p[0], p[1]);
                }
                return polyPts;

            default:
                throw new InvalidOperationException($"Unknown level shape type '{Type}'. Expected 'rect', 'octagon', or 'polygon'.");
        }
    }
}

public sealed class LevelWallDef
{
    [JsonRequired]
    public int Id { get; set; }
    [JsonRequired]
    public string Name { get; set; } = "";
    [JsonRequired]
    public LevelShapeDef Shape { get; set; } = new();
    public double ExtrudeHeight { get; set; } = 2.6;
    public int Integrity { get; set; } = 999;
}

public sealed class LevelPillarDef
{
    [JsonRequired]
    public int Id { get; set; }
    [JsonRequired]
    public string Name { get; set; } = "";
    public bool Brittle { get; set; }
    [JsonRequired]
    public LevelShapeDef Shape { get; set; } = new();
    public double ExtrudeHeight { get; set; } = 1.9;
    public int Integrity { get; set; } = 1;
}

public sealed class LevelGateDef
{
    [JsonRequired]
    public int Id { get; set; }
    [JsonRequired]
    public string Name { get; set; } = "";
    [JsonRequired]
    public LevelShapeDef Shape { get; set; } = new();
    public double ExtrudeHeight { get; set; } = 2.3;
    public int Integrity { get; set; } = 999;
}

public sealed class LevelLeverDef
{
    [JsonRequired]
    public int Id { get; set; }
    [JsonRequired]
    public int TargetGateId { get; set; }
    [JsonRequired]
    public double[] Position { get; set; } = Array.Empty<double>();
}

public sealed class LevelShrineDef
{
    [JsonRequired]
    public int Id { get; set; }
    [JsonRequired]
    public string Name { get; set; } = "Laternen-Schrein";
    [JsonRequired]
    public double[] Position { get; set; } = Array.Empty<double>();
    public double InteractRadius { get; set; } = 2.0;
}

public sealed class LevelMirrorDef
{
    [JsonRequired]
    public int Id { get; set; }
    [JsonRequired]
    public double[] Position { get; set; } = Array.Empty<double>();
    [JsonRequired]
    public double[] Normal { get; set; } = Array.Empty<double>();
    public double HalfWidth { get; set; } = 1.15;
    public bool Permanent { get; set; } = true;
}

public sealed class LevelPickupDef
{
    [JsonRequired]
    public int Id { get; set; }
    [JsonRequired]
    public double[] Position { get; set; } = Array.Empty<double>();
    [JsonRequired]
    public string Label { get; set; } = "";
    public TrapKind? GrantsTrap { get; set; }
    public RelicKind? GrantsRelic { get; set; }
}

public sealed class LevelEnemySpawnDef
{
    [JsonRequired]
    public int Id { get; set; }
    [JsonRequired]
    public string EnemyId { get; set; } = "";
    public string? Name { get; set; }
    [JsonRequired]
    public double[] Position { get; set; } = Array.Empty<double>();
}

public sealed class LevelZoneDef
{
    [JsonRequired]
    public string Id { get; set; } = "";
    [JsonRequired]
    public string Title { get; set; } = "";
    /// <summary>[minX, minY, maxX, maxY].</summary>
    [JsonRequired]
    public double[] Bounds { get; set; } = Array.Empty<double>();
    public string AmbientHint { get; set; } = "";
}

public sealed class LevelExitDef
{
    [JsonRequired]
    public int Id { get; set; }
    [JsonRequired]
    public string Name { get; set; } = "Ausgang";
    [JsonRequired]
    public double[] Position { get; set; } = Array.Empty<double>();
    public double Radius { get; set; } = 1.6;
    public string? TargetLevelId { get; set; }
    public bool RequiresBossDefeated { get; set; }
    public bool RequiresAllEnemiesDefeated { get; set; }
    public bool CompletesGame { get; set; } = true;
}

public sealed class LevelDocument
{
    public const int SupportedVersion = 1;

    [JsonRequired]
    public int Version { get; set; } = SupportedVersion;
    [JsonRequired]
    public string Id { get; set; } = "";
    [JsonRequired]
    public string Title { get; set; } = "";
    public string? InitialBanner { get; set; }
    public bool VictoryOnBossBanish { get; set; } = true;
    [JsonRequired]
    public LevelShapeDef OuterBoundary { get; set; } = new();
    [JsonRequired]
    public double[] PlayerSpawn { get; set; } = Array.Empty<double>();
    public List<LevelWallDef>? Walls { get; set; } = new();
    public List<LevelGateDef>? Gates { get; set; } = new();
    public List<LevelPillarDef>? Pillars { get; set; } = new();
    public List<LevelLeverDef>? Levers { get; set; } = new();
    public List<LevelShrineDef>? Shrines { get; set; } = new();
    public List<LevelMirrorDef>? Mirrors { get; set; } = new();
    public List<LevelPickupDef>? Pickups { get; set; } = new();
    public List<LevelEnemySpawnDef>? Enemies { get; set; } = new();
    [JsonRequired]
    public List<LevelZoneDef>? Zones { get; set; } = new();
    public List<LevelExitDef>? Exits { get; set; } = new();
}
