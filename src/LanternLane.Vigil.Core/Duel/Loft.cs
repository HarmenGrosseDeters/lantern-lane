using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// A raised floor with stairs. In the plan of a room it lies beside the ground, never above it, and stone as high as a lantern
/// (<see cref="Parapet"/>) divides the two except at the stairs. So walking, blows and sight stay flat, and only the light has to know
/// about the height: at the stairs it passes from one floor to the other or stops at the upper step.
/// </summary>
public sealed class Loft
{
    /// <summary>The lantern above the feet of the hunter, and the wall that no lantern looks over.</summary>
    public const double Lantern = 0.95, Parapet = 1.3;

    public Polygon2d Floor { get; }
    public Polygon2d Stairs { get; }
    public double High { get; }
    /// <summary>The upper step, with the floor on its left.</summary>
    public Segment2d Lip { get; }
    /// <summary>How far the stairs reach, and the way up.</summary>
    public double Run { get; }
    public Vector2d Up { get; }

    /// <param name="corner">The right end of the lowest step for someone who walks up.</param>
    /// <param name="up">The way the stairs climb.</param>
    public Loft(Vector2d corner, Vector2d up, double width, double run, double depth, double high)
    {
        Up = up.Normalized;
        Run = run;
        High = high;
        var left = new Vector2d(-Up.y, Up.x) * width;
        Vector2d top = corner + Up * run, back = top + Up * depth;
        Stairs = new Polygon2d(new[] { corner, top, top + left, corner + left });
        Floor = new Polygon2d(new[] { top, back, back + left, top + left });
        if (Stairs.SignedArea < 0) { Stairs.Reverse(); Floor.Reverse(); }
        Lip = new Segment2d(top, top + left);
    }

    /// <summary>How high the ground is at a place.</summary>
    public double Height(Vector2d p)
    {
        if (Floor.Contains(p)) return High;
        if (!Stairs.Contains(p)) return 0;
        return High * Math.Clamp(1 + (p - Lip.P0).Dot(Up) / Run, 0, 1);
    }

    /// <summary>
    /// The ground that this lantern leaves dark because of the height alone. From below the floor of the loft lies above the light. From above the
    /// upper step throws a shadow down the stairs, unless the lantern stands so close to it that it looks down along them.
    /// </summary>
    public GeneralPolygon2d? Dark(Vector2d hunter, Vector2d eye)
    {
        double lamp = Height(hunter) + Lantern;
        if (lamp <= High) return new GeneralPolygon2d(Floor);
        double back = (eye - Lip.P0).Dot(Up);
        if (back <= Run * (lamp - High) / High) return null;
        double far = lamp / (lamp - High);
        Vector2d a = eye + (Lip.P0 - eye) * far, b = eye + (Lip.P1 - eye) * far;
        var shade = new Polygon2d(new[] { Lip.P0, a, b, Lip.P1 });
        if (shade.SignedArea < 0) shade.Reverse();
        return new GeneralPolygon2d(shade);
    }
}
