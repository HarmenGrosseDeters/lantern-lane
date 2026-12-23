using g3;
using g3.Clipper2;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>Cuts a plate or a pillar exactly along a stroke.</summary>
public static class Blade
{
    public const double Kerf = 0.045;

    /// <summary>
    /// The largest part stays, the others fall. A stroke that does not go all the way through leaves a slit; a later stroke that meets
    /// the slit then sets the piece between them free.
    /// </summary>
    public static (GeneralPolygon2d? Stays, List<GeneralPolygon2d> Falls, bool Touched) Cut(GeneralPolygon2d body, Vector2d a, Vector2d b, double smallest)
    {
        var none = (body, new List<GeneralPolygon2d>(), false);
        if ((b - a).Length < 1e-6) return none;
        var side = (b - a).Normalized.Perp * (Kerf * 0.5);
        var slit = new Polygon2d(new[] { a + side, a - side, b - side, b + side });
        if (slit.SignedArea < 0) slit.Reverse();
        var r = Clipper2Polygons.Difference(new[] { body }, new[] { new GeneralPolygon2d(slit) });
        if (!r.Ok || body.Area - r.Polygons.Sum(p => p.Area) < 1e-4) return none;
        var parts = r.Polygons.Where(p => p.Area > 0.004).OrderByDescending(p => p.Area).ToList();
        if (parts.Count == 0) return (null, new List<GeneralPolygon2d>(), true);
        if (parts[0].Area < smallest) return (null, parts, true);
        return (parts[0], parts.Skip(1).ToList(), true);
    }
}
