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
    public static (Vector2d At, Vector2d Facing)? Arrival(string door) => door switch
    {
        "front" => (new Vector2d(2.0, 3), Vector2d.AxisX),
        "conservatory" => (new Vector2d(16.0, 2.5), -Vector2d.AxisX),
        "library" => (new Vector2d(16.0, 9.5), -Vector2d.AxisX),
        _ => null
    };

    /// <summary>The name of the open door the hunter is going through, or null.</summary>
    /// <param name="unbolted">The library's door has been opened from the other side.</param>
    public static string? Through(Vector2d hunter, bool unbolted = false) =>
        At(hunter) is { } name && (name != "library" || unbolted) ? name : null;

    /// <summary>The door the hunter stands at, open or bolted.</summary>
    public static string? At(Vector2d hunter)
    {
        foreach (var (name, at) in Doors.Take(3))
            if (Math.Abs(hunter.x - at.x) <= DuelSimulation.HunterRadius + 0.05 && Math.Abs(hunter.y - at.y) <= DoorWidth / 2 - 0.2) return name;
        return null;
    }

    /// <summary>
    /// The door that leads on once nobody is left in the hall: first the conservatory, whose arch stands open, and after the Küster's flight the way out.
    /// While the library is quiet and he waits, none.
    /// </summary>
    public static string? Next(bool fled, bool libraryQuiet) => fled ? "front" : libraryQuiet ? null : "conservatory";

    /// <summary>
    /// What the quiet camera turns towards: north to the stair and the clock. Beside a wall it looks along it, or it would stand behind it.
    /// Once there is a way on it turns halfway towards that door: the doors are in the side walls, where a look to the north never shows them.
    /// </summary>
    public static Vector2d Focus(Vector2d hunter, string? next = null)
    {
        if (next is "conservatory") return new Vector2d(34, 10);
        if (next is "front") return new Vector2d(-16, 10);
        double free = Math.Clamp((Math.Min(hunter.x, 18 - hunter.x) - 0.5) / 2.5, 0, 1);
        return new Vector2d(hunter.x + (9 - hunter.x) * free, 24);
    }

    /// <summary>The walls are straight. To the south the hall is open for the camera, but too far out it would see the walls' ends.</summary>
    /// <param name="next">The door to be found next, asked in every picture.</param>
    public static QuietView Quiet(Func<string?>? next = null) => new() { Focus = h => Focus(h, next?.Invoke()), Allowed = p => p.x is > 0.35 and < 18 - 0.35 && p.y is > -1.2 and < 13 - 0.35 };

    /// <summary>His health until he flees: with less, stepping back from every blow wins more than two fights in five. What the hunter has taken from him then stays for the next time.</summary>
    public const double FirstPart = 215;

    /// <summary>The foot of the stair in the room, then up: the landing, along the back wall, the gallery and out of sight.</summary>
    public static readonly IReadOnlyList<Vector2d> Flight = new Vector2d[] { new(1.6, 9.7), new(2.35, 13.75), new(3.2, 14.35), new(9.3, 14.35), new(14.6, 14.35), new(14.6, 15.4) };

    /// <summary>The first part of the Küster: at the end of it he runs up the stair.</summary>
    public static DuelSimulation Fight(uint seed, DuelTeacher? lessons = null, DuelRoom? room = null)
    {
        room ??= Room();
        var sim = new DuelSimulation(room, seed, lessons: lessons);
        sim.Ghosts[0] = DuelGhost.Warden(room.Warden, room.Hunter, health: FirstPart, fleesTo: Flight, sticks: true);
        return sim;
    }

    /// <summary>What the helper in the hall can take: more than those of the small rooms, because the hunter has learned since.</summary>
    public const double GuardHealth = 110;

    /// <summary>Share of the damage the helper does, see <see cref="DuelSimulation.Harm"/>.</summary>
    public const double FirstHarm = 0.9;

    /// <summary>The first visit: one of his helpers under the clock, alone. The new thing about him is the plate.</summary>
    public static DuelSimulation FirstFight(uint seed, DuelTeacher? lessons = null, DuelRoom? room = null)
    {
        room ??= Room();
        var guard = new DuelGhost
        {
            Id = 1, Kind = GhostKind.Warden, Helper = true, Radius = 0.60, MaxHp = GuardHealth, Hp = GuardHealth, Position = room.Warden, Heading = -Math.PI / 2,
            Armour = DuelGhost.WardenPlate(), Cooldown = 1.2, Knows = room.Hunter
        };
        return new DuelSimulation(room, seed, new[] { guard }, lessons) { Harm = FirstHarm };
    }

    /// <summary>The room for a hunter who walks in: who waits there sleeps, or, once beaten, nobody is there.</summary>
    public static DuelSimulation Enter(string door, uint seed, bool beaten, DuelTeacher? lessons = null, bool first = false)
    {
        var room = Room() with { Hunter = Arrival(door)!.Value.At };
        if (beaten) return new DuelSimulation(room, seed, Array.Empty<DuelGhost>());
        // the same fight as without the way in, shadows and all
        var sim = first ? FirstFight(seed, lessons, room) : Fight(seed, lessons, room);
        foreach (var g in sim.Ghosts) g.Asleep = true;
        return sim;
    }

    /// <summary>Wakes whoever sleeps here once the hunter is near one of them, or near the door the helper guards. True in the step in which that happens.</summary>
    public static bool Wake(DuelSimulation sim)
    {
        var sleepers = sim.Ghosts.Where(g => g is { Alive: true, Asleep: true } && g.Mood != GhostMood.Flee).ToList();
        // the helper guards the way to the conservatory: along the south wall one would slip past him
        bool past = sleepers.Any(g => g.Helper) && sim.Hunter.Distance(Doors[1].At) < 3;
        if (!past && !sleepers.Any(g => g.Position.Distance(sim.Hunter) <= WakesAt)) return false;
        foreach (var g in sleepers) (g.Asleep, g.Knows, g.KnowsAge) = (false, sim.Hunter, 0);
        return true;
    }

    public static DuelRoom Room()
    {
        var outer = new Polygon2d(new[] { new Vector2d(0, 0), new(18, 0), new(18, 13), new(StairEast, 13), new(StairEast, StairSouth), new(0, StairSouth) });
        var pillars = new[] { new Vector2d(6, 5), new Vector2d(12, 5) }.Select((c, i) => VigilLevelGeometry.CreateObstacle(i + 1, "Pfeiler", ObstacleKind.BrittlePillar,
            Enumerable.Range(0, 8).Select(k => c + Corner(k)).ToArray(), 2.1)).ToList();
        return new DuelRoom(outer, pillars, new Vector2d(9, 3.4), new Vector2d(9, 9.6)) { DarkWays = true };

        // square piers with their edges taken off
        static Vector2d Corner(int k)
        {
            double turn = (k / 2) * Math.PI / 2, c = Math.Cos(turn), s = Math.Sin(turn), x = 0.66, y = k % 2 == 0 ? -0.36 : 0.36;
            return new(x * c - y * s, x * s + y * c);
        }
    }
}
