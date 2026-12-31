namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// A move as keys over time, any number of channels. Between the keys the values run on a smooth curve (Catmull and Rom, held back at
/// the turning points), so that a hand given by angle, distance and height moves in arcs. Godot-free, for any figure.
/// </summary>
public sealed class Track
{
    private readonly (double At, double[] Values)[] keys;

    public Track(params (double At, double[] Values)[] keys) => this.keys = keys;

    public int Channels => keys[0].Values.Length;
    public double End => keys[^1].At;

    public void Sample(double t, double[] into)
    {
        int n = keys.Length, i = 0;
        while (i < n - 2 && t > keys[i + 1].At) i++;
        var (a, b) = (keys[i], keys[Math.Min(i + 1, n - 1)]);
        double long_ = Math.Max(1e-9, b.At - a.At), u = Math.Clamp((t - a.At) / long_, 0, 1);
        double u2 = u * u, u3 = u2 * u;
        for (int c = 0; c < into.Length; c++)
        {
            double m0 = Slope(i, c) * long_, m1 = Slope(Math.Min(i + 1, n - 1), c) * long_;
            into[c] = (2 * u3 - 3 * u2 + 1) * a.Values[c] + (u3 - 2 * u2 + u) * m0 + (-2 * u3 + 3 * u2) * b.Values[c] + (u3 - u2) * m1;
        }
    }

    // still at the first and last key and where the value turns, so that nothing swings past a key
    private double Slope(int i, int c)
    {
        if (i <= 0 || i >= keys.Length - 1) return 0;
        double before = (keys[i].Values[c] - keys[i - 1].Values[c]) / (keys[i].At - keys[i - 1].At);
        double after = (keys[i + 1].Values[c] - keys[i].Values[c]) / (keys[i + 1].At - keys[i].At);
        if (before * after <= 0) return 0;
        return 2 * before * after / (before + after);
    }
}
