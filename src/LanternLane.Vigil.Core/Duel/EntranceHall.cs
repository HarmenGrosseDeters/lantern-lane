using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The villa's entrance hall as the rules see it (docs/vigil/first-loop.md, part 2): 18 by 13, two pillars he can break. The foot of the
/// stair in the north-west corner is closed by a grille. Doors have names; what lies behind them is decided by whoever joins the rooms.
/// </summary>
public static class EntranceHall
{
    /// <summary>The foot of the stair: nobody walks there as long as the grille is shut.</summary>
    public const double StairEast = 3.3, StairSouth = 10.5;

    public static readonly IReadOnlyList<(string Name, Vector2d At)> Doors = new[]
    {
        ("front", new Vector2d(0, 3)), ("conservatory", new Vector2d(18, 2.5)), ("library", new Vector2d(18, 9.5)), ("chapel", new Vector2d(0, 9)),
        ("stairs", new Vector2d(2, StairSouth)), ("iron", new Vector2d(8, 13)), ("lift", new Vector2d(15.4, 13))
    };

    public const double DoorWidth = 2.2;
    /// <summary>So near he wakes. Until then he stands and waits, and the hunter may look round, or leave again.</summary>
    public const double WakesAt = 6.4;

    /// <summary>Where the hunter stands after coming through a door, and which way they look; null for a door nobody comes through yet.</summary>
    public static (Vector2d At, Vector2d Facing)? Arrival(string door) => door == "front" ? (new Vector2d(2.0, 3), Vector2d.AxisX) : null;

    /// <summary>The name of the open door the hunter is going through, or null.</summary>
    public static string? Through(Vector2d hunter) =>
        hunter.x <= DuelSimulation.HunterRadius + 0.05 && Math.Abs(hunter.y - Doors[0].At.y) <= DoorWidth / 2 - 0.2 ? Doors[0].Name : null;

    /// <summary>
    /// What the quiet camera turns towards: north to the stair and the clock. Beside a wall it looks along it, or it would stand behind it.
    /// </summary>
    public static Vector2d Focus(Vector2d hunter)
    {
        double free = Math.Clamp((Math.Min(hunter.x, 18 - hunter.x) - 0.5) / 2.5, 0, 1);
        return new Vector2d(hunter.x + (9 - hunter.x) * free, 24);
    }

    /// <summary>The walls are straight. To the south the hall is open for the camera, but too far out it would see the walls' ends.</summary>
    public static QuietView Quiet() => new() { Focus = Focus, Allowed = p => p.x is > 0.35 and < 18 - 0.35 && p.y is > -1.2 and < 13 - 0.35 };

    /// <summary>His health until he flees: with less, stepping back from every blow wins more than two fights in five. What the hunter has taken from him then stays for the next time.</summary>
    public const double FirstPart = 215;

    /// <summary>The foot of the stair in the room, then up: the landing, along the back wall, the gallery and out of sight.</summary>
    public static readonly IReadOnlyList<Vector2d> Flight = new Vector2d[] { new(1.6, 9.7), new(2.35, 13.75), new(3.2, 14.35), new(9.3, 14.35), new(14.6, 14.35), new(14.6, 15.4) };

    /// <summary>The first part of the Küster: at the end of it he runs up the stair.</summary>
    public static DuelSimulation Fight(uint seed, DuelTeacher? lessons = null, DuelRoom? room = null)
    {
        room ??= Room();
        var sim = new DuelSimulation(room, seed, lessons: lessons);
        sim.Ghosts[0] = DuelGhost.Warden(room.Warden, room.Hunter, health: FirstPart, fleesTo: Flight);
        return sim;
    }

    /// <summary>The room for a hunter who walks in: he is there but sleeps, or, once he is beaten, nobody.</summary>
    public static DuelSimulation Enter(string door, uint seed, bool beaten, DuelTeacher? lessons = null)
    {
        var room = Room() with { Hunter = Arrival(door)!.Value.At };
        if (beaten) return new DuelSimulation(room, seed, Array.Empty<DuelGhost>());
        // the same fight as without the way in, shadows and all
        var sim = Fight(seed, lessons, room);
        sim.Ghosts[0].Asleep = true;
        return sim;
    }

    /// <summary>Wakes him once the hunter is near. True in the step in which that happens.</summary>
    public static bool Wake(DuelSimulation sim)
    {
        if (sim.Ghosts.FirstOrDefault(g => g is { Alive: true, Asleep: true } && g.Mood != GhostMood.Flee) is not { } g || g.Position.Distance(sim.Hunter) > WakesAt) return false;
        (g.Asleep, g.Knows, g.KnowsAge) = (false, sim.Hunter, 0);
        return true;
    }

    public static DuelRoom Room()
    {
        var outer = new Polygon2d(new[] { new Vector2d(0, 0), new(18, 0), new(18, 13), new(StairEast, 13), new(StairEast, StairSouth), new(0, StairSouth) });
        var pillars = new[] { new Vector2d(6, 5), new Vector2d(12, 5) }.Select((c, i) => VigilLevelGeometry.CreateObstacle(i + 1, "Pfeiler", ObstacleKind.BrittlePillar,
            Enumerable.Range(0, 8).Select(k => c + Corner(k)).ToArray(), 2.1)).ToList();
        return new DuelRoom(outer, pillars, new Vector2d(9, 3.4), new Vector2d(9, 9.6));

        // square piers with their edges taken off
        static Vector2d Corner(int k)
        {
            double turn = (k / 2) * Math.PI / 2, c = Math.Cos(turn), s = Math.Sin(turn), x = 0.66, y = k % 2 == 0 ? -0.36 : 0.36;
            return new(x * c - y * s, x * s + y * c);
        }
    }
}
