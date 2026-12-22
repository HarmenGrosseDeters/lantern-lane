using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.World;

/// <summary>
/// Loads Vigil level blueprints purely from JSON documents (embedded resources or external files)
/// paired with <see cref="EnemyCatalog"/> definitions.
/// </summary>
public static class LevelLoader
{
    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true) }
    };

    public static LevelDocument ParseDocument(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidOperationException("Level JSON cannot be empty.");
        return JsonSerializer.Deserialize<LevelDocument>(json, JsonOpts)
            ?? throw new InvalidOperationException("Failed to deserialize level JSON.");
    }

    public static LevelDocument LoadEmbeddedDocument(string levelId)
    {
        var asm = Assembly.GetExecutingAssembly();
        string resName = $"LanternLane.Vigil.Core.Data.Levels.{levelId}.json";
        using var stream = asm.GetManifestResourceStream(resName)
            ?? throw new InvalidOperationException($"Missing embedded level resource '{resName}'.");
        using var reader = new StreamReader(stream);
        return ParseDocument(reader.ReadToEnd());
    }

    public static WorldBlueprint LoadEmbedded(string levelId, EnemyCatalog? enemies = null) =>
        BuildBlueprint(LoadEmbeddedDocument(levelId), enemies);

    public static WorldBlueprint LoadFromJson(string json, EnemyCatalog? enemies = null) =>
        BuildBlueprint(ParseDocument(json), enemies);

    public static WorldBlueprint LoadFromFile(string path, EnemyCatalog? enemies = null) =>
        BuildBlueprint(ParseDocument(File.ReadAllText(path)), enemies);

    public static IReadOnlyList<string> ListEmbeddedLevelIds()
    {
        const string prefix = "LanternLane.Vigil.Core.Data.Levels.";
        const string suffix = ".json";
        var asm = Assembly.GetExecutingAssembly();
        return asm.GetManifestResourceNames()
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal) && n.EndsWith(suffix, StringComparison.Ordinal))
            .Select(n => n[prefix.Length..^suffix.Length])
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
    }

    public static WorldBlueprint BuildBlueprint(LevelDocument doc, EnemyCatalog? enemies = null)
    {
        if (doc == null) throw new ArgumentNullException(nameof(doc));
        var catalog = enemies ?? EnemyCatalog.Default;

        var outerVerts = doc.OuterBoundary.ToVertices();
        if (outerVerts.Length < 3)
            throw new InvalidOperationException($"Level '{doc.Id}': outerBoundary needs at least 3 vertices.");
        var outer = new Polygon2d(outerVerts);
        var playerSpawn = ToVec2(doc.PlayerSpawn, "playerSpawn");

        var obstacles = new List<LevelObstacle>(doc.Walls.Count + doc.Gates.Count + doc.Pillars.Count);
        foreach (var w in doc.Walls)
        {
            obstacles.Add(VigilLevelGeometry.CreateObstacle(
                w.Id, w.Name, ObstacleKind.SolidWall, w.Shape.ToVertices(), w.ExtrudeHeight, w.Integrity));
        }
        foreach (var g in doc.Gates)
        {
            obstacles.Add(VigilLevelGeometry.CreateObstacle(
                g.Id, g.Name, ObstacleKind.ShortcutGate, g.Shape.ToVertices(), g.ExtrudeHeight, g.Integrity));
        }
        foreach (var p in doc.Pillars)
        {
            var kind = p.Brittle ? ObstacleKind.BrittlePillar : ObstacleKind.SolidPillar;
            obstacles.Add(VigilLevelGeometry.CreateObstacle(
                p.Id, p.Name, kind, p.Shape.ToVertices(), p.ExtrudeHeight, p.Integrity));
        }

        var ghosts = new List<GhostEntity>(doc.Enemies.Count);
        foreach (var e in doc.Enemies)
        {
            var def = catalog.GetById(e.EnemyId);
            ghosts.Add(new GhostEntity(e.Id, e.Name, def, ToVec2(e.Position, $"enemy[{e.Id}].position")));
        }

        var shrines = new List<ShrineEntity>(doc.Shrines.Count);
        foreach (var s in doc.Shrines)
        {
            shrines.Add(new ShrineEntity
            {
                Id = s.Id,
                Name = s.Name,
                Position = ToVec2(s.Position, $"shrine[{s.Id}].position"),
                InteractRadius = s.InteractRadius
            });
        }

        var levers = new List<ShortcutLeverEntity>(doc.Levers.Count);
        foreach (var lv in doc.Levers)
        {
            levers.Add(new ShortcutLeverEntity
            {
                Id = lv.Id,
                TargetGateObstacleId = lv.TargetGateId,
                Position = ToVec2(lv.Position, $"lever[{lv.Id}].position")
            });
        }

        var pickups = new List<WorldPickup>(doc.Pickups.Count);
        foreach (var pk in doc.Pickups)
        {
            pickups.Add(new WorldPickup
            {
                Id = pk.Id,
                Position = ToVec2(pk.Position, $"pickup[{pk.Id}].position"),
                Label = pk.Label,
                GrantsTrap = pk.GrantsTrap,
                GrantsRelic = pk.GrantsRelic
            });
        }

        var mirrors = new List<MirrorPrismEntity>(doc.Mirrors.Count);
        foreach (var m in doc.Mirrors)
        {
            var nRaw = ToVec2(m.Normal, $"mirror[{m.Id}].normal");
            var norm = nRaw.LengthSquared > 1e-12 ? nRaw.Normalized : new Vector2d(0, 1);
            mirrors.Add(new MirrorPrismEntity
            {
                Id = m.Id,
                Position = ToVec2(m.Position, $"mirror[{m.Id}].position"),
                Normal = norm,
                HalfWidth = m.HalfWidth,
                Permanent = m.Permanent
            });
        }

        var rooms = new List<RoomZoneDef>(doc.Zones.Count);
        foreach (var z in doc.Zones)
        {
            if (z.Bounds == null || z.Bounds.Length != 4)
                throw new InvalidOperationException($"Zone '{z.Id}' requires 4 bounds values [minX, minY, maxX, maxY].");
            rooms.Add(new RoomZoneDef(
                z.Id,
                z.Title,
                new AxisAlignedBox2d(z.Bounds[0], z.Bounds[1], z.Bounds[2], z.Bounds[3]),
                z.AmbientHint));
        }

        var exits = new List<LevelExitEntity>(doc.Exits.Count);
        foreach (var ex in doc.Exits)
        {
            exits.Add(new LevelExitEntity
            {
                Id = ex.Id,
                Name = ex.Name,
                Position = ToVec2(ex.Position, $"exit[{ex.Id}].position"),
                Radius = ex.Radius,
                TargetLevelId = ex.TargetLevelId,
                RequiresBossDefeated = ex.RequiresBossDefeated,
                RequiresAllEnemiesDefeated = ex.RequiresAllEnemiesDefeated,
                CompletesGame = ex.CompletesGame
            });
        }

        return new WorldBlueprint(
            outer,
            playerSpawn,
            obstacles,
            ghosts,
            shrines,
            levers,
            pickups,
            mirrors,
            rooms,
            exits,
            LevelId: string.IsNullOrWhiteSpace(doc.Id) ? "unnamed" : doc.Id,
            LevelTitle: string.IsNullOrWhiteSpace(doc.Title) ? "Unbenannter Raum" : doc.Title,
            InitialBanner: doc.InitialBanner,
            VictoryOnBossBanish: doc.VictoryOnBossBanish);
    }

    internal static Vector2d ToVec2(double[]? arr, string field)
    {
        if (arr == null || arr.Length != 2)
            throw new InvalidOperationException($"Field '{field}' must contain exactly 2 numbers [x, y].");
        return new Vector2d(arr[0], arr[1]);
    }
}
