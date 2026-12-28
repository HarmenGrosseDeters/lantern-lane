using g3;

namespace LanternLane.Vigil.Core.Bend;

/// <summary>
/// Where the feet are while somebody walks to the right. A foot on the ground goes back exactly as fast as the body goes forward, so it does
/// not slide. It comes down with the heel, rolls, and leaves with the ball. y runs down, the ground is 0, lengths are pixels of the painting.
/// </summary>
public sealed class Gait
{
    /// <summary>The part of a step cycle that a foot is on the ground.</summary>
    public const double Ground = 0.62;
    /// <summary>From the ankle to the ground, and to the two points a foot rolls over.</summary>
    public const double Ankle = 34;
    private static readonly Vector2d Heel = new(-9, Ankle), Ball = new(44, Ankle);

    public double Phase { get; private set; }
    public double Speed { get; private set; }
    /// <summary>How far a foot goes back while it is on the ground.</summary>
    public double Stride => 58 + 0.36 * Math.Min(Speed, 420);

    public void Pass(double speed, double dt)
    {
        Speed = Math.Max(0, speed);
        Phase = (Phase + Speed * Ground / Stride * dt) % 1;
    }

    public readonly record struct Foot(Vector2d Ankle, double Turn, bool Down);

    /// <summary>The place of an ankle, counted from the point below the hips. Turn: above zero the toes point down.</summary>
    public Foot At(double offset)
    {
        double p = (Phase + offset) % 1;
        double x = Stride * (0.5 - p / Ground);
        if (p < Ground)
        {
            double turn = p < 0.10 ? -0.34 * (1 - Soft(p / 0.10)) : p > 0.40 ? 0.62 * Math.Pow((p - 0.40) / (Ground - 0.40), 1.6) : 0;
            return new Foot(Rolled(x, turn), turn, true);
        }
        double q = (p - Ground) / (1 - Ground), slope = -Stride * (1 - Ground) / Ground;
        Vector2d from = Rolled(-Stride / 2, 0.62), to = Rolled(Stride / 2, -0.34);
        double q2 = q * q, q3 = q2 * q;
        double along = (2 * q3 - 3 * q2 + 1) * from.x + (q3 - 2 * q2 + q) * slope + (3 * q2 - 2 * q3) * to.x + (q3 - q2) * slope;
        double up = from.y + (to.y - from.y) * Soft(q) - (10 + 0.05 * Math.Min(Speed, 420)) * Math.Sin(Math.PI * q);
        return new Foot(new Vector2d(along, up), 0.62 + (-0.34 - 0.62) * Soft(Math.Min(1, q * 1.15)), false);
    }

    /// <summary>The ankle of a foot whose flat place is x and that is rolled over the heel or the ball.</summary>
    private static Vector2d Rolled(double x, double turn)
    {
        var over = turn < 0 ? Heel : Ball;
        double c = Math.Cos(turn), s = Math.Sin(turn);
        return new Vector2d(x + over.x - (c * over.x - s * over.y), -Ankle + over.y - (s * over.x + c * over.y));
    }

    private static double Soft(double t) => t * t * (3 - 2 * t);
}
