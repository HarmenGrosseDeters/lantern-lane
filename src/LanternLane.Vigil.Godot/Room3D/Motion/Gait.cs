using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Two feet that stay where they are put down. Walking and running go by the distance covered, standing by how far a foot has got from
/// where it belongs. A planted foot does not move or turn. Godot-free, for any two-legged figure.
/// </summary>
public sealed class Gait
{
    public struct Foot
    {
        public Vector2d At, From;
        public double Heading, FromHeading, Lift;
        /// <summary>How far through the step, 1 while the foot stands.</summary>
        public double Swing, Long;
        public readonly bool Planted => Swing >= 1;
    }

    private readonly Foot[] feet = new Foot[2];
    private double phase;

    public Foot this[int i] => feet[i];
    /// <summary>Metres under way of the two steps together, 0 to 1.</summary>
    public double Phase => phase;

    private readonly double stride, slow;

    /// <summary><paramref name="stride"/> scales every length of a step, <paramref name="slow"/> the time a standing step takes.</summary>
    public Gait(Vector2d at, double heading, double half, double stride = 1, double slow = 1)
    {
        this.stride = stride;
        this.slow = slow;
        for (int i = 0; i < 2; i++)
            feet[i] = new Foot { At = at + Side(heading) * (i == 0 ? -half : half), Heading = heading, Swing = 1 };
    }

    private static Vector2d Forward(double heading) => new(Math.Cos(heading), Math.Sin(heading));
    private static Vector2d Side(double heading) => new(Math.Sin(heading), -Math.Cos(heading));

    /// <summary>Set a foot from outside, as a recording does; when the gait steps again it goes on from here.</summary>
    public void Put(int i, Vector2d at, double heading, double lift) =>
        (feet[i].At, feet[i].From, feet[i].Heading, feet[i].FromHeading, feet[i].Swing, feet[i].Lift) = (at, at, heading, heading, 1, lift);

    /// <summary>
    /// <paramref name="home"/> is where each foot belongs, as (right, forward) of the body: a lunge puts one forward and one back.
    /// <paramref name="high"/> is how high a walking foot is lifted.
    /// </summary>
    /// <summary>Both feet stand where they are, as after a fall.</summary>
    public void Plant()
    {
        for (int i = 0; i < 2; i++) (feet[i].Swing, feet[i].Lift) = (1, 0);
    }

    public void Step(double dt, Vector2d at, Vector2d velocity, double heading, ReadOnlySpan<Vector2d> home, bool leap = false, double high = 0.11)
    {
        double speed = velocity.Length;
        bool moving = speed > 0.45;
        // a whole pair of steps covers more ground, and each foot stands for less of it, the faster it goes
        double cycle = stride * Math.Clamp(0.75 + 0.2 * speed, 0.9, 1.65), duty = 0.62 - 0.28 * Math.Clamp((speed - 1) / 3, 0, 1);
        if (moving) phase = (phase + speed * dt / cycle) % 1;
        // no foot crosses the floor faster than this, also when the body is thrown the other way in the middle of a step
        double fastest = (5 + 1.5 * speed) * dt;
        for (int i = 0; i < 2; i++)
        {
            ref var f = ref feet[i];
            var belongs = at + Side(heading) * home[i].x + Forward(heading) * home[i].y;
            // set somewhere else altogether
            if ((f.At - belongs).Length > 1.5 * stride) (f.At, f.From, f.Heading, f.Swing, f.Lift) = (belongs, belongs, heading, 1, 0);
            if (leap)
            {
                // both feet leave the ground and go along; they come down when the leap is over
                f.At += (belongs - f.At) * Math.Min(1, 30 * dt);
                // a foot caught in the middle of a step comes down to that height, it does not snap there
                (f.From, f.Heading, f.FromHeading, f.Swing, f.Long, f.Lift) = (f.At, heading, heading, 0, 0.07, Math.Max(high * 0.5, f.Lift - 1.5 * dt));
                continue;
            }
            if (f.Planted)
            {
                double off = (f.At - belongs).Length, turned = Math.Abs(Math.IEEERemainder(heading - f.Heading, Math.PI * 2));
                bool other = feet[1 - i].Planted;
                // too far from the hips for the leg, whatever the pair is doing
                bool far = (f.At - at).Length > 0.48 * stride;
                bool due = far || (moving
                    // its turn in the pair, or left so far behind that the leg would not reach
                    ? (phase + 0.5 * i) % 1 >= duty && off > 0.10 * stride || off > 0.46 * stride
                    : other && (off > 0.17 * stride || turned > 0.7) && off + 0.2 * turned >= (feet[1 - i].At - (at + Side(heading) * home[1 - i].x + Forward(heading) * home[1 - i].y)).Length);
                if (!due) continue;
                f.From = f.At;
                f.FromHeading = f.Heading;
                f.Swing = 0;
                f.Long = moving ? Math.Clamp(cycle * (1 - duty) / speed, 0.09 * slow, 0.30 * slow) : 0.13 * slow;
            }
            f.Swing = Math.Min(1, f.Swing + dt / f.Long);
            // it lands ahead of the body by half of what the body will cover while it stands
            var reach = belongs + velocity * (moving ? 0.5 * duty * cycle / speed : 0) - at;
            // nor does it come down further from the hips than the leg can stand
            if (reach.Length > 0.42 * stride) reach *= 0.42 * stride / reach.Length;
            var to = at + reach + velocity * ((1 - f.Swing) * f.Long);
            double s = f.Swing * f.Swing * (3 - 2 * f.Swing);
            var go = f.From + (to - f.From) * s - f.At;
            if (go.Length > fastest) go *= fastest / go.Length;
            f.At += go;
            f.Heading = f.FromHeading + Math.IEEERemainder(heading - f.FromHeading, Math.PI * 2) * s;
            f.Lift = f.Planted ? 0 : Math.Sin(f.Swing * Math.PI) * (moving ? high + 0.02 * speed : high * 0.6);
        }
    }
}
