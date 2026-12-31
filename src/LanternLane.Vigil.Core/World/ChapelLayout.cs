namespace LanternLane.Vigil.Core.World;

/// <summary>
/// Convenience entry points loading the built-in Vigil levels from their JSON data files
/// (<c>Data/Levels/chapel.json</c> and <c>Data/Levels/combat_test_arena.json</c>).
/// </summary>
public static class ChapelLayout
{
    public const int ShortcutGateObstacleId = 109;

    public static WorldBlueprint BuildFullChapel() => LevelLoader.LoadEmbedded("chapel");

    public static WorldBlueprint BuildCombatTestArena() => LevelLoader.LoadEmbedded("combat_test_arena");
}
