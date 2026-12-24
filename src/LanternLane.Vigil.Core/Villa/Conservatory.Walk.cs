using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Core.Villa;

/// <summary>The conservatory for a hunter who walks in through its door instead of standing in the middle of the fight.</summary>
public static partial class Conservatory
{
    /// <summary>South of this line the nave begins and the two lurkers wake. Up to there the hunter may look round, or leave again.</summary>
    public const double WakesSouthOf = 12.6;

    /// <param name="beaten">Nobody is there any more.</param>
    /// <param name="again">They have beaten the hunter: the next try begins in the nave, not at the door.</param>
    public static DuelSimulation WalkIn(uint seed, bool beaten, bool again = false, DuelTeacher? lessons = null)
    {
        if (beaten) return new DuelSimulation(Room(Arrival), seed, Array.Empty<DuelGhost>());
        if (again) return Enter(seed, lessons: lessons);
        var sim = Enter(seed, Arrival, lessons: lessons);
        foreach (var g in sim.Ghosts) g.Asleep = true;
        return sim;
    }

    /// <summary>Whoever goes round the end of the wall towards the stair wakes them too, or one could slip past them to the terrace.</summary>
    private static bool PastTheWall(Vector2d p) => p.x > WallWestX && p.y < TerraceMinY;

    /// <summary>The door the hunter goes through: the one on the terrace leads into the library, once nobody is left here.</summary>
    public static string? Through(DuelSimulation sim) =>
        Door(sim.Hunter, sim.Loft) is { } door && (door != "terrace" || sim.Ghosts.All(g => !g.Alive)) ? door : null;

    /// <summary>True in the step in which they wake.</summary>
    public static bool Wake(DuelSimulation sim)
    {
        if (sim.Hunter.y >= WakesSouthOf && !PastTheWall(sim.Hunter) || !sim.Ghosts.Any(g => g is { Alive: true, Asleep: true, After: null })) return false;
        foreach (var g in sim.Ghosts.Where(g => g.After == null)) (g.Asleep, g.Knows, g.KnowsAge) = (false, sim.Hunter, 0);
        return true;
    }

    /// <summary>
    /// The quiet camera looks straight north to the great window, as the fight camera does. So the wall between the floors is never in its way, and the
    /// thin columns open around whoever stands behind them, but the camera must not stand inside one. To the south the room is open.
    /// </summary>
    public static QuietView Quiet() => new()
    {
        Focus = h => new Vector2d(h.x, Depth + 14),
        Allowed = p => p.x is > 0.3 and < Width - 0.3 && p.y is > -1.2 and < Depth - 0.35 && Columns.All(c => c.Distance(p) > ColumnRadius + 0.35)
    };
}
