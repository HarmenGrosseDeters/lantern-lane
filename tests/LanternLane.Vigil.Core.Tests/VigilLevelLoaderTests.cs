using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.World;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilLevelLoaderTests
{
    [Fact]
    public void ChapelJson_LoadsExpectedGoldenLayoutAndEntities()
    {
        var bp = LevelLoader.LoadEmbedded("chapel");

        Assert.Equal("chapel", bp.LevelId);
        Assert.Equal("Die Alte Kapelle", bp.LevelTitle);
        Assert.True(bp.VictoryOnBossBanish);
        Assert.Equal(4, bp.OuterBoundary.VertexCount);
        Assert.Equal(new Vector2d(0, 0), bp.OuterBoundary[0]);
        Assert.Equal(new Vector2d(48, 34), bp.OuterBoundary[2]);
        Assert.Equal(new Vector2d(4.4, 8.0), bp.PlayerSpawn);

        // 9 solid walls + 1 shortcut gate + 9 pillars (8 brittle + 1 solid) = 19 obstacles
        Assert.Equal(19, bp.Obstacles.Count);
        Assert.Equal(9, bp.Obstacles.Count(o => o.Kind == ObstacleKind.SolidWall));
        Assert.Equal(1, bp.Obstacles.Count(o => o.Kind == ObstacleKind.ShortcutGate));
        Assert.Equal(8, bp.Obstacles.Count(o => o.Kind == ObstacleKind.BrittlePillar));
        Assert.Equal(1, bp.Obstacles.Count(o => o.Kind == ObstacleKind.SolidPillar));
        Assert.Contains(bp.Obstacles, o => o.Id == ChapelLayout.ShortcutGateObstacleId && o.Kind == ObstacleKind.ShortcutGate);

        // 5 ghosts: Stalker, Warden, 2 Mirror Wraiths, Sexton Boss
        Assert.Equal(5, bp.Ghosts.Count);
        Assert.Equal(new[] { "lantern_stalker", "chain_warden", "mirror_wraith", "mirror_wraith", "sexton_boss" },
            bp.Ghosts.Select(g => g.EnemyId).ToArray());
        Assert.Equal(new Vector2d(33.2, 8.0), bp.Ghosts[4].SpawnPos);
        Assert.True(bp.Ghosts[4].IsBoss);

        // 1 shrine, 1 lever, 7 sparse pickups, 1 permanent mirror, 4 room zones, 1 exit
        Assert.Single(bp.Shrines);
        Assert.Equal(new Vector2d(7.5, 8.0), bp.Shrines[0].Position);
        Assert.Single(bp.Levers);
        Assert.Equal(ChapelLayout.ShortcutGateObstacleId, bp.Levers[0].TargetGateObstacleId);
        Assert.Equal(new Vector2d(18.6, 8.5), bp.Levers[0].Position);
        Assert.Equal(7, bp.Pickups.Count);
        Assert.Single(bp.PermanentMirrors);
        Assert.Equal(9001, bp.PermanentMirrors[0].Id);
        Assert.Equal(4, bp.Rooms.Count);
        Assert.Equal(new[] { "courtyard", "nave", "cloister", "sanctuary" }, bp.Rooms.Select(r => r.Id).ToArray());
        Assert.NotNull(bp.Exits);
        Assert.Single(bp.Exits!);
        Assert.True(bp.Exits![0].RequiresBossDefeated);
    }

    [Fact]
    public void CombatTestArenaJson_LoadsExpectedEntities()
    {
        var bp = LevelLoader.LoadEmbedded("combat_test_arena");

        Assert.Equal("combat_test_arena", bp.LevelId);
        Assert.Equal(new Vector2d(4.2, 8.0), bp.PlayerSpawn);
        Assert.Equal(2, bp.Obstacles.Count);
        Assert.Single(bp.Ghosts);
        Assert.Equal("chain_warden", bp.Ghosts[0].EnemyId);
        Assert.Single(bp.Shrines);
        Assert.Single(bp.Rooms);
    }

    [Fact]
    public void CustomPolygonRoom_CanBeLoadedPurelyFromJsonString()
    {
        const string json = """
        {
          "version": 1,
          "id": "hex_chamber",
          "title": "Sechseck-Kammer",
          "outerBoundary": {
            "type": "polygon",
            "points": [[0, 4], [4, 0], [16, 0], [20, 4], [20, 12], [16, 16], [4, 16], [0, 12]]
          },
          "playerSpawn": [3.0, 8.0],
          "walls": [],
          "gates": [],
          "pillars": [
            {
              "id": 10,
              "name": "Mittelstein",
              "brittle": true,
              "shape": { "type": "polygon", "points": [[9, 7], [11, 7], [11, 9], [9, 9]] },
              "extrudeHeight": 1.6,
              "integrity": 1
            }
          ],
          "levers": [],
          "shrines": [
            { "id": 1, "name": "Kammer-Laterne", "position": [5.0, 8.0] }
          ],
          "mirrors": [],
          "pickups": [],
          "enemies": [
            { "id": 1, "enemyId": "lantern_stalker", "position": [15.0, 8.0] }
          ],
          "zones": [
            { "id": "hex", "title": "Sechseck-Kammer", "bounds": [0, 0, 20, 16], "ambientHint": "Test" }
          ],
          "exits": [
            { "id": 1, "name": "Ausgang", "position": [17.5, 8.0], "radius": 1.5, "requiresAllEnemiesDefeated": true, "completesGame": true }
          ]
        }
        """;

        var bp = LevelLoader.LoadFromJson(json);
        Assert.Equal("hex_chamber", bp.LevelId);
        Assert.Equal(8, bp.OuterBoundary.VertexCount);
        Assert.Single(bp.Obstacles);
        Assert.Single(bp.Ghosts);
        Assert.Single(bp.Exits!);
    }
}
