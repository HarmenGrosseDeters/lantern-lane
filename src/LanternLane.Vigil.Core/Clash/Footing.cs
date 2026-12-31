namespace LanternLane.Vigil.Core.Clash;

/// <summary>
/// The feet of a figure. A foot that carries stays exactly where it is in the room. When the body has gone too far away from it, it takes a step
/// to where it will be needed. So no movement has to say how the feet get along, and none slides.
/// </summary>
public sealed class Footing
{
    public struct Foot
    {
        /// <summary>The place in the room, how far it is above the ground, and how far the toes point down.</summary>
        public double X, Up, Turn;
        public bool Steps;
        internal double From, Time, Long, Rest;
    }

    public Foot Near, Far;
    /// <summary>Counts the times a foot came down.</summary>
    public int Falls { get; private set; }

    public Footing(double x, int side) { Near.X = x - 0.2 * side; Far.X = x + 0.2 * side; }

    /// <summary>Places both feet cleanly on the floor after a room transition.</summary>
    public void Snap(double x, int side)
    {
        Near = new Foot { X = x - 0.2 * side };
        Far = new Foot { X = x + 0.2 * side };
    }

    public void Pass(double x, int side, double speed, double[] pose, double dt)
    {
        double goes = Math.Clamp(Math.Abs(speed) / 1.6, 0, 1), long2 = Math.Clamp(0.27 - 0.034 * Math.Abs(speed), 0.10, 0.26);
        // who walks puts the foot down in front of the body, by half the way it will carry
        double ahead = Math.Clamp(speed * 0.135, -0.46, 0.46);
        One(ref Near, Far, x + side * pose.Of(Part.NearX) * (1 - 0.8 * goes) + ahead);
        One(ref Far, Near, x + side * pose.Of(Part.FarX) * (1 - 0.8 * goes) + ahead);

        void One(ref Foot f, in Foot other, double goal)
        {
            double wrong = goal - f.X;
            if (!f.Steps)
            {
                f.Rest += dt;
                f.Turn *= Math.Exp(-22 * dt);
                f.Up = 0;
                double most = goes < 0.1 ? 0.10 : 0.24 + 0.30 * goes;
                bool other2 = !other.Steps || Math.Abs(wrong) > most + 0.30;
                if (Math.Abs(wrong) < most || !other2 || f.Rest < 0.05) return;
                // the one that is further behind goes first
                (f.Steps, f.From, f.Time, f.Long) = (true, f.X, 0, Math.Max(0.09, long2 * (Math.Abs(wrong) < 0.2 ? 0.8 : 1)));
            }
            f.Time += dt;
            double k = Math.Min(1, f.Time / f.Long), soft = k * k * (3 - 2 * k), far = Math.Abs(goal - f.From);
            f.X = f.From + (goal - f.From) * soft;
            f.Up = Math.Sin(Math.PI * Math.Pow(k, 0.85)) * Math.Min(0.24, 0.03 + 0.18 * far);
            bool forward = (goal - f.From) * side > 0;
            // the heel leaves first and comes down first
            f.Turn = Math.Min(1, far * 2) * (forward ? 0.75 * Math.Sin(Math.PI * Math.Min(1, k * 1.25)) - 0.30 * k * k : 0.45 * Math.Sin(Math.PI * k));
            if (k < 1) return;
            (f.Steps, f.Rest, f.Up) = (false, 0, 0);
            if (far > 0.15) Falls++;
        }
    }

    /// <summary>For movements that carry the feet along.</summary>
    public void Put(double x, int side, double[] pose, double much)
    {
        if (much <= 0) return;
        void One(ref Foot f, double at, double up)
        {
            f.X += (x + side * at - f.X) * much;
            f.Up += (up - f.Up) * much;
            f.Turn += ((up > 0.04 ? 0.5 : 0) - f.Turn) * much * 0.4;
            if (much > 0.5) (f.Steps, f.Rest) = (false, 1);
        }
        One(ref Near, pose.Of(Part.NearX), pose.Of(Part.NearY));
        One(ref Far, pose.Of(Part.FarX), pose.Of(Part.FarY));
    }
}
