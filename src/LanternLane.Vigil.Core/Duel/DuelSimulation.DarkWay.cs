using g3;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// How a lurker gets from one shadow to the next: not straight across the lit floor, but the way with the least light on it, over a gap between
/// two shadows where it is narrowest. Whoever moves the lantern moves its way.
/// </summary>
public sealed partial class DuelSimulation
{
    /// <summary>A metre through the light counts like so many through the dark.</summary>
    public const double LightCosts = 5;
    private const double Tile = 0.4;

    private object? tiledFor;
    private Vector2d corner;
    private int wide, deep;
    private bool[] free = Array.Empty<bool>(), shade = Array.Empty<bool>();
    private double[] costs = Array.Empty<double>();
    private int[] before = Array.Empty<int>();
    private readonly PriorityQueue<int, double> open = new();

    /// <summary>
    /// Looks for the darkest ways from this place to all others. False where that makes no sense: with the lantern closed or low nothing keeps it from
    /// walking straight.
    /// </summary>
    private bool LookForWays(Vector2d from, double radius)
    {
        if (IsLargeLevel || !Light.Open || Low > 0) return false;
        Tiles(radius);
        for (int i = 0; i < free.Length; i++)
        {
            shade[i] = free[i] && Light.IsDark(Middle(i));
            costs[i] = double.MaxValue;
        }
        int start = Nearest(from);
        if (start < 0) return false;
        open.Clear();
        costs[start] = 0;
        before[start] = start;
        open.Enqueue(start, 0);
        while (open.TryDequeue(out int at, out double cost))
        {
            if (cost > costs[at]) continue;
            int x = at % wide, y = at / wide;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy, n = ny * wide + nx;
                    if (dx == 0 && dy == 0 || nx < 0 || ny < 0 || nx >= wide || ny >= deep || !free[n]) continue;
                    // not between two stones that touch at a corner
                    if (dx != 0 && dy != 0 && (!free[y * wide + nx] || !free[ny * wide + x])) continue;
                    double more = cost + Tile * (dx != 0 && dy != 0 ? Math.Sqrt(2) : 1) * ((shade[at] ? 0.5 : 0.5 * LightCosts) + (shade[n] ? 0.5 : 0.5 * LightCosts));
                    if (more >= costs[n]) continue;
                    (costs[n], before[n]) = (more, at);
                    open.Enqueue(n, more);
                }
        }
        return true;
    }

    /// <summary>What the way there costs, see <see cref="LightCosts"/>.</summary>
    private double WayTo(Vector2d p) => Nearest(p) is >= 0 and var i && costs[i] < double.MaxValue ? costs[i] : 99;

    /// <summary>The next place on the darkest way to <paramref name="goal"/>, as far along it as can be walked straight, or null when that is the goal itself.</summary>
    private Vector2d? DarkStep(Vector2d from, Vector2d goal)
    {
        int end = Nearest(goal);
        if (end < 0 || costs[end] == double.MaxValue) return null;
        steps.Clear();
        for (int i = end; before[i] != i; i = before[i]) steps.Add(i);
        if (steps.Count < 3) return null;
        steps.Reverse();
        int far = 0;
        while (far < 3 && far + 1 < steps.Count && !Blocked(from, Middle(steps[far + 1]))) far++;
        return far == steps.Count - 1 ? null : Middle(steps[far]);
    }

    private readonly List<int> steps = new();

    private Vector2d Middle(int i) => corner + new Vector2d(i % wide + 0.5, i / wide + 0.5) * Tile;

    /// <summary>Where one can stand; worked out again when stone has changed.</summary>
    private void Tiles(double radius)
    {
        if (ReferenceEquals(tiledFor, Level.NavPathSolver)) return;
        tiledFor = Level.NavPathSolver;
        var b = Level.OuterBoundary.Bounds;
        (corner, wide, deep) = (b.Min, (int)Math.Ceiling(b.Width / Tile), (int)Math.Ceiling(b.Height / Tile));
        (free, shade, costs, before) = (new bool[wide * deep], new bool[wide * deep], new double[wide * deep], new int[wide * deep]);
        for (int i = 0; i < free.Length; i++) free[i] = Level.ResolveCircleCollision(Middle(i), radius).Distance(Middle(i)) < 1e-6;
    }

    private int Nearest(Vector2d p)
    {
        int best = -1, cx = (int)Math.Floor((p.x - corner.x) / Tile), cy = (int)Math.Floor((p.y - corner.y) / Tile);
        double least = double.MaxValue;
        for (int y = Math.Max(0, cy - 2); y <= Math.Min(deep - 1, cy + 2); y++)
            for (int x = Math.Max(0, cx - 2); x <= Math.Min(wide - 1, cx + 2); x++)
            {
                int i = y * wide + x;
                double d = Middle(i).DistanceSquared(p);
                if (free[i] && d < least) (least, best) = (d, i);
            }
        return best;
    }
}
