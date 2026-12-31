using g3;

namespace LanternLane.Vigil.Core;

/// <summary>
/// The big things of a room as a few upright boxes (x east, y north, z up), for asking many times a second whether something is in the
/// way. The stone itself has far too many triangles for that.
/// </summary>
public sealed class Boxes(IReadOnlyList<(Vector3d Min, Vector3d Max)> boxes)
{
    public bool Blocked(Vector3d from, Vector3d to) => First(from, to) <= 1;

    /// <summary>How far along the way from <paramref name="from"/> to <paramref name="to"/> (0 to 1) the first box begins; more than 1: none.</summary>
    public double First(Vector3d from, Vector3d to)
    {
        double first = 2;
        var way = to - from;
        foreach (var (min, max) in boxes)
        {
            double enter = 0, leave = 1;
            for (int axis = 0; axis < 3 && enter <= leave; axis++)
            {
                double a = from[axis], d = way[axis];
                if (Math.Abs(d) < 1e-12)
                {
                    if (a < min[axis] || a > max[axis]) enter = 2;
                    continue;
                }
                double t0 = (min[axis] - a) / d, t1 = (max[axis] - a) / d;
                enter = Math.Max(enter, Math.Min(t0, t1));
                leave = Math.Min(leave, Math.Max(t0, t1));
            }
            if (enter <= leave) first = Math.Min(first, enter);
        }
        return first;
    }
}
