using g3;

namespace LanternLane.Vigil.Core.Clash;

/// <summary>What a pose is made of. Lengths are metres, y runs up, the figure looks to the right and stands with its middle on (0, 0).</summary>
public enum Part
{
    HipX, HipY,
    /// <summary>How far the hips, the chest on top of them and the head turn forward.</summary>
    Lean, Bend, Nod,
    /// <summary>The shoulders: -1 the near one is drawn back, 1 it is in front.</summary>
    Twist,
    HandX, HandY,
    /// <summary>The direction of the blade: 0 forward, a quarter turn up.</summary>
    Blade,
    /// <summary>How much of the blade one sees: 1 all of it, 0 it points at the viewer, below 0 it points the other way.</summary>
    Long,
    /// <summary>1: the edge is below, -1: above.</summary>
    Edge,
    /// <summary>The other hand.</summary>
    OffX, OffY,
    /// <summary>Where the feet want to stand, and how far they are above the ground.</summary>
    NearX, FarX, NearY, FarY,
    /// <summary>0: the feet step by themselves, 1: they are where the pose says, as in a leap.</summary>
    Own
}

public static class Pose
{
    public static readonly int Parts = Enum.GetValues<Part>().Length;
    public static double Of(this double[] pose, Part p) => pose[(int)p];
    public static double[] Between(double[] a, double[] b, double k)
    {
        var c = new double[Parts];
        for (int i = 0; i < Parts; i++) c[i] = a[i] + (b[i] - a[i]) * k;
        return c;
    }
}

/// <summary>The bones of a figure, in metres. The picture is hung on the same ones.</summary>
public sealed record Build(double PerMetre, Vector2d Chest, Vector2d Neck, Vector2d Near, Vector2d Far, double NearArm, double FarArm, double Leg, double Ankle, double Blade, double Turned, double Head)
{
    /// <summary>All places are counted from the hips and taken from the paintings (Side2D/Clash/Art).</summary>
    public static readonly Build Hunter = new(292, new(0, 74 / 292.0), new(4 / 292.0, 176 / 292.0), new(-52 / 292.0, 140 / 292.0), new(44 / 292.0, 146 / 292.0), 0.525, 0.525, 0.785, 34 / 292.0, 1.0, 0.10, 0.17);
    public static readonly Build Guard = new(166, new(0, 52 / 166.0), new(10 / 166.0, 110 / 166.0), new(-37 / 166.0, 98 / 166.0), new(36 / 166.0, 92 / 166.0), 0.70, 0.57, 0.795, 24 / 166.0, 1.16, 0.06, 0.17);
}

/// <summary>A pose on its bones: where everything is, still looking to the right.</summary>
public readonly record struct Body(Vector2d Hip, Vector2d Chest, Vector2d Neck, Vector2d Head, Vector2d Near, Vector2d Far, Vector2d Hand, Vector2d Tip)
{
    public static Body Of(double[] p, Build b, double bladeScale = 1.0)
    {
        double lean = p.Of(Part.Lean), up = lean + p.Of(Part.Bend), twist = p.Of(Part.Twist) * b.Turned;
        var hip = new Vector2d(p.Of(Part.HipX), p.Of(Part.HipY));
        var chest = hip + Forward(b.Chest, lean);
        Vector2d On(Vector2d v) => chest + Forward(v - b.Chest, up);
        var near = On(b.Near + new Vector2d(twist, 0));
        var far = On(b.Far - new Vector2d(twist, 0));
        var neck = On(b.Neck);
        var hand = Within(near, new Vector2d(p.Of(Part.HandX), p.Of(Part.HandY)), b.NearArm);
        double a = p.Of(Part.Blade);
        return new Body(hip, chest, neck, neck + Forward(new Vector2d(0.02, b.Head), up * 0.25 + p.Of(Part.Nod)), near, far, hand, hand + new Vector2d(Math.Cos(a), Math.Sin(a)) * (b.Blade * bladeScale * p.Of(Part.Long)));
    }

    /// <summary>An arm is only so long. Whatever a pose asks for, the hand stays where it can be, and the blade with it.</summary>
    private static Vector2d Within(Vector2d shoulder, Vector2d hand, double arm)
    {
        var d = hand - shoulder;
        double far = d.Length;
        return far <= arm * 0.985 ? hand : shoulder + d * (arm * 0.985 / far);
    }

    /// <summary>Turned forward, that is with the clock.</summary>
    public static Vector2d Forward(Vector2d v, double a)
    {
        double c = Math.Cos(a), s = Math.Sin(a);
        return new Vector2d(c * v.x + s * v.y, c * v.y - s * v.x);
    }

    /// <summary>The same body in the room.</summary>
    public Body At(double x, int side)
    {
        Vector2d P(Vector2d v) => new(x + v.x * side, v.y);
        return new Body(P(Hip), P(Chest), P(Neck), P(Head), P(Near), P(Far), P(Hand), P(Tip));
    }

    /// <summary>How far a line is from this body, counted from its skin: below zero it is inside.</summary>
    public double From(Vector2d a, Vector2d b) =>
        Math.Min(Math.Min(Apart(a, b, Hip, Neck) - 0.21, Apart(a, b, Head, Head) - 0.15), Apart(a, b, Hip, new Vector2d(Hip.x, 0.12)) - 0.16);

    /// <summary>The distance of two lines in the plane.</summary>
    public static double Apart(Vector2d a, Vector2d b, Vector2d c, Vector2d d)
    {
        double One(Vector2d p, Vector2d q) => (b - a).DotPerp(p - a) * (b - a).DotPerp(q - a);
        double Two(Vector2d p, Vector2d q) => (d - c).DotPerp(p - c) * (d - c).DotPerp(q - c);
        if (One(c, d) < 0 && Two(a, b) < 0) return 0;
        static double To(Vector2d p, Vector2d s, Vector2d e)
        {
            var w = e - s;
            double l = w.LengthSquared;
            return p.Distance(l < 1e-12 ? s : s + w * Math.Clamp((p - s).Dot(w) / l, 0, 1));
        }
        return Math.Min(Math.Min(To(a, c, d), To(b, c, d)), Math.Min(To(c, a, b), To(d, a, b)));
    }
}
