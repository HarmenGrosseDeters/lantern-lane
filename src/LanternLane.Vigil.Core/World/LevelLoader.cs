using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.World;

/// <summary>
/// Strictly loads Vigil level blueprints from JSON documents (embedded resources or external files)
/// paired with <see cref="EnemyCatalog"/> definitions. Unknown/misspelt fields, missing required fields,
/// unsupported versions, and invalid ranges fail with messages naming the file and field.
/// </summary>
public static class LevelLoader
{
    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    public static LevelDocument ParseDocument(string json, string sourceName = "<level.json>")
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException($"Level data error in '{sourceName}': JSON cannot be empty.");

        LevelDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize<LevelDocument>(json, JsonOpts);
        }
        catch (JsonException ex)
        {
            string field = string.IsNullOrWhiteSpace(ex.Path) ? "$" : ex.Path;
            throw new InvalidDataException($"Level data error in '{sourceName}' at field '{field}': {ex.Message}", ex);
        }

        if (doc == null)
            throw new InvalidDataException($"Level data error in '{sourceName}': failed to deserialize document.");
        if (doc.Version != LevelDocument.SupportedVersion)
            throw new InvalidDataException($"Level data error in '{sourceName}' at field 'version': unsupported version {doc.Version} (supported: {LevelDocument.SupportedVersion}).");

        return doc;
    }

    public static LevelDocument LoadEmbeddedDocument(string levelId)
    {
        var asm = Assembly.GetExecutingAssembly();
        string resName = $"LanternLane.Vigil.Core.Data.Levels.{levelId}.json";
        using var stream = asm.GetManifestResourceStream(resName)
            ?? throw new InvalidOperationException($"Missing embedded level resource '{resName}'.");
        using var reader = new StreamReader(stream);
        return ParseDocument(reader.ReadToEnd(), $"{levelId}.json");
    }

    public static WorldBlueprint LoadEmbedded(string levelId, EnemyCatalog? enemies = null) =>
        BuildBlueprint(LoadEmbeddedDocument(levelId), enemies, $"{levelId}.json");

    public static WorldBlueprint LoadFromJson(string json, EnemyCatalog? enemies = null, string sourceName = "<level.json>") =>
        BuildBlueprint(ParseDocument(json, sourceName), enemies, sourceName);

    public static WorldBlueprint LoadFromFile(string path, EnemyCatalog? enemies = null)
    {
        string fileName = Path.GetFileName(path);
        return BuildBlueprint(ParseDocument(File.ReadAllText(path), fileName), enemies, fileName);
    }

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

    public static bool LevelExists(string? levelId)
    {
        if (string.IsNullOrWhiteSpace(levelId)) return false;
        string trimmed = levelId.Trim();
        return ListEmbeddedLevelIds().Any(id => string.Equals(id, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public static WorldBlueprint BuildBlueprint(LevelDocument doc, EnemyCatalog? enemies = null, string sourceName = "<level.json>")
    {
        if (doc == null) throw new ArgumentNullException(nameof(doc));
        if (doc.Version != LevelDocument.SupportedVersion)
            throw new InvalidDataException($"Level data error in '{sourceName}' at field 'version': unsupported version {doc.Version} (supported: {LevelDocument.SupportedVersion}).");

        var catalog = enemies ?? EnemyCatalog.Default;

        if (doc.OuterBoundary == null)
            throw new InvalidDataException($"Level data error in '{sourceName}' at field 'outerBoundary': cannot be null.");
        var outerVerts = doc.OuterBoundary.ToVertices();
        if (outerVerts.Length < 3)
            throw new InvalidDataException($"Level data error in '{sourceName}' at field 'outerBoundary': needs at least 3 vertices.");
        var outer = new Polygon2d(outerVerts);
        var playerSpawn = ToVec2(doc.PlayerSpawn, "playerSpawn", sourceName);

        var walls = doc.Walls ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'walls': cannot be null.");
        var gates = doc.Gates ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'gates': cannot be null.");
        var pillars = doc.Pillars ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'pillars': cannot be null.");
        var leversDef = doc.Levers ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'levers': cannot be null.");
        var shrinesDef = doc.Shrines ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'shrines': cannot be null.");
        var mirrorsDef = doc.Mirrors ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'mirrors': cannot be null.");
        var pickupsDef = doc.Pickups ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'pickups': cannot be null.");
        var enemiesDef = doc.Enemies ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'enemies': cannot be null.");
        var zonesDef = doc.Zones ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'zones': cannot be null.");
        var exitsDef = doc.Exits ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'exits': cannot be null.");

        var obstacles = new List<LevelObstacle>(walls.Count + gates.Count + pillars.Count);
        for (int i = 0; i < walls.Count; i++)
        {
            var w = walls[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'walls[{i}]': cannot be null.");
            RequirePositive(w.ExtrudeHeight, $"walls[{i}].extrudeHeight", sourceName);
            RequirePositiveInt(w.Integrity, $"walls[{i}].integrity", sourceName);
            obstacles.Add(VigilLevelGeometry.CreateObstacle(
                w.Id, w.Name, ObstacleKind.SolidWall, w.Shape.ToVertices(), w.ExtrudeHeight, w.Integrity));
        }
        for (int i = 0; i < gates.Count; i++)
        {
            var g = gates[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'gates[{i}]': cannot be null.");
            RequirePositive(g.ExtrudeHeight, $"gates[{i}].extrudeHeight", sourceName);
            RequirePositiveInt(g.Integrity, $"gates[{i}].integrity", sourceName);
            obstacles.Add(VigilLevelGeometry.CreateObstacle(
                g.Id, g.Name, ObstacleKind.ShortcutGate, g.Shape.ToVertices(), g.ExtrudeHeight, g.Integrity));
        }
        for (int i = 0; i < pillars.Count; i++)
        {
            var p = pillars[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'pillars[{i}]': cannot be null.");
            RequirePositive(p.ExtrudeHeight, $"pillars[{i}].extrudeHeight", sourceName);
            RequirePositiveInt(p.Integrity, $"pillars[{i}].integrity", sourceName);
            var kind = p.Brittle ? ObstacleKind.BrittlePillar : ObstacleKind.SolidPillar;
            obstacles.Add(VigilLevelGeometry.CreateObstacle(
                p.Id, p.Name, kind, p.Shape.ToVertices(), p.ExtrudeHeight, p.Integrity));
        }

        var ghosts = new List<GhostEntity>(enemiesDef.Count);
        for (int i = 0; i < enemiesDef.Count; i++)
        {
            var e = enemiesDef[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'enemies[{i}]': cannot be null.");
            if (!catalog.TryGet(e.EnemyId, out var def))
                throw new InvalidDataException($"Level data error in '{sourceName}' at field 'enemies[{i}].enemyId': unknown enemy id '{e.EnemyId}'.");
            ghosts.Add(new GhostEntity(e.Id, e.Name, def, ToVec2(e.Position, $"enemies[{i}].position", sourceName)));
        }

        var shrines = new List<ShrineEntity>(shrinesDef.Count);
        for (int i = 0; i < shrinesDef.Count; i++)
        {
            var s = shrinesDef[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'shrines[{i}]': cannot be null.");
            RequirePositive(s.InteractRadius, $"shrines[{i}].interactRadius", sourceName);
            shrines.Add(new ShrineEntity
            {
                Id = s.Id,
                Name = s.Name,
                Position = ToVec2(s.Position, $"shrines[{i}].position", sourceName),
                InteractRadius = s.InteractRadius
            });
        }

        var levers = new List<ShortcutLeverEntity>(leversDef.Count);
        for (int i = 0; i < leversDef.Count; i++)
        {
            var lv = leversDef[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'levers[{i}]': cannot be null.");
            levers.Add(new ShortcutLeverEntity
            {
                Id = lv.Id,
                TargetGateObstacleId = lv.TargetGateId,
                Position = ToVec2(lv.Position, $"levers[{i}].position", sourceName)
            });
        }

        var pickups = new List<WorldPickup>(pickupsDef.Count);
        for (int i = 0; i < pickupsDef.Count; i++)
        {
            var pk = pickupsDef[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'pickups[{i}]': cannot be null.");
            pickups.Add(new WorldPickup
            {
                Id = pk.Id,
                Position = ToVec2(pk.Position, $"pickups[{i}].position", sourceName),
                Label = pk.Label,
                GrantsTrap = pk.GrantsTrap,
                GrantsRelic = pk.GrantsRelic
            });
        }

        var mirrors = new List<MirrorPrismEntity>(mirrorsDef.Count);
        for (int i = 0; i < mirrorsDef.Count; i++)
        {
            var m = mirrorsDef[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'mirrors[{i}]': cannot be null.");
            RequirePositive(m.HalfWidth, $"mirrors[{i}].halfWidth", sourceName);
            var nRaw = ToVec2(m.Normal, $"mirrors[{i}].normal", sourceName);
            if (nRaw.LengthSquared < 1e-12)
                throw new InvalidDataException($"Level data error in '{sourceName}' at field 'mirrors[{i}].normal': normal vector cannot be zero.");
            mirrors.Add(new MirrorPrismEntity
            {
                Id = m.Id,
                Position = ToVec2(m.Position, $"mirrors[{i}].position", sourceName),
                Normal = nRaw.Normalized,
                HalfWidth = m.HalfWidth,
                Permanent = m.Permanent
            });
        }

        var rooms = new List<RoomZoneDef>(zonesDef.Count);
        for (int i = 0; i < zonesDef.Count; i++)
        {
            var z = zonesDef[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'zones[{i}]': cannot be null.");
            if (z.Bounds == null || z.Bounds.Length != 4 || z.Bounds.Any(v => !double.IsFinite(v)))
                throw new InvalidDataException($"Level data error in '{sourceName}' at field 'zones[{i}].bounds': requires 4 finite numbers [minX, minY, maxX, maxY].");
            if (z.Bounds[0] >= z.Bounds[2] || z.Bounds[1] >= z.Bounds[3])
                throw new InvalidDataException($"Level data error in '{sourceName}' at field 'zones[{i}].bounds': min must be less than max.");
            rooms.Add(new RoomZoneDef(
                z.Id,
                z.Title,
                new AxisAlignedBox2d(z.Bounds[0], z.Bounds[1], z.Bounds[2], z.Bounds[3]),
                z.AmbientHint));
        }

        var exits = new List<LevelExitEntity>(exitsDef.Count);
        for (int i = 0; i < exitsDef.Count; i++)
        {
            var ex = exitsDef[i] ?? throw new InvalidDataException($"Level data error in '{sourceName}' at field 'exits[{i}]': cannot be null.");
            RequirePositive(ex.Radius, $"exits[{i}].radius", sourceName);
            exits.Add(new LevelExitEntity
            {
                Id = ex.Id,
                Name = ex.Name,
                Position = ToVec2(ex.Position, $"exits[{i}].position", sourceName),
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

    internal static Vector2d ToVec2(double[]? arr, string field, string sourceName = "<level.json>")
    {
        if (arr == null || arr.Length != 2 || !double.IsFinite(arr[0]) || !double.IsFinite(arr[1]))
            throw new InvalidDataException($"Level data error in '{sourceName}' at field '{field}': must contain 2 finite numbers [x, y].");
        return new Vector2d(arr[0], arr[1]);
    }

    private static void RequirePositive(double value, string field, string sourceName)
    {
        if (!double.IsFinite(value) || value <= 0.0)
            throw new InvalidDataException($"Level data error in '{sourceName}' at field '{field}': must be finite and > 0 (got {value}).");
    }

    private static void RequirePositiveInt(int value, string field, string sourceName)
    {
        if (value <= 0)
            throw new InvalidDataException($"Level data error in '{sourceName}' at field '{field}': must be > 0 (got {value}).");
    }
}
