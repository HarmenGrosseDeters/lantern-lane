using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Villa;

/// <summary>
/// The third room of the villa, the conservatory (part 3 of docs/vigil/first-loop.md): 12 x 21 m, long from south to north.
/// Clear fighting floor x 1..11, y 1..13; three slender iron cover columns; a raised terrace 1.5 m high in the north-east
/// (x 8..12, y 16.5..21) reached by a single north-climbing stair (x 8.5..11.5, y 13.7..16.5) behind a solid dividing wall at x = 8.
/// A lurker hunts from the column shadows, then two moths come for the lantern; storm lightning flashes through the glass roof and shows them for a moment.
/// </summary>
public static partial class Conservatory
{
    public const double Width = 12.0, Depth = 21.0;
    public const double DoorWidth = 2.2, DoorHeight = 3.0;
    public const double ConservatoryDoorY = 19.5, TerraceDoorY = 19.0;

    public const double TerraceHeight = 1.5;
    public const double TerraceMinX = 8.0, TerraceMinY = 16.5;
    public const double StairMinX = 8.5, StairMaxX = 11.5, StairFootY = 13.7;
    public const double WallWestX = 7.65, WallEastX = 8.0;

    public const double ColumnRadius = 0.52;

    /// <summary>Where the hunter steps in from the entrance hall through the west door.</summary>
    public static readonly Vector2d Arrival = new(1.6, 19.2);

    /// <summary>Where the conservatory fight begins once the hunter walks into the glasshouse nave.</summary>
    public static readonly Vector2d FightStart = new(6.0, 7.2);

    /// <summary>The folding mirror at the south end (pickup item; its later mirror effect comes in a later step).</summary>
    public static readonly Vector2d MirrorAt = new(6.0, 1.35);
    public const double MirrorPickupRadius = 1.25;

    /// <summary>Three slender iron columns that carry the glass vault and cast cover shadows across the fighting floor.</summary>
    public static readonly IReadOnlyList<Vector2d> Columns = new Vector2d[]
    {
        new(3.4, 4.8),
        new(8.6, 7.4),
        new(3.4, 10.2)
    };

    /// <summary>Where the lurker and the first moth wait, in the lower conservatory shadows.</summary>
    public static readonly IReadOnlyList<Vector2d> LurkerStarts = new Vector2d[]
    {
        new(2.0, 4.4),
        new(10.0, 8.0)
    };

    /// <summary>Where the second moth hangs, at the south end by the mirror.</summary>
    public static readonly Vector2d MothStart = new(6.0, 1.6);

    /// <summary>The raised north-east terrace and its north-climbing stair.</summary>
    public static Loft CreateLoft() =>
        new(new Vector2d(Width, StairFootY), new Vector2d(0, 1), Width - TerraceMinX, TerraceMinY - StairFootY, Depth - TerraceMinY, TerraceHeight);

    /// <summary>
    /// The counter-clockwise room outline. The solid dividing wall at x = 8 (from y = 13.7 to the north wall) and the stair cheeks
    /// are notches in the outer polygon so that walking, blows, blades and lantern rays never cross between the two floors.
    /// </summary>
    public static Polygon2d OuterBoundary() => new(new Vector2d[]
    {
        new(0, 0),
        new(Width, 0),
        new(Width, StairFootY),
        new(StairMaxX, StairFootY),
        new(StairMaxX, TerraceMinY),
        new(Width, TerraceMinY),
        new(Width, Depth),
        new(WallEastX, Depth),
        new(WallEastX, TerraceMinY),
        new(StairMinX, TerraceMinY),
        new(StairMinX, StairFootY),
        new(WallWestX, StairFootY),
        new(WallWestX, Depth),
        new(0, Depth)
    });

    /// <summary>Builds the three slender octagonal iron cover columns.</summary>
    public static IReadOnlyList<LevelObstacle> BuildColumns() =>
        Columns.Select((c, i) => VigilLevelGeometry.CreateObstacle(
            1 + i,
            "Eisensäule",
            ObstacleKind.SolidPillar,
            Enumerable.Range(0, 8).Select(k =>
            {
                double a = Math.PI / 8 + k * Math.PI / 4;
                return c + new Vector2d(Math.Cos(a), Math.Sin(a)) * ColumnRadius;
            }).ToArray(),
            extrudeHeight: 4.5)).ToList();

    /// <summary>The room geometry and raised terrace for <see cref="DuelSimulation"/>.</summary>
    public static DuelRoom Room(Vector2d? start = null) =>
        new(OuterBoundary(), BuildColumns(), start ?? FightStart, LurkerStarts[0], Door: null, Loft: CreateLoft()) { DarkWays = true };

    /// <summary>Share of the damage they do here, see <see cref="DuelSimulation.Harm"/>.</summary>
    public const double Harm = 0.55;

    /// <summary>Starts the conservatory fight through the shared <see cref="DuelSimulation"/>: a lurker, and when it is gone two moths.</summary>
    public static DuelSimulation Enter(uint seed = 1, Vector2d? start = null, DuelHooks? hooks = null, DuelTeacher? lessons = null)
    {
        var room = Room(start);
        var first = Lurker(LurkerStarts[0], room.Hunter, id: 1, cooldown: 0.9);
        // they come one after the other, and what the moths want is new again
        var ghosts = new[] { first, DuelGhost.Moth(LurkerStarts[1], room.Hunter, 2, first), DuelGhost.Moth(MothStart, room.Hunter, 3, first) };
        var activeHooks = (hooks ?? new DuelHooks()) with { PackLurkers = true };
        return new DuelSimulation(room, seed, ghosts, lessons, activeHooks) { Harm = Harm };
    }

    private static DuelGhost Lurker(Vector2d at, Vector2d knows, int id, double cooldown) => new()
    {
        Id = id,
        Kind = GhostKind.Lurker,
        Radius = 0.42,
        MaxHp = 95,
        Hp = 95,
        Position = at,
        Heading = 0,
        Cooldown = cooldown,
        Knows = knows,
        InDark = true,
        Pace = 1.04
    };

    /// <summary>
    /// The name of the exit the hunter has stepped into, or null. Doors only report their name so the room works on its own.
    /// </summary>
    public static string? Door(Vector2d p, Loft? loft = null)
    {
        const double reach = DuelSimulation.HunterRadius + 0.28;
        double half = DoorWidth / 2 - 0.15;
        if (p.x <= reach && Math.Abs(p.y - ConservatoryDoorY) <= half)
            return "conservatory";
        var l = loft ?? CreateLoft();
        if (p.x >= Width - reach && Math.Abs(p.y - TerraceDoorY) <= half && l.Floor.Contains(p))
            return "terrace";
        return null;
    }

    /// <summary>True while the folding mirror is still on the floor and the hunter stands close enough to take it.</summary>
    public static bool CanPickMirror(Vector2d p, bool picked) =>
        !picked && p.Distance(MirrorAt) <= MirrorPickupRadius;

    // ---- deterministic storm lightning ----

    /// <summary>Seconds between storm flashes.</summary>
    public const double LightningPeriod = 7.6;
    /// <summary>Time into the first cycle when the first bolt hits.</summary>
    public const double LightningOffset = 2.8;
    /// <summary>Delay between the bright flash and its thunder clap, in seconds.</summary>
    public const double ThunderDelay = 0.42;

    /// <summary>
    /// Double-peaked storm lightning intensity in [0, 1] at simulation time <paramref name="time"/>.
    /// Illuminates the glasshouse and briefly shows lurkers in silhouette without altering the lantern light field.
    /// </summary>
    public static double LightningStrength(double time)
    {
        if (!double.IsFinite(time) || time < LightningOffset) return 0;
        double local = (time - LightningOffset) % LightningPeriod;
        if (local < 0 || local > 0.65) return 0;
        if (local < 0.05) return local / 0.05;
        if (local < 0.14) return 1.0 - 0.72 * (local - 0.05) / 0.09;
        if (local < 0.21) return 0.28 + 0.62 * (local - 0.14) / 0.07;
        if (local < 0.30) return 0.90;
        return 0.90 * Math.Exp(-(local - 0.30) * 9.5);
    }

    /// <summary>True during the brief flash window when lurkers stand out clearly across the room.</summary>
    public static bool LightningReveals(double time) => LightningStrength(time) >= 0.25;

    /// <summary>True on the exact step transition that fires a fresh thunder clap after a bolt.</summary>
    public static bool ThunderTriggered(double prevTime, double time)
    {
        if (!double.IsFinite(prevTime) || !double.IsFinite(time) || time <= prevTime) return false;
        double start = LightningOffset + ThunderDelay;
        if (time < start) return false;
        int prevCycle = prevTime < start ? -1 : (int)Math.Floor((prevTime - start) / LightningPeriod);
        int currCycle = (int)Math.Floor((time - start) / LightningPeriod);
        return currCycle > prevCycle;
    }
}
