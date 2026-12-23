using g3;

namespace LanternLane.Vigil.Core.Geometry;

/// <summary>The first six houses. A house is one or more blocks, in metres around its own middle, the front to the south.</summary>
public static class HousePlans
{
    private static Vector2d[] Ring(params double[] c) => Enumerable.Range(0, c.Length / 2).Select(i => new Vector2d(c[2 * i], c[2 * i + 1])).ToArray();

    public static IReadOnlyList<(string Name, HouseBlock[] Blocks)> All { get; } = new (string, HouseBlock[])[]
    {
        ("cottage", new[] { new HouseBlock(Ring(-4, -2.5, 4, -2.5, 4, 2.5, -4, 2.5)) { Gables = new[] { 1, 3 }, Door = 0, Chimney = true } }),
        ("farmhouse", new[] { new HouseBlock(Ring(-5, -3.5, 5, -3.5, 5, 4.5, 0.5, 4.5, 0.5, 1, -5, 1)) { Gables = new[] { 2, 5 }, Door = 0, Chimney = true } }),
        ("hall", new[] { new HouseBlock(Ring(-2.5, -4.5, 2.5, -4.5, 2.5, 0, 6, 0, 6, 4.5, -6, 4.5, -6, 0, -2.5, 0)) { Gables = new[] { 0, 3, 5 }, Door = 0, WallHeight = 3.6, Slope = 1.2 } }),
        ("manor", new[] { new HouseBlock(Ring(-7, -4, -3.2, -4, -3.2, 0.5, 3.2, 0.5, 3.2, -4, 7, -4, 7, 4.5, -7, 4.5)) { Gables = new[] { 0, 4 }, Door = 2, Chimney = true, WallHeight = 4.0 } }),
        ("cloister", new[] { new HouseBlock(Ring(-6, -5, 6, -5, 6, 5, -6, 5)) { Holes = new[] { Ring(-2.5, -1.8, -2.5, 1.8, 2.5, 1.8, 2.5, -1.8) }, Door = 0, Slope = 0.9 } }),
        ("chapel", new[]
        {
            new HouseBlock(Chapel()) { Gables = new[] { Chapel().Length - 1 }, Door = Chapel().Length - 1, WallHeight = 3.8, Slope = 1.35 },
            new HouseBlock(Ring(-7.6, -1.4, -4.8, -1.4, -4.8, 1.4, -7.6, 1.4)) { WallHeight = 6.4, Slope = 2.6, Overhang = 0.25, Door = 3 }
        })
    };

    /// <summary>A nave from west to east with a round end in the east.</summary>
    private static Vector2d[] Chapel()
    {
        var p = new List<Vector2d> { new(-4.8, -2.8), new(3, -2.8) };
        for (int i = 1; i < 6; i++)
        {
            double a = -Math.PI / 2 + Math.PI * i / 6;
            p.Add(new Vector2d(3 + 2.8 * Math.Cos(a), 2.8 * Math.Sin(a)));
        }
        p.Add(new Vector2d(3, 2.8));
        p.Add(new Vector2d(-4.8, 2.8));
        return p.ToArray();
    }
}
