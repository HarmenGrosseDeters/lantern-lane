using g3;

namespace LanternLane.Vigil.Core.Clash;

/// <summary>One movement: poses with their times. Between them every part goes on a smooth curve that never goes further than the poses say.</summary>
public sealed class Clip
{
    private readonly double[] times;
    private readonly double[][] poses, slopes;
    private readonly (double From, double To, double Metres)[] moves;

    public string Name { get; }
    public double Length => times[^1];
    /// <summary>When the blade can hurt.</summary>
    public (double From, double To) Active { get; init; } = (99, 99);
    /// <summary>From here on the next movement may begin.</summary>
    public double Free { get; init; } = 99;
    /// <summary>Begins again at its end.</summary>
    public bool Round { get; init; }
    /// <summary>How quickly the figure finds into this movement from the one before, in seconds.</summary>
    public double Blend { get; init; } = 0.09;

    public Clip(string name, IReadOnlyList<Moment> keys, params (double From, double To, double Metres)[] moves)
    {
        Name = name;
        this.moves = moves;
        times = keys.Select(k => k.When).ToArray();
        poses = new double[keys.Count][];
        for (int i = 0; i < keys.Count; i++) poses[i] = keys[i].Over(i == 0 ? Moment.Rest : poses[i - 1]);
        slopes = Enumerable.Range(0, keys.Count).Select(_ => new double[Pose.Parts]).ToArray();
        for (int p = 0; p < Pose.Parts; p++)
            for (int i = 1; i < keys.Count - 1; i++)
            {
                // Fritsch and Carlson: no turn anywhere but in a pose
                double h0 = times[i] - times[i - 1], h1 = times[i + 1] - times[i];
                double d0 = (poses[i][p] - poses[i - 1][p]) / h0, d1 = (poses[i + 1][p] - poses[i][p]) / h1;
                if (d0 * d1 <= 0) continue;
                double w1 = 2 * h1 + h0, w2 = h1 + 2 * h0;
                slopes[i][p] = (w1 + w2) / (w1 / d0 + w2 / d1);
            }
    }

    public double[] At(double t)
    {
        t = Round ? t % Length : Math.Clamp(t, 0, Length);
        int i = 0;
        while (i < times.Length - 2 && t > times[i + 1]) i++;
        double h = times[i + 1] - times[i], u = (t - times[i]) / h, u2 = u * u, u3 = u2 * u;
        double a = 2 * u3 - 3 * u2 + 1, b = (u3 - 2 * u2 + u) * h, c = 3 * u2 - 2 * u3, d = (u3 - u2) * h;
        var q = new double[Pose.Parts];
        for (int p = 0; p < q.Length; p++) q[p] = a * poses[i][p] + b * slopes[i][p] + c * poses[i + 1][p] + d * slopes[i + 1][p];
        return q;
    }

    /// <summary>How far the figure has gone by itself since the beginning.</summary>
    public double Gone(double t)
    {
        double sum = 0;
        foreach (var (from, to, metres) in moves)
        {
            double k = Math.Clamp((t - from) / (to - from), 0, 1);
            sum += metres * (1 - (1 - k) * (1 - k));    // quick at first, then it slows down
        }
        return sum;
    }
}

/// <summary>One pose of a movement. What is not said stays as it was in the pose before.</summary>
public sealed record Moment(double When)
{
    public (double X, double Y)? Hip, Hand, Off, Feet, Lift;
    public double? Lean, Bend, Nod, Twist, Blade, Long, Edge, Own;

    public static readonly double[] Rest = new Moment(0)
    {
        Hip = (0, 0.84), Lean = 0, Bend = 0, Nod = 0, Twist = 0, Hand = (0, 1), Blade = 0.8, Long = 1, Edge = 1, Off = (0.4, 1), Feet = (-0.2, 0.2), Lift = (0, 0), Own = 0
    }.Over(new double[Pose.Parts]);

    public double[] Over(double[] before)
    {
        var p = (double[])before.Clone();
        void One(Part part, double? v) { if (v is { } x) p[(int)part] = x; }
        void Two(Part a, Part b, (double X, double Y)? v) { if (v is { } x) (p[(int)a], p[(int)b]) = x; }
        Two(Part.HipX, Part.HipY, Hip);
        Two(Part.HandX, Part.HandY, Hand);
        Two(Part.OffX, Part.OffY, Off);
        Two(Part.NearX, Part.FarX, Feet);
        Two(Part.NearY, Part.FarY, Lift);
        One(Part.Lean, Lean); One(Part.Bend, Bend); One(Part.Nod, Nod); One(Part.Twist, Twist);
        One(Part.Blade, Blade); One(Part.Long, Long); One(Part.Edge, Edge); One(Part.Own, Own);
        return p;
    }
}
