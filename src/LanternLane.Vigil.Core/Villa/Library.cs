using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Villa;

/// <summary>
/// The fourth room of the villa, the library (part 4 of docs/vigil/first-loop.md): 19.5 x 20 m. One comes in on a gallery along the east wall and
/// drops through its broken railing into the room, never back up. A guard waits there and, later in the fight, a lurker. Then the door
/// to the hall can be unbolted. Outline and obstacles are what the rules see; what stands on them is built by the display from the same numbers.
/// </summary>
public static class Library
{
    public const double Width = 19.5, Depth = 20.0;
    public const double DoorWidth = 2.2, DoorHeight = 3.0;
    /// <summary>The bolted door to the hall (west wall), the door from the terrace (east wall, up on the gallery), and two that stay shut.</summary>
    public const double HallDoorY = 4.0, TerraceDoorY = 3.5, KitchenDoorY = 14.5, BookcaseX = 13.0;

    public const double GalleryHeight = 1.5, GalleryWest = 16.0, GallerySouth = 1.0, GalleryNorth = 10.0;
    /// <summary>The wall under the gallery's railing: from here to <see cref="GalleryWest"/>. North of the gallery it goes round the corner.</summary>
    public const double WallWest = 15.65, WallNorth = 10.35;
    public const double GapSouth = 6.0, GapNorth = 8.0;

    /// <summary>The front of the shelves along the north wall, and of the chimney breast in the middle of it.</summary>
    public const double ShelvesNorth = 19.35, BreastSouth = 18.5, BreastWest = 8.0, BreastEast = 11.5;

    /// <summary>Two free shelves that divide the aisle along the west wall from the room, with a way through between them.</summary>
    public const double ShelfWest = 2.9, ShelfEast = 3.8;
    public static readonly IReadOnlyList<(double South, double North)> Shelves = new[] { (6.2, 10.9), (12.8, 17.0) };

    public const double PillarRadius = 0.62;
    public static readonly IReadOnlyList<Vector2d> Pillars = new Vector2d[] { new(5.5, 11.6), new(14.0, 11.6) };

    /// <summary>What stands before the hearth: the desk, the armchair and the foot of the winding stair, which leads to the upper gallery and is barred.</summary>
    public static readonly AxisAlignedBox2d Desk = new(6.7, 15.9, 8.6, 16.8);
    public static readonly Vector2d Armchair = new(11.7, 16.5), WindingStair = new(5.3, 18.1);
    public const double ArmchairRadius = 0.55, WindingRadius = 1.0;

    /// <summary>Where the wax trail ends: at the bookcase that is a door, and is not opened yet.</summary>
    public static readonly Vector2d TrailEnd = new(BookcaseX, ShelvesNorth);

    public static readonly Vector2d GuardAt = new(8.6, 10.2);
    /// <summary>The next try after a defeat begins below the gap, where the hunter had landed.</summary>
    public static readonly Vector2d Landing = new(14.0, 7.0);

    /// <summary>With less, whoever always dodges to the same side wins more than two fights in five.</summary>
    public const double GuardHealth = 190;

    /// <summary>Where the hunter stands after coming through a door, and which way they look; null for a door nobody comes through.</summary>
    public static (Vector2d At, Vector2d Facing)? Arrival(string door) => door switch
    {
        "terrace" => (new Vector2d(18.0, TerraceDoorY), -Vector2d.AxisX),
        "library" => (new Vector2d(1.9, HallDoorY), Vector2d.AxisX),
        _ => null
    };

    /// <summary>
    /// The door the hunter is going through. The one to the hall opens once nobody is left; the one to the terrace has fallen shut behind them.
    /// </summary>
    public static string? Through(DuelSimulation sim) =>
        sim.Ghosts.All(g => !g.Alive) && sim.State != HunterState.Drop && At(sim.Hunter) == "library" ? "library" : null;

    /// <summary>The name of the door the hunter stands at, open or not.</summary>
    public static string? At(Vector2d p)
    {
        const double reach = DuelSimulation.HunterRadius + 0.08;
        bool In(double along, double middle) => Math.Abs(along - middle) <= DoorWidth / 2 - 0.2;
        if (p.x <= reach && In(p.y, HallDoorY)) return "library";
        if (p.x <= reach && In(p.y, KitchenDoorY)) return "kitchen";
        if (p.x >= Width - reach && In(p.y, TerraceDoorY)) return "terrace";
        return Math.Abs(p.x - BookcaseX) <= 1.0 && p.y >= ShelvesNorth - 1.0 ? "bookcase" : null;
    }

    /// <summary>The gallery as a raised floor. No stair leads to it, so its "stairs" are a hair wide and lie outside the room.</summary>
    public static Loft Gallery()
    {
        const double none = 0.01;
        return new Loft(new Vector2d(Width, GallerySouth - none), Vector2d.AxisY, Width - GalleryWest, none, GalleryNorth - GallerySouth, GalleryHeight);
    }

    public static bool OnGallery(Vector2d p) => p.x >= GalleryWest && p.y <= GalleryNorth;

    public static DuelRoom Room(Vector2d? start = null)
    {
        var outer = new Polygon2d(new Vector2d[]
        {
            new(0, GallerySouth), new(Width, GallerySouth), new(Width, GalleryNorth), new(WallWest, GalleryNorth), new(WallWest, WallNorth), new(Width, WallNorth),
            new(Width, ShelvesNorth), new(BreastEast, ShelvesNorth), new(BreastEast, BreastSouth), new(BreastWest, BreastSouth), new(BreastWest, ShelvesNorth), new(0, ShelvesNorth)
        });
        int id = 1;
        var stones = Pillars.Select(c => Stone("Pfeiler", ObstacleKind.BrittlePillar, Round(c, PillarRadius), 2.1)).ToList();
        stones.Add(Stone("Brüstung", ObstacleKind.SolidWall, Box(WallWest, GallerySouth, GalleryWest, GalleryNorth), 2.8));
        foreach (var (south, north) in Shelves) stones.Add(Stone("Regal", ObstacleKind.SolidWall, Box(ShelfWest, south, ShelfEast, north), 2.6));
        stones.Add(Stone("Schreibtisch", ObstacleKind.SolidWall, Box(Desk.Min.x, Desk.Min.y, Desk.Max.x, Desk.Max.y), 0.9));
        stones.Add(Stone("Sessel", ObstacleKind.SolidWall, Round(Armchair, ArmchairRadius), 1.2));
        stones.Add(Stone("Wendeltreppe", ObstacleKind.SolidWall, Round(WindingStair, WindingRadius), 4.2));
        return new DuelRoom(outer, stones, start ?? Landing, GuardAt, Loft: Gallery())
        {
            DarkWays = true,
            Ledge = new Ledge(new Segment2d(new Vector2d(GalleryWest, GapSouth), new Vector2d(GalleryWest, GapNorth)), -Vector2d.AxisX, 1.6, GalleryHeight)
        };

        LevelObstacle Stone(string name, ObstacleKind kind, Vector2d[] ring, double high) => VigilLevelGeometry.CreateObstacle(id++, name, kind, ring, high);
        static Vector2d[] Box(double x0, double y0, double x1, double y1) => new Vector2d[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) };
        static Vector2d[] Round(Vector2d c, double r) =>
            Enumerable.Range(0, 8).Select(k => c + new Vector2d(Math.Cos(Math.PI / 8 + k * Math.PI / 4), Math.Sin(Math.PI / 8 + k * Math.PI / 4)) * r).ToArray();
    }

    /// <summary>Share of the damage they do here, see <see cref="DuelSimulation.Harm"/>.</summary>
    public const double Harm = 0.52;

    /// <summary>The fight from the first moment on the floor.</summary>
    public static DuelSimulation Fight(uint seed, DuelTeacher? lessons = null, DuelRoom? room = null)
    {
        room ??= Room();
        var guard = new DuelGhost
        {
            Id = 1, Kind = GhostKind.Warden, Helper = true, Radius = 0.60, MaxHp = GuardHealth, Hp = GuardHealth, Position = GuardAt, Heading = 0,
            Armour = DuelGhost.WardenPlate(), Cooldown = 1.2, Knows = room.Hunter
        };
        return new DuelSimulation(room, seed, new[] { guard }, lessons) { LurkerFollows = true, Harm = Harm };
    }

    /// <summary>The room for a hunter who comes through a door.</summary>
    /// <param name="beaten">Nobody is there any more.</param>
    /// <param name="again">The hunter had lost: the next try begins on the floor.</param>
    public static DuelSimulation Enter(string door, uint seed, bool beaten, bool again = false, DuelTeacher? lessons = null)
    {
        if (again && !beaten) return Fight(seed, lessons);
        var room = Room(Arrival(door)!.Value.At);
        if (beaten) return new DuelSimulation(room, seed, Array.Empty<DuelGhost>());
        var sim = Fight(seed, lessons, room);
        foreach (var g in sim.Ghosts) g.Asleep = true;
        return sim;
    }

    /// <summary>Wakes the guard once the hunter stands on the floor of the room. True in that step.</summary>
    public static bool Wake(DuelSimulation sim)
    {
        if (OnGallery(sim.Hunter) || sim.State == HunterState.Drop || !sim.Ghosts.Any(g => g is { Alive: true, Asleep: true })) return false;
        foreach (var g in sim.Ghosts) (g.Asleep, g.Knows, g.KnowsAge) = (false, sim.Hunter, 0);
        return true;
    }

    /// <summary>
    /// The quiet camera looks north to the hearth, as the fight camera does. It keeps to its own side of the gallery's wall and out of shelves and pillars;
    /// to the south the room is open.
    /// </summary>
    /// <param name="quiet">Nobody is left: on the floor it turns to the door in the west, which a look to the north shows only right beside it.</param>
    public static QuietView Quiet(Func<bool>? quiet = null)
    {
        var things = Room().Pillars.Select(o => o.Polygon.Outer.Bounds).Select(b => { b.Expand(0.35); return b; }).ToList();
        return new QuietView
        {
            Focus = h => !OnGallery(h) && quiet?.Invoke() == true ? new Vector2d(-16, 9.5) : new Vector2d(OnGallery(h) ? h.x - 3 : h.x + (9.75 - h.x) * 0.25, Depth + 14),
            Allowed = p => p.x is > 0.3 and < Width - 0.3 && p.y is > -3.5 and < ShelvesNorth - 0.3 && !things.Any(b => b.Contains(p))
        };
    }
}
