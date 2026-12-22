using LanternLane.Vigil.Core.World;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilLevelValidatorTests
{
    [Fact]
    public void AllEmbeddedLevels_LoadStrictlyAndPassValidationWithZeroErrors()
    {
        var levelIds = LevelLoader.ListEmbeddedLevelIds();
        Assert.True(levelIds.Count >= 3, $"Expected at least 3 embedded levels, found {levelIds.Count}.");

        foreach (var id in levelIds)
        {
            var doc = LevelLoader.LoadEmbeddedDocument(id);
            var res = LevelValidator.Validate(doc, sourceName: $"{id}.json");
            Assert.True(res.IsValid, $"Embedded level '{id}.json' failed validation:\n{res.Summary}");

            // Ensure blueprint also instantiates cleanly
            var bp = LevelLoader.LoadEmbedded(id);
            Assert.Equal(id, bp.LevelId);
        }
    }

    [Fact]
    public void StrictLevelJson_RejectsMisspeltFieldsAndUnsupportedVersion_NamingFileAndField()
    {
        const string badEnemiesKey = """
        {
          "version": 1,
          "id": "typo_room",
          "title": "Typo",
          "outerBoundary": { "type": "rect", "rect": [0, 0, 20, 16] },
          "playerSpawn": [3, 8],
          "enemys": [],
          "zones": [{ "id": "z", "title": "Z", "bounds": [0, 0, 20, 16] }]
        }
        """;
        var res1 = LevelValidator.ValidateJson(badEnemiesKey, sourceName: "typo_room.json");
        Assert.False(res1.IsValid);
        Assert.Contains(res1.Errors, e => e.Contains("typo_room.json") && e.Contains("enemys"));

        const string badExitField = """
        {
          "version": 1,
          "id": "typo_exit",
          "title": "Typo Exit",
          "outerBoundary": { "type": "rect", "rect": [0, 0, 20, 16] },
          "playerSpawn": [3, 8],
          "zones": [{ "id": "z", "title": "Z", "bounds": [0, 0, 20, 16] }],
          "exits": [{ "id": 1, "name": "Out", "position": [16, 8], "requiresBossDefeatet": true }]
        }
        """;
        var res2 = LevelValidator.ValidateJson(badExitField, sourceName: "typo_exit.json");
        Assert.False(res2.IsValid);
        Assert.Contains(res2.Errors, e => e.Contains("typo_exit.json") && e.Contains("requiresBossDefeatet"));

        const string badVersion = """
        {
          "version": 99,
          "id": "v99_room",
          "title": "Future",
          "outerBoundary": { "type": "rect", "rect": [0, 0, 20, 16] },
          "playerSpawn": [3, 8],
          "zones": [{ "id": "z", "title": "Z", "bounds": [0, 0, 20, 16] }]
        }
        """;
        var res3 = LevelValidator.ValidateJson(badVersion, sourceName: "v99_room.json");
        Assert.False(res3.IsValid);
        Assert.Contains(res3.Errors, e => e.Contains("v99_room.json") && e.Contains("version", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void NullCollectionsAndNullElements_ReportErrorsInsteadOfThrowing()
    {
        var doc = BuildMinimalValidRoom();
        doc.Walls = null;
        doc.Enemies = new List<LevelEnemySpawnDef> { null! };

        var res = LevelValidator.Validate(doc, sourceName: "nulls.json");
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("walls") && e.Contains("null", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(res.Errors, e => e.Contains("enemies[0]") && e.Contains("null", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void UnwinnableRoom_WithoutExitOrBoss_IsRejected()
    {
        var doc = BuildMinimalValidRoom();
        doc.Exits!.Clear();
        // Only enemy is a normal lantern_stalker (not a boss) and no completing exit
        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("cannot be won", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void OverlappingWalls_AreRejected()
    {
        var doc = BuildMinimalValidRoom();
        doc.Walls!.Add(new LevelWallDef { Id = 601, Name = "Mauer-A", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 8.0, 2.0, 12.0, 4.0 } } });
        doc.Walls.Add(new LevelWallDef { Id = 602, Name = "Mauer-B", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 1.0, 11.5, 5.0 } } });

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("Mauer-A") && e.Contains("Mauer-B") && e.Contains("overlap", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EnemiesOnSameSpotOrOnPlayer_AreRejected()
    {
        var doc = BuildMinimalValidRoom();
        doc.Enemies!.Add(new LevelEnemySpawnDef { Id = 2, EnemyId = "lantern_stalker", Name = "Doppel-Geist", Position = new[] { 15.0, 8.0 } });
        doc.Enemies.Add(new LevelEnemySpawnDef { Id = 3, EnemyId = "lantern_stalker", Name = "Spieler-Geist", Position = new[] { 3.2, 8.0 } });

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("Doppel-Geist") && e.Contains("overlap", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(res.Errors, e => e.Contains("Spieler-Geist") && e.Contains("player spawn", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void UnknownExitTargetLevelId_IsRejected()
    {
        var doc = BuildMinimalValidRoom();
        doc.Exits![0].TargetLevelId = "non_existent_level";

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("targetLevelId") && e.Contains("non_existent_level"));
    }

    [Fact]
    public void EnemyWallClearance_UsesEachEnemysOwnRadius()
    {
        var doc = BuildMinimalValidRoom();
        // SextonBoss has radius 1.05m; place 0.72m from outer wall (> 0.48m agent radius, but < 1.05m boss radius!)
        doc.Enemies!.Add(new LevelEnemySpawnDef { Id = 9, EnemyId = "sexton_boss", Name = "Enger-Boss", Position = new[] { 12.0, 0.72 } });

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("Enger-Boss") && e.Contains("1.05"));
    }

    [Fact]
    public void SelfIntersectingPolygon_IsRejectedWithClearMessage()
    {
        var doc = BuildMinimalValidRoom();
        doc.Walls!.Add(new LevelWallDef
        {
            Id = 500,
            Name = "Bowtie-Mauer",
            Shape = new LevelShapeDef
            {
                Type = "polygon",
                Points = new List<double[]>
                {
                    new[] { 8.0, 4.0 },
                    new[] { 12.0, 8.0 },
                    new[] { 12.0, 4.0 },
                    new[] { 8.0, 8.0 }
                }
            }
        });

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("Bowtie-Mauer") && e.Contains("self-intersecting", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DegenerateZeroAreaPolygon_IsRejectedWithClearMessage()
    {
        var doc = BuildMinimalValidRoom();
        doc.Pillars!.Add(new LevelPillarDef
        {
            Id = 501,
            Name = "Linien-Säule",
            Shape = new LevelShapeDef
            {
                Type = "polygon",
                Points = new List<double[]>
                {
                    new[] { 8.0, 4.0 },
                    new[] { 10.0, 4.0 },
                    new[] { 12.0, 4.0 }
                }
            }
        });

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("Linien-Säule") && e.Contains("area", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SpawnInsideWall_IsRejectedWithClearMessage()
    {
        var doc = BuildMinimalValidRoom();
        doc.Walls!.Add(new LevelWallDef
        {
            Id = 510,
            Name = "Mittelblock",
            Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 9.0, 6.0, 11.0, 10.0 } }
        });
        doc.Enemies![0].Position = new[] { 10.0, 8.0 };

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("spawns inside", StringComparison.OrdinalIgnoreCase) && e.Contains("Mittelblock"));
    }

    [Fact]
    public void UnreachableRoomKeyAndExit_AreRejectedViaNavMeshPath2d()
    {
        var doc = BuildMinimalValidRoom();
        doc.Walls!.Add(new LevelWallDef
        {
            Id = 520,
            Name = "Dichte-Trennwand",
            Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 0.0, 11.0, 16.0 } }
        });
        doc.Pickups!.Add(new LevelPickupDef { Id = 1, Label = "Abgesperrtes Relikt", Position = new[] { 15.0, 12.0 } });
        doc.Zones!.Add(new LevelZoneDef { Id = "east", Title = "Ostkammer", Bounds = new[] { 11.0, 0.0, 20.0, 16.0 }, AmbientHint = "Versperrt" });

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("Ostkammer") && e.Contains("NavMeshPath2d"));
        Assert.Contains(res.Errors, e => e.Contains("Abgesperrtes Relikt") && e.Contains("NavMeshPath2d"));
        Assert.Contains(res.Errors, e => e.Contains("Ausgang") && e.Contains("NavMeshPath2d"));
    }

    [Fact]
    public void GateWithLeverLockedBehindItself_IsRejectedAsLockInGate()
    {
        var doc = BuildMinimalValidRoom();
        doc.Walls!.Add(new LevelWallDef { Id = 530, Name = "Wand-Süd", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 0.0, 11.0, 6.0 } } });
        doc.Walls.Add(new LevelWallDef { Id = 531, Name = "Wand-Nord", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 10.0, 11.0, 16.0 } } });
        doc.Gates!.Add(new LevelGateDef { Id = 532, Name = "Fallen-Tor", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.1, 6.0, 10.9, 10.0 } } });
        doc.Levers!.Add(new LevelLeverDef { Id = 1, TargetGateId = 532, Position = new[] { 13.5, 8.0 } });

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("Fallen-Tor") && e.Contains("lock", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void GateWithReachableLever_PassesValidation_UnlessShrineIsTrappedBehindIt()
    {
        var doc = BuildMinimalValidRoom();
        doc.Walls!.Add(new LevelWallDef { Id = 540, Name = "Wand-Süd", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 0.0, 11.0, 6.0 } } });
        doc.Walls.Add(new LevelWallDef { Id = 541, Name = "Wand-Nord", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 10.0, 11.0, 16.0 } } });
        doc.Gates!.Add(new LevelGateDef { Id = 542, Name = "Gruft-Tor", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.1, 6.0, 10.9, 10.0 } } });
        doc.Levers!.Add(new LevelLeverDef { Id = 1, TargetGateId = 542, Position = new[] { 8.0, 8.0 } });

        var validRes = LevelValidator.Validate(doc);
        Assert.True(validRes.IsValid, validRes.Summary);

        doc.Shrines!.Add(new LevelShrineDef { Id = 2, Name = "Fallen-Schrein", Position = new[] { 14.0, 8.0 } });
        var trappedRes = LevelValidator.Validate(doc);
        Assert.False(trappedRes.IsValid);
        Assert.Contains(trappedRes.Errors, e => e.Contains("Fallen-Schrein") && e.Contains("lock", StringComparison.OrdinalIgnoreCase));
    }

    private static LevelDocument BuildMinimalValidRoom() => new()
    {
        Version = 1,
        Id = "test_room",
        Title = "Testraum",
        OuterBoundary = new LevelShapeDef { Type = "rect", Rect = new[] { 0.0, 0.0, 20.0, 16.0 } },
        PlayerSpawn = new[] { 3.0, 8.0 },
        Shrines = new List<LevelShrineDef>
        {
            new() { Id = 1, Name = "Start-Schrein", Position = new[] { 5.0, 8.0 } }
        },
        Enemies = new List<LevelEnemySpawnDef>
        {
            new() { Id = 1, EnemyId = "lantern_stalker", Position = new[] { 15.0, 8.0 } }
        },
        Zones = new List<LevelZoneDef>
        {
            new() { Id = "west", Title = "Westkammer", Bounds = new[] { 0.0, 0.0, 10.0, 16.0 }, AmbientHint = "Start" }
        },
        Exits = new List<LevelExitDef>
        {
            new() { Id = 1, Name = "Ausgang", Position = new[] { 17.5, 8.0 }, Radius = 1.5, CompletesGame = true }
        }
    };
}
