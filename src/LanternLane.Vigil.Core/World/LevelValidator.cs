using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.World;

public sealed record LevelValidationResult(bool IsValid, IReadOnlyList<string> Errors)
{
    public string Summary => IsValid
        ? "Level is valid."
        : string.Join(Environment.NewLine, Errors.Select((e, i) => $"{i + 1}. {e}"));
}

/// <summary>
/// Validates JSON-authored Vigil levels before loading or shipping:
/// <list type="bullet">
///   <item>Strict version, required/range checks, and null-safe collection/element reporting,</item>
///   <item>Valid simple non-degenerate polygons with no overlapping walls/obstacles,</item>
///   <item>Nothing spawns inside a wall, overlapping another enemy, overlapping the player, or violating each enemy's own radius clearance,</item>
///   <item>Every room zone, pickup/key, lever, shrine, enemy, and exit is reachable via <see cref="NavMeshPath2d"/>,</item>
///   <item>Room is winnable (completing exit or boss with victoryOnBossBanish), exit <c>targetLevelId</c> references a known level, and no gate can lock the player in.</item>
/// </list>
/// </summary>
public static class LevelValidator
{
    public const double DefaultAgentRadius = 0.48;

    public static LevelValidationResult ValidateJson(
        string json,
        EnemyCatalog? enemies = null,
        double agentRadius = DefaultAgentRadius,
        string sourceName = "<level.json>",
        IEnumerable<string>? knownLevelIds = null)
    {
        LevelDocument doc;
        try
        {
            doc = LevelLoader.ParseDocument(json, sourceName);
        }
        catch (Exception ex)
        {
            return new LevelValidationResult(false, new[] { ex.Message });
        }
        return Validate(doc, enemies, agentRadius, sourceName, knownLevelIds);
    }

    public static LevelValidationResult Validate(
        LevelDocument doc,
        EnemyCatalog? enemies = null,
        double agentRadius = DefaultAgentRadius,
        string sourceName = "<level>",
        IEnumerable<string>? knownLevelIds = null)
    {
        var errors = new List<string>();
        if (doc == null)
        {
            errors.Add($"Level '{sourceName}': document is null.");
            return new LevelValidationResult(false, errors);
        }

        string fileTag = string.IsNullOrWhiteSpace(sourceName) || sourceName == "<level>"
            ? (string.IsNullOrWhiteSpace(doc.Id) ? "<level>" : $"{doc.Id}.json")
            : sourceName;

        var catalog = enemies ?? EnemyCatalog.Default;

        if (doc.Version != LevelDocument.SupportedVersion)
            errors.Add($"[{fileTag}] field 'version': unsupported level version {doc.Version} (supported: {LevelDocument.SupportedVersion}).");

        if (string.IsNullOrWhiteSpace(doc.Id))
            errors.Add($"[{fileTag}] field 'id': level is missing a non-empty 'id'.");

        // 1. Validate Outer Boundary polygon
        Polygon2d? outerPoly = ValidateShapePolygon($"[{fileTag}] outerBoundary", doc.OuterBoundary, errors);

        // 2. Validate Player Spawn syntax
        bool hasPlayerSpawn = TryReadVec2(doc.PlayerSpawn, $"[{fileTag}] playerSpawn", errors, out var playerSpawn);

        // 3. Validate all obstacle polygons (walls, gates, pillars), null safety, ranges, and unique IDs
        var obstacleIds = new HashSet<int>();
        var gateIds = new HashSet<int>();
        var obstacles = new List<(int Id, string Name, ObstacleKind Kind, Polygon2d Poly)>();

        void CheckObstacle(int id, string? name, ObstacleKind kind, LevelShapeDef? shape, double extrudeHeight, int integrity, string fieldPrefix)
        {
            string displayName = string.IsNullOrWhiteSpace(name) ? $"#{id}" : name!;
            string label = $"[{fileTag}] {fieldPrefix} '{displayName}' (#{id})";
            if (!obstacleIds.Add(id))
                errors.Add($"Duplicate obstacle id #{id} on {label}.");
            if (!double.IsFinite(extrudeHeight) || extrudeHeight <= 0.0)
                errors.Add($"{label}: field 'extrudeHeight' must be finite and > 0 (got {extrudeHeight}).");
            if (integrity <= 0)
                errors.Add($"{label}: field 'integrity' must be > 0 (got {integrity}).");

            var poly = ValidateShapePolygon(label, shape, errors);
            if (poly == null) return;

            if (outerPoly != null)
            {
                for (int i = 0; i < poly.VertexCount; i++)
                {
                    var v = poly[i];
                    if (!IsInsideOrOnRing(outerPoly, v, tol: 1e-4))
                    {
                        errors.Add($"{label} has vertex #{i} ({v.x:F2}, {v.y:F2}) outside outerBoundary.");
                        break;
                    }
                }
            }

            if (kind == ObstacleKind.ShortcutGate) gateIds.Add(id);
            obstacles.Add((id, displayName, kind, poly));
        }

        if (doc.Walls == null)
            errors.Add($"[{fileTag}] field 'walls': cannot be null (use [] for empty).");
        else
        {
            for (int i = 0; i < doc.Walls.Count; i++)
            {
                var w = doc.Walls[i];
                if (w == null) { errors.Add($"[{fileTag}] field 'walls[{i}]': entry is null."); continue; }
                CheckObstacle(w.Id, w.Name, ObstacleKind.SolidWall, w.Shape, w.ExtrudeHeight, w.Integrity, $"walls[{i}]");
            }
        }

        if (doc.Gates == null)
            errors.Add($"[{fileTag}] field 'gates': cannot be null (use [] for empty).");
        else
        {
            for (int i = 0; i < doc.Gates.Count; i++)
            {
                var g = doc.Gates[i];
                if (g == null) { errors.Add($"[{fileTag}] field 'gates[{i}]': entry is null."); continue; }
                CheckObstacle(g.Id, g.Name, ObstacleKind.ShortcutGate, g.Shape, g.ExtrudeHeight, g.Integrity, $"gates[{i}]");
            }
        }

        if (doc.Pillars == null)
            errors.Add($"[{fileTag}] field 'pillars': cannot be null (use [] for empty).");
        else
        {
            for (int i = 0; i < doc.Pillars.Count; i++)
            {
                var p = doc.Pillars[i];
                if (p == null) { errors.Add($"[{fileTag}] field 'pillars[{i}]': entry is null."); continue; }
                CheckObstacle(p.Id, p.Name, p.Brittle ? ObstacleKind.BrittlePillar : ObstacleKind.SolidPillar, p.Shape, p.ExtrudeHeight, p.Integrity, $"pillars[{i}]");
            }
        }

        // Check for overlapping obstacles (interior overlap area > 1e-4; flush edge-touching T-junctions are allowed)
        for (int i = 0; i < obstacles.Count; i++)
        {
            var a = obstacles[i];
            var boxA = a.Poly.Bounds;
            var gpA = new[] { new GeneralPolygon2d(a.Poly) };
            for (int j = i + 1; j < obstacles.Count; j++)
            {
                var b = obstacles[j];
                if (!boxA.Intersects(b.Poly.Bounds)) continue;
                var inter = Clipper2Polygons.Intersection(gpA, new[] { new GeneralPolygon2d(b.Poly) });
                if (inter.Ok && inter.Polygons.Count > 0)
                {
                    double overlapArea = inter.Polygons.Sum(p => Math.Abs(p.Area));
                    if (overlapArea > 1e-4)
                    {
                        errors.Add($"[{fileTag}] Obstacles '{a.Name}' (#{a.Id}) and '{b.Name}' (#{b.Id}) overlap (area {overlapArea:F2} m²).");
                    }
                }
            }
        }

        // 4. Validate enemy references, levers, shrines, pickups, mirrors, zones, exits (all null-safe!)
        var enemySpawns = new List<(int Id, string Name, Vector2d Pos, double Radius, bool IsBoss)>();
        var enemyIds = new HashSet<int>();
        if (doc.Enemies == null)
            errors.Add($"[{fileTag}] field 'enemies': cannot be null (use [] for empty).");
        else
        {
            for (int i = 0; i < doc.Enemies.Count; i++)
            {
                var e = doc.Enemies[i];
                if (e == null) { errors.Add($"[{fileTag}] field 'enemies[{i}]': entry is null."); continue; }
                if (!enemyIds.Add(e.Id))
                    errors.Add($"[{fileTag}] Duplicate enemy id #{e.Id}.");
                EnemyDefinition? def = null;
                if (string.IsNullOrWhiteSpace(e.EnemyId) || !catalog.TryGet(e.EnemyId, out def))
                    errors.Add($"[{fileTag}] Enemy #{e.Id} references unknown enemyId '{e.EnemyId}'.");
                string displayName = !string.IsNullOrWhiteSpace(e.Name) ? e.Name! : (def?.DisplayName ?? e.EnemyId ?? $"#{e.Id}");
                if (TryReadVec2(e.Position, $"[{fileTag}] Enemy '{displayName}' (#{e.Id}).position", errors, out var pos))
                {
                    double r = def?.Radius ?? agentRadius;
                    bool isBoss = def != null && (def.IsBoss || def.Archetype == GhostArchetype.SextonBoss);
                    enemySpawns.Add((e.Id, displayName, pos, r, isBoss));
                }
            }
        }

        var levers = new List<(int Id, int TargetGateId, Vector2d Pos)>();
        var leverIds = new HashSet<int>();
        if (doc.Levers == null)
            errors.Add($"[{fileTag}] field 'levers': cannot be null (use [] for empty).");
        else
        {
            for (int i = 0; i < doc.Levers.Count; i++)
            {
                var lv = doc.Levers[i];
                if (lv == null) { errors.Add($"[{fileTag}] field 'levers[{i}]': entry is null."); continue; }
                if (!leverIds.Add(lv.Id))
                    errors.Add($"[{fileTag}] Duplicate lever id #{lv.Id}.");
                if (!gateIds.Contains(lv.TargetGateId))
                    errors.Add($"[{fileTag}] Lever #{lv.Id} targets gate #{lv.TargetGateId}, which does not exist in 'gates'.");
                if (TryReadVec2(lv.Position, $"[{fileTag}] Lever #{lv.Id}.position", errors, out var pos))
                    levers.Add((lv.Id, lv.TargetGateId, pos));
            }
        }

        var shrines = new List<(int Id, string Name, Vector2d Pos)>();
        var shrineIds = new HashSet<int>();
        if (doc.Shrines == null)
            errors.Add($"[{fileTag}] field 'shrines': cannot be null (use [] for empty).");
        else
        {
            for (int i = 0; i < doc.Shrines.Count; i++)
            {
                var s = doc.Shrines[i];
                if (s == null) { errors.Add($"[{fileTag}] field 'shrines[{i}]': entry is null."); continue; }
                if (!shrineIds.Add(s.Id))
                    errors.Add($"[{fileTag}] Duplicate shrine id #{s.Id}.");
                if (!double.IsFinite(s.InteractRadius) || s.InteractRadius <= 0.0)
                    errors.Add($"[{fileTag}] Shrine '{s.Name}' (#{s.Id}): field 'interactRadius' must be finite and > 0.");
                if (TryReadVec2(s.Position, $"[{fileTag}] Shrine '{s.Name}' (#{s.Id}).position", errors, out var pos))
                    shrines.Add((s.Id, s.Name, pos));
            }
        }

        var pickups = new List<(int Id, string Label, Vector2d Pos)>();
        var pickupIds = new HashSet<int>();
        if (doc.Pickups == null)
            errors.Add($"[{fileTag}] field 'pickups': cannot be null (use [] for empty).");
        else
        {
            for (int i = 0; i < doc.Pickups.Count; i++)
            {
                var pk = doc.Pickups[i];
                if (pk == null) { errors.Add($"[{fileTag}] field 'pickups[{i}]': entry is null."); continue; }
                if (!pickupIds.Add(pk.Id))
                    errors.Add($"[{fileTag}] Duplicate pickup id #{pk.Id}.");
                if (TryReadVec2(pk.Position, $"[{fileTag}] Pickup '{pk.Label}' (#{pk.Id}).position", errors, out var pos))
                    pickups.Add((pk.Id, pk.Label, pos));
            }
        }

        var mirrors = new List<(int Id, Vector2d Pos)>();
        var mirrorIds = new HashSet<int>();
        if (doc.Mirrors == null)
            errors.Add($"[{fileTag}] field 'mirrors': cannot be null (use [] for empty).");
        else
        {
            for (int i = 0; i < doc.Mirrors.Count; i++)
            {
                var m = doc.Mirrors[i];
                if (m == null) { errors.Add($"[{fileTag}] field 'mirrors[{i}]': entry is null."); continue; }
                if (!mirrorIds.Add(m.Id))
                    errors.Add($"[{fileTag}] Duplicate mirror id #{m.Id}.");
                if (!double.IsFinite(m.HalfWidth) || m.HalfWidth <= 0.0)
                    errors.Add($"[{fileTag}] Mirror #{m.Id}: field 'halfWidth' must be finite and > 0.");
                if (TryReadVec2(m.Position, $"[{fileTag}] Mirror #{m.Id}.position", errors, out var pos))
                    mirrors.Add((m.Id, pos));
                if (TryReadVec2(m.Normal, $"[{fileTag}] Mirror #{m.Id}.normal", errors, out var norm) && norm.LengthSquared < 1e-10)
                    errors.Add($"[{fileTag}] Mirror #{m.Id} has a zero-length normal vector.");
            }
        }

        var zones = new List<RoomZoneDef>();
        var zoneIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (doc.Zones == null)
            errors.Add($"[{fileTag}] field 'zones': cannot be null.");
        else
        {
            for (int i = 0; i < doc.Zones.Count; i++)
            {
                var z = doc.Zones[i];
                if (z == null) { errors.Add($"[{fileTag}] field 'zones[{i}]': entry is null."); continue; }
                if (string.IsNullOrWhiteSpace(z.Id))
                    errors.Add($"[{fileTag}] field 'zones[{i}].id': room zone is missing a non-empty 'id'.");
                else if (!zoneIds.Add(z.Id))
                    errors.Add($"[{fileTag}] Duplicate room zone id '{z.Id}'.");

                if (z.Bounds == null || z.Bounds.Length != 4 || z.Bounds.Any(v => !double.IsFinite(v)))
                {
                    errors.Add($"[{fileTag}] Room zone '{z.Id}' must have 4 finite bounds [minX, minY, maxX, maxY].");
                }
                else if (z.Bounds[0] >= z.Bounds[2] || z.Bounds[1] >= z.Bounds[3])
                {
                    errors.Add($"[{fileTag}] Room zone '{z.Id}' has degenerate bounds [{z.Bounds[0]}, {z.Bounds[1]}, {z.Bounds[2]}, {z.Bounds[3]}].");
                }
                else
                {
                    zones.Add(new RoomZoneDef(z.Id, z.Title, new AxisAlignedBox2d(z.Bounds[0], z.Bounds[1], z.Bounds[2], z.Bounds[3]), z.AmbientHint));
                }
            }
        }

        var knownLevels = new HashSet<string>(
            knownLevelIds ?? LevelLoader.ListEmbeddedLevelIds(),
            StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(doc.Id))
            knownLevels.Add(doc.Id);

        var exits = new List<(int Id, string Name, Vector2d Pos, bool CompletesGame)>();
        var exitIds = new HashSet<int>();
        if (doc.Exits == null)
            errors.Add($"[{fileTag}] field 'exits': cannot be null (use [] for empty).");
        else
        {
            for (int i = 0; i < doc.Exits.Count; i++)
            {
                var ex = doc.Exits[i];
                if (ex == null) { errors.Add($"[{fileTag}] field 'exits[{i}]': entry is null."); continue; }
                if (!exitIds.Add(ex.Id))
                    errors.Add($"[{fileTag}] Duplicate exit id #{ex.Id}.");
                if (!double.IsFinite(ex.Radius) || ex.Radius <= 0.0)
                    errors.Add($"[{fileTag}] Exit '{ex.Name}' (#{ex.Id}) must have a finite positive radius.");
                if (!string.IsNullOrWhiteSpace(ex.TargetLevelId) && !knownLevels.Contains(ex.TargetLevelId!))
                    errors.Add($"[{fileTag}] Exit '{ex.Name}' (#{ex.Id}) references unknown targetLevelId '{ex.TargetLevelId}'.");
                if (TryReadVec2(ex.Position, $"[{fileTag}] Exit '{ex.Name}' (#{ex.Id}).position", errors, out var pos))
                    exits.Add((ex.Id, ex.Name, pos, ex.CompletesGame));
            }
        }

        // Winnability check: room must have either a completing exit OR a boss with victoryOnBossBanish=true
        bool hasCompletingExit = exits.Any(ex => ex.CompletesGame);
        bool hasBoss = enemySpawns.Any(e => e.IsBoss);
        bool canWinByBoss = doc.VictoryOnBossBanish && hasBoss;
        if (!hasCompletingExit && !canWinByBoss)
        {
            errors.Add($"[{fileTag}] Room cannot be won: add a completing exit (completesGame=true) or a boss enemy with victoryOnBossBanish=true.");
        }

        // If outer boundary or obstacle polygons are invalid, stop before triangulation / NavMeshPath2d checks
        if (outerPoly == null || !hasPlayerSpawn || errors.Any(e => e.Contains("polygon") || e.Contains("outerBoundary")))
            return new LevelValidationResult(false, errors);

        // 5. Nothing spawns inside a wall, outside outerBoundary, or violating radius clearance
        //    (enemies use their own radius!)
        void CheckSpawnNotInWall(string label, Vector2d pos, double? clearanceRadius)
        {
            if (!outerPoly.Contains(pos))
            {
                errors.Add($"{label} at ({pos.x:F2}, {pos.y:F2}) spawns outside outerBoundary.");
                return;
            }
            foreach (var obs in obstacles)
            {
                if (obs.Poly.Contains(pos))
                {
                    errors.Add($"{label} at ({pos.x:F2}, {pos.y:F2}) spawns inside {obs.Kind} '{obs.Name}' (#{obs.Id}).");
                    return;
                }
            }
            if (clearanceRadius.HasValue)
            {
                double req = clearanceRadius.Value;
                double outerDist = DistanceToRing(outerPoly, pos);
                if (outerDist < req - 1e-4)
                {
                    errors.Add($"{label} at ({pos.x:F2}, {pos.y:F2}) is too close to outerBoundary ({outerDist:F2}m < {req:F2}m clearance).");
                    return;
                }
                foreach (var obs in obstacles)
                {
                    double obsDist = DistanceToRing(obs.Poly, pos);
                    if (obsDist < req - 1e-4)
                    {
                        errors.Add($"{label} at ({pos.x:F2}, {pos.y:F2}) overlaps wall clearance of '{obs.Name}' (#{obs.Id}) ({obsDist:F2}m < {req:F2}m clearance).");
                        return;
                    }
                }
            }
        }

        double playerRadius = CombatConfig.Default.PlayerRadius;
        CheckSpawnNotInWall("Player spawn", playerSpawn, Math.Max(agentRadius, playerRadius));
        foreach (var e in enemySpawns)
            CheckSpawnNotInWall($"Enemy '{e.Name}' (#{e.Id})", e.Pos, Math.Max(agentRadius, e.Radius));
        foreach (var s in shrines) CheckSpawnNotInWall($"Shrine '{s.Name}' (#{s.Id})", s.Pos, agentRadius);
        foreach (var lv in levers) CheckSpawnNotInWall($"Lever #{lv.Id}", lv.Pos, agentRadius);
        foreach (var pk in pickups) CheckSpawnNotInWall($"Pickup '{pk.Label}' (#{pk.Id})", pk.Pos, agentRadius);
        foreach (var ex in exits) CheckSpawnNotInWall($"Exit '{ex.Name}' (#{ex.Id})", ex.Pos, agentRadius);
        foreach (var m in mirrors) CheckSpawnNotInWall($"Mirror #{m.Id}", m.Pos, clearanceRadius: null);

        // Enemy-vs-Player and Enemy-vs-Enemy spawn overlap checks
        for (int i = 0; i < enemySpawns.Count; i++)
        {
            var eA = enemySpawns[i];
            double distToPlayer = (eA.Pos - playerSpawn).Length;
            double minPlayerSep = eA.Radius + playerRadius;
            if (distToPlayer < minPlayerSep - 1e-4)
            {
                errors.Add($"[{fileTag}] Enemy '{eA.Name}' (#{eA.Id}) at ({eA.Pos.x:F2}, {eA.Pos.y:F2}) spawns overlapping player spawn (distance {distToPlayer:F2}m < {minPlayerSep:F2}m).");
            }

            for (int j = i + 1; j < enemySpawns.Count; j++)
            {
                var eB = enemySpawns[j];
                double distBetween = (eA.Pos - eB.Pos).Length;
                double minSep = eA.Radius + eB.Radius;
                if (distBetween < minSep - 1e-4)
                {
                    errors.Add($"[{fileTag}] Enemy '{eA.Name}' (#{eA.Id}) and Enemy '{eB.Name}' (#{eB.Id}) spawn overlapping each other (distance {distBetween:F2}m < {minSep:F2}m).");
                }
            }
        }

        // 6. Gate lock-in & NavMeshPath2d reachability analysis
        foreach (var gate in obstacles.Where(o => o.Kind == ObstacleKind.ShortcutGate))
        {
            if (!levers.Any(lv => lv.TargetGateId == gate.Id))
                errors.Add($"Gate '{gate.Name}' (#{gate.Id}) has no lever to open it and can permanently block or trap the player.");
        }

        var openedGates = new HashSet<int>();
        ConstrainedMesh2? spawnWalkableMesh = null;
        NavMeshPath2d? spawnNavSolver = null;

        for (int wave = 0; wave <= gateIds.Count + 1; wave++)
        {
            var walkablePolys = ComputeWalkablePolygons(outerPoly, obstacles, openedGates, agentRadius);
            var spawnRegion = walkablePolys.FirstOrDefault(p => p.Contains(playerSpawn));
            if (spawnRegion == null)
            {
                errors.Add($"Player spawn ({playerSpawn.x:F2}, {playerSpawn.y:F2}) is not located on any walkable NavMesh region.");
                return new LevelValidationResult(false, errors);
            }

            spawnWalkableMesh = TriangulateSafe(spawnRegion, "walkable NavMesh", errors);
            if (spawnWalkableMesh == null)
                return new LevelValidationResult(false, errors);

            spawnNavSolver = new NavMeshPath2d(spawnWalkableMesh);

            bool openedAny = false;
            foreach (var lv in levers)
            {
                if (openedGates.Contains(lv.TargetGateId)) continue;
                if (IsReachable(spawnWalkableMesh, spawnNavSolver, playerSpawn, lv.Pos))
                {
                    openedGates.Add(lv.TargetGateId);
                    openedAny = true;
                }
            }
            if (!openedAny) break;
        }

        if (spawnWalkableMesh == null || spawnNavSolver == null)
            return new LevelValidationResult(false, errors);

        foreach (var gate in obstacles.Where(o => o.Kind == ObstacleKind.ShortcutGate))
        {
            if (!openedGates.Contains(gate.Id))
            {
                var gateLevers = levers.Where(lv => lv.TargetGateId == gate.Id).Select(lv => $"#{lv.Id}").ToList();
                string leverText = gateLevers.Count > 0 ? string.Join(", ", gateLevers) : "none";
                errors.Add($"Gate '{gate.Name}' (#{gate.Id}) can lock the player out or in: its controlling lever ({leverText}) is not reachable via NavMeshPath2d while the gate is closed.");
            }
        }

        foreach (var gate in obstacles.Where(o => o.Kind == ObstacleKind.ShortcutGate))
        {
            var otherGatesOpen = new HashSet<int>(gateIds.Where(id => id != gate.Id));
            var polysWithGateClosed = ComputeWalkablePolygons(outerPoly, obstacles, otherGatesOpen, agentRadius);
            if (polysWithGateClosed.Count > 1)
            {
                var gateLevers = levers.Where(lv => lv.TargetGateId == gate.Id).ToList();
                foreach (var shrine in shrines)
                {
                    var shrineRegion = polysWithGateClosed.FirstOrDefault(p => p.Contains(shrine.Pos));
                    if (shrineRegion == null) continue;
                    var mesh = TriangulateSafe(shrineRegion, $"gate #{gate.Id} shrine pocket", errors);
                    if (mesh == null) continue;
                    var nav = new NavMeshPath2d(mesh);
                    bool canOpenFromShrine = gateLevers.Any(lv => IsReachable(mesh, nav, shrine.Pos, lv.Pos));
                    if (!canOpenFromShrine)
                    {
                        errors.Add($"Gate '{gate.Name}' (#{gate.Id}) can lock the player in at Shrine '{shrine.Name}' (#{shrine.Id}): none of the gate's levers are reachable from that shrine while the gate is closed.");
                    }
                }
            }
        }

        // 7. Verify EVERY room zone, pickup/key, lever, shrine, enemy, and exit is reachable via NavMeshPath2d
        foreach (var lv in levers)
        {
            if (!IsReachable(spawnWalkableMesh, spawnNavSolver, playerSpawn, lv.Pos))
                errors.Add($"Lever #{lv.Id} at ({lv.Pos.x:F2}, {lv.Pos.y:F2}) is not reachable from player spawn via NavMeshPath2d.");
        }

        foreach (var s in shrines)
        {
            if (!IsReachable(spawnWalkableMesh, spawnNavSolver, playerSpawn, s.Pos))
                errors.Add($"Shrine '{s.Name}' (#{s.Id}) at ({s.Pos.x:F2}, {s.Pos.y:F2}) is not reachable from player spawn via NavMeshPath2d.");
        }

        foreach (var pk in pickups)
        {
            if (!IsReachable(spawnWalkableMesh, spawnNavSolver, playerSpawn, pk.Pos))
                errors.Add($"Key/Pickup '{pk.Label}' (#{pk.Id}) at ({pk.Pos.x:F2}, {pk.Pos.y:F2}) is not reachable from player spawn via NavMeshPath2d.");
        }

        foreach (var e in enemySpawns)
        {
            if (!IsReachable(spawnWalkableMesh, spawnNavSolver, playerSpawn, e.Pos))
                errors.Add($"Enemy '{e.Name}' (#{e.Id}) at ({e.Pos.x:F2}, {e.Pos.y:F2}) is not reachable from player spawn via NavMeshPath2d.");
        }

        foreach (var ex in exits)
        {
            if (!IsReachable(spawnWalkableMesh, spawnNavSolver, playerSpawn, ex.Pos))
                errors.Add($"Exit '{ex.Name}' (#{ex.Id}) at ({ex.Pos.x:F2}, {ex.Pos.y:F2}) is not reachable from player spawn via NavMeshPath2d.");
        }

        foreach (var z in zones)
        {
            if (!IsZoneReachable(spawnWalkableMesh, spawnNavSolver, playerSpawn, z))
                errors.Add($"Room zone '{z.Id}' ('{z.Title}') is not reachable from player spawn via NavMeshPath2d.");
        }

        return new LevelValidationResult(errors.Count == 0, errors);
    }

    private static bool IsReachable(ConstrainedMesh2 mesh, NavMeshPath2d nav, Vector2d start, Vector2d goal)
    {
        if (!mesh.TryLocate(start, out _)) return false;
        if (!mesh.TryLocate(goal, out _)) return false;
        var res = nav.Find(start, goal);
        return res.Ok;
    }

    private static bool IsZoneReachable(ConstrainedMesh2 mesh, NavMeshPath2d nav, Vector2d start, RoomZoneDef zone)
    {
        var c = zone.Bounds.Center;
        if (IsReachable(mesh, nav, start, c)) return true;

        const int grid = 7;
        for (int iy = 1; iy < grid; iy++)
        {
            double ty = iy / (double)grid;
            double y = zone.Bounds.Min.y + ty * zone.Bounds.Height;
            for (int ix = 1; ix < grid; ix++)
            {
                double tx = ix / (double)grid;
                double x = zone.Bounds.Min.x + tx * zone.Bounds.Width;
                var pt = new Vector2d(x, y);
                if (IsReachable(mesh, nav, start, pt)) return true;
            }
        }

        for (int t = 0; t < mesh.Triangles.Count; t++)
        {
            var tr = mesh.Triangles[t];
            var cent = (mesh.Vertices[tr.a] + mesh.Vertices[tr.b] + mesh.Vertices[tr.c]) / 3.0;
            if (zone.Bounds.Contains(cent) && IsReachable(mesh, nav, start, cent))
                return true;
        }
        return false;
    }

    private static IReadOnlyList<GeneralPolygon2d> ComputeWalkablePolygons(
        Polygon2d outerBoundary,
        List<(int Id, string Name, ObstacleKind Kind, Polygon2d Poly)> obstacles,
        HashSet<int> openedGates,
        double agentRadius)
    {
        var outerGp = new GeneralPolygon2d(outerBoundary);
        var shrunkOuter = Clipper2Polygons.Offset(new[] { outerGp }, -agentRadius,
            new Clipper2Options { JoinType = JoinType.Miter, MiterLimit = 2.0 });
        IReadOnlyList<GeneralPolygon2d> baseWalkable = shrunkOuter.Ok && shrunkOuter.Polygons.Count > 0
            ? shrunkOuter.Polygons
            : new[] { outerGp };

        var activeObs = new List<GeneralPolygon2d>();
        foreach (var obs in obstacles)
        {
            if (obs.Kind == ObstacleKind.ShortcutGate && openedGates.Contains(obs.Id))
                continue;
            activeObs.Add(new GeneralPolygon2d(obs.Poly));
        }

        if (activeObs.Count == 0) return baseWalkable;

        var inflated = Clipper2Polygons.Offset(activeObs, agentRadius,
            new Clipper2Options { JoinType = JoinType.Bevel });
        if (!inflated.Ok || inflated.Polygons.Count == 0) return baseWalkable;

        var diff = Clipper2Polygons.Difference(baseWalkable, inflated.Polygons);
        return diff.Ok ? diff.Polygons : Array.Empty<GeneralPolygon2d>();
    }

    private static ConstrainedMesh2? TriangulateSafe(GeneralPolygon2d gp, string context, List<string> errors)
    {
        var input = new ConstrainedMesh2Input();
        void Add(Polygon2d ring, bool hole)
        {
            if (ring == null || ring.VertexCount < 3) return;
            var ids = new int[ring.VertexCount];
            for (int i = 0; i < ids.Length; i++)
            {
                ids[i] = input.Points.Count;
                input.Points.Add(ring[i]);
            }
            input.Rings.Add(new Mesh2Ring(ids, hole));
        }
        Add(gp.Outer, false);
        foreach (var h in gp.Holes) Add(h, true);
        var res = new ConstrainedDelaunayMesh2().Compute(input);
        if (res.Status != Triangulation2Status.Success || res.Mesh == null)
        {
            errors.Add($"Failed to triangulate {context}: {res.FailureKind} {res.FailureDetail}");
            return null;
        }
        return res.Mesh;
    }

    private static Polygon2d? ValidateShapePolygon(string label, LevelShapeDef? shape, List<string> errors)
    {
        if (shape == null)
        {
            errors.Add($"{label}: missing shape definition.");
            return null;
        }

        Vector2d[] pts;
        try
        {
            pts = shape.ToVertices();
        }
        catch (Exception ex)
        {
            errors.Add($"{label}: invalid polygon shape ({ex.Message}).");
            return null;
        }

        if (pts.Length < 3)
        {
            errors.Add($"{label}: polygon must have at least 3 vertices (found {pts.Length}).");
            return null;
        }

        for (int i = 0; i < pts.Length; i++)
        {
            if (!double.IsFinite(pts[i].x) || !double.IsFinite(pts[i].y))
            {
                errors.Add($"{label}: polygon vertex #{i} has non-finite coordinates.");
                return null;
            }
        }

        for (int i = 0; i < pts.Length; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Length];
            if ((b - a).Length < 1e-6)
            {
                errors.Add($"{label}: polygon has a degenerate zero-length edge between vertex #{i} and #{(i + 1) % pts.Length}.");
                return null;
            }
        }

        if (HasSelfIntersection(pts, out int edgeA, out int edgeB))
        {
            errors.Add($"{label}: polygon is self-intersecting (edge #{edgeA} intersects edge #{edgeB}).");
            return null;
        }

        var poly = new Polygon2d(pts);
        if (Math.Abs(poly.SignedArea) < 1e-4)
        {
            errors.Add($"{label}: polygon has zero or near-zero area ({poly.SignedArea:E2}).");
            return null;
        }

        if (poly.SignedArea < 0.0) poly.Reverse();
        return poly;
    }

    private static bool HasSelfIntersection(Vector2d[] pts, out int edgeA, out int edgeB)
    {
        int n = pts.Length;
        for (int i = 0; i < n; i++)
        {
            var segA = new Segment2d(pts[i], pts[(i + 1) % n]);
            for (int j = i + 2; j < n; j++)
            {
                if (i == 0 && j == n - 1) continue;
                var segB = new Segment2d(pts[j], pts[(j + 1) % n]);
                var intr = new IntrSegment2Segment2(segA, segB);
                intr.Find();
                if (intr.Quantity > 0)
                {
                    edgeA = i;
                    edgeB = j;
                    return true;
                }
            }
        }
        edgeA = edgeB = -1;
        return false;
    }

    private static bool TryReadVec2(double[]? arr, string field, List<string> errors, out Vector2d value)
    {
        if (arr == null || arr.Length != 2 || !double.IsFinite(arr[0]) || !double.IsFinite(arr[1]))
        {
            errors.Add($"Field '{field}' must be two finite numbers [x, y].");
            value = Vector2d.Zero;
            return false;
        }
        value = new Vector2d(arr[0], arr[1]);
        return true;
    }

    private static bool IsInsideOrOnRing(Polygon2d ring, Vector2d p, double tol) =>
        ring.Contains(p) || DistanceToRing(ring, p) <= tol;

    private static double DistanceToRing(Polygon2d ring, Vector2d p)
    {
        double bestSq = double.PositiveInfinity;
        int n = ring.VertexCount;
        for (int i = 0; i < n; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % n];
            var ab = b - a;
            double lenSq = ab.LengthSquared;
            double t = lenSq > 1e-14 ? Math.Clamp((p - a).Dot(ab) / lenSq, 0.0, 1.0) : 0.0;
            var closest = a + ab * t;
            double dSq = (p - closest).LengthSquared;
            if (dSq < bestSq) bestSq = dSq;
        }
        return Math.Sqrt(bestSq);
    }
}
