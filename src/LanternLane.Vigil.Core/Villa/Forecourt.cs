using g3;

namespace LanternLane.Vigil.Core.Villa;

/// <summary>
/// The first room of the villa, the forecourt: 15.5 x 16 m, (0, 0) in the south-west corner, x east, y north. A covered well, a night
/// light, the front door up two flat steps in the east wall and the archway in the west wall, which stays shut behind the hunter.
/// There is no fight here; the rules are where one may walk and where the door is.
/// </summary>
public static class Forecourt
{
    public const double Width = 15.5, Depth = 16, BodyRadius = 0.48, WalkSpeed = 3.6;
    public const double WellRadius = 1.2, NightLightRadius = 0.3, DoorWidth = 2.2;
    public static readonly Vector2d Well = new(9, 8), NightLight = new(12, 4), Arrival = new(3.6, 5);
    public const double ArchY = 5, FrontY = 15, BarrelRadius = 0.28;
    public static readonly IReadOnlyList<Vector2d> Barrels = new Vector2d[] { new(5.0, 15.8), new(5.7, 15.85), new(0.25, 13.2) };
    /// <summary>The cart along the north wall as round places one cannot stand in: the shafts, then the box with its wheel.</summary>
    public static readonly IReadOnlyList<(Vector2d At, double Radius)> Cart = new (Vector2d, double)[]
    {
        (new(7.3, 15.8), 0.2), (new(8.1, 15.72), 0.35), (new(8.65, 15.72), 0.45), (new(9.2, 15.72), 0.35)
    };

    /// <summary>The nearest place to <paramref name="wished"/> where the hunter can stand.</summary>
    public static Vector2d Resolve(Vector2d wished)
    {
        var p = wished;
        // twice: pushed off one thing one may stand in another or in a wall
        for (int i = 0; i < 2; i++)
        {
            p = new Vector2d(Math.Clamp(p.x, BodyRadius, Width - BodyRadius), Math.Clamp(p.y, BodyRadius, Depth - BodyRadius));
            p = Outside(p, Well, WellRadius);
            p = Outside(p, NightLight, NightLightRadius);
            foreach (var barrel in Barrels) p = Outside(p, barrel, BarrelRadius);
            foreach (var (at, radius) in Cart) p = Outside(p, at, radius);
        }
        return p;
    }

    private static Vector2d Outside(Vector2d p, Vector2d middle, double radius)
    {
        double keep = radius + BodyRadius, far = p.Distance(middle);
        if (far >= keep) return p;
        return far < 1e-9 ? middle + new Vector2d(-keep, 0) : middle + (p - middle) * (keep / far);
    }

    /// <summary>One step of walking in the direction <paramref name="wish"/> (any length; zero stands still).</summary>
    public static Vector2d Walk(Vector2d from, Vector2d wish, double seconds) =>
        wish.Length < 1e-6 ? from : Resolve(from + wish.Normalized * (WalkSpeed * seconds));

    /// <summary>
    /// Where the hunter stands after coming through a door, and which way they face: two steps inside the front door, looking away from
    /// it; under the archway's side of the yard for no name or an unknown one.
    /// </summary>
    public static (Vector2d At, Vector2d Facing) Entry(string? door) =>
        door == "front" ? (new Vector2d(Width - 2.6, FrontY), new Vector2d(-1, 0)) : (Arrival, Vector2d.AxisX);

    /// <summary>
    /// What the quiet camera turns towards. From the archway: west of the well past it into the yard, further east the front door. For one
    /// who came out of the front door it looks into the yard, so that forward leads away from the door and not straight back through it.
    /// </summary>
    public static Vector2d Focus(Vector2d p, string? cameBy)
    {
        if (cameBy == "front") return new Vector2d(-6, 8);
        double t = Math.Clamp((p.x - 5) / 5, 0, 1);
        t = t * t * (3 - 2 * t);
        return new Vector2d(14, 11) * (1 - t) + new Vector2d(21, FrontY) * t;
    }

    /// <summary>The name of the door the hunter is going through, or null. A door only gives its name; where it leads is not the room's business.</summary>
    public static string? Door(Vector2d p) =>
        p.x >= Width - BodyRadius - 0.05 && Math.Abs(p.y - FrontY) <= DoorWidth / 2 - 0.2 ? "front" : null;
}
