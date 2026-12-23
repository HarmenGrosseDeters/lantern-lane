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
