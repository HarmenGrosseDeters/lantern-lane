using LanternLane.Vigil.Core.World;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilLevelValidatorTests
{
    [Fact]
    public void BuiltinChapelAndCombatArena_PassValidationWithZeroErrors()
    {
        var chapelRes = LevelValidator.Validate(LevelLoader.LoadEmbeddedDocument("chapel"));
        Assert.True(chapelRes.IsValid, chapelRes.Summary);

        var arenaRes = LevelValidator.Validate(LevelLoader.LoadEmbeddedDocument("combat_test_arena"));
        Assert.True(arenaRes.IsValid, arenaRes.Summary);

        var cryptRes = LevelValidator.Validate(LevelLoader.LoadEmbeddedDocument("crypt_trial"));
        Assert.True(cryptRes.IsValid, cryptRes.Summary);
    }

    [Fact]
    public void SelfIntersectingPolygon_IsRejectedWithClearMessage()
    {
        var doc = BuildMinimalValidRoom();
        doc.Walls.Add(new LevelWallDef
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
        doc.Pillars.Add(new LevelPillarDef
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
        doc.Walls.Add(new LevelWallDef
        {
            Id = 510,
            Name = "Mittelblock",
            Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 9.0, 6.0, 11.0, 10.0 } }
        });
        doc.Enemies[0].Position = new[] { 10.0, 8.0 };

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("spawns inside", StringComparison.OrdinalIgnoreCase) && e.Contains("Mittelblock"));
    }

    [Fact]
    public void UnreachableRoomKeyAndExit_AreRejectedViaNavMeshPath2d()
    {
        var doc = BuildMinimalValidRoom();
        // Full dividing wall across y = 0..16 at x = 10..11 with no doorway
        doc.Walls.Add(new LevelWallDef
        {
            Id = 520,
            Name = "Dichte-Trennwand",
            Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 0.0, 11.0, 16.0 } }
        });
        doc.Pickups.Add(new LevelPickupDef { Id = 1, Label = "Abgesperrtes Relikt", Position = new[] { 15.0, 12.0 } });
        doc.Zones.Add(new LevelZoneDef { Id = "east", Title = "Ostkammer", Bounds = new[] { 11.0, 0.0, 20.0, 16.0 }, AmbientHint = "Versperrt" });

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
        // Wall splits room with a gate doorway at y=6..10, but the lever sits on the FAR side (x=13) behind the closed gate!
        doc.Walls.Add(new LevelWallDef { Id = 530, Name = "Wand-Süd", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 0.0, 11.0, 6.0 } } });
        doc.Walls.Add(new LevelWallDef { Id = 531, Name = "Wand-Nord", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 10.0, 11.0, 16.0 } } });
        doc.Gates.Add(new LevelGateDef { Id = 532, Name = "Fallen-Tor", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.1, 6.0, 10.9, 10.0 } } });
        doc.Levers.Add(new LevelLeverDef { Id = 1, TargetGateId = 532, Position = new[] { 13.5, 8.0 } });

        var res = LevelValidator.Validate(doc);
        Assert.False(res.IsValid);
        Assert.Contains(res.Errors, e => e.Contains("Fallen-Tor") && e.Contains("lock", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void GateWithReachableLever_PassesValidation_UnlessShrineIsTrappedBehindIt()
    {
        var doc = BuildMinimalValidRoom();
        doc.Walls.Add(new LevelWallDef { Id = 540, Name = "Wand-Süd", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 0.0, 11.0, 6.0 } } });
        doc.Walls.Add(new LevelWallDef { Id = 541, Name = "Wand-Nord", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.0, 10.0, 11.0, 16.0 } } });
        doc.Gates.Add(new LevelGateDef { Id = 542, Name = "Gruft-Tor", Shape = new LevelShapeDef { Type = "rect", Rect = new[] { 10.1, 6.0, 10.9, 10.0 } } });
        // Lever on the player's side -> gate opens cleanly, so entire east side & exit become reachable!
        doc.Levers.Add(new LevelLeverDef { Id = 1, TargetGateId = 542, Position = new[] { 8.0, 8.0 } });

        var validRes = LevelValidator.Validate(doc);
        Assert.True(validRes.IsValid, validRes.Summary);

        // Now place a Shrine on the far side of the gate (where the lever isn't reachable if closed!) -> lock-in caught!
        doc.Shrines.Add(new LevelShrineDef { Id = 2, Name = "Fallen-Schrein", Position = new[] { 14.0, 8.0 } });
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
