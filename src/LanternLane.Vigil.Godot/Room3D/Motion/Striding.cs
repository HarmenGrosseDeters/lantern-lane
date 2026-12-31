using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Walking and running from recordings, for a figure whose feet are otherwise set by <see cref="Gait"/>. The stride is played by the way
/// covered, not by the clock, and is stretched to the step the speed asks for; a foot that stands stays where it was set down. The feet
/// are put into the gait, so that it takes over from where they are when the figure stops.
/// </summary>
public sealed class Striding
{
    /// <summary>
    /// What the body does over the feet: how far the hips are above their mean height and beside the straight way, the turn of hips and
    /// shoulders, and, about their means over the stride, the forward lean of the trunk, how far forward each upper arm swings and the
    /// nod of the head (angles in radians).
    /// </summary>
    public readonly record struct Sway(double Bob, double Aside, double Hips, double Shoulders, double Lean, double LeftArm, double RightArm, double Nod);

    private readonly Recorded walk, run;
    private readonly (Vector3d Head, Vector3d Tail)[] rest;
    private readonly double leg;
    private double phase;
    private readonly double[] meanWalk, meanRun;
    private bool going, backwards;
    private readonly Vector2d?[] locked = new Vector2d?[2];
    private readonly Vector2d[] slip = new Vector2d[2];

    public Striding(Recorded walk, Recorded run, (Vector3d Head, Vector3d Tail)[] rest)
    {
        (this.walk, this.run, this.rest) = (walk, run, rest);
        double Long(HumanBone b) => rest[(int)b].Head.Distance(rest[(int)b].Tail);
        leg = Long(HumanBone.LeftThigh) + Long(HumanBone.LeftShin);
        double[] Mean(Recorded r)
        {
            var sum = new double[4];
            for (int s = 0; s < 40; s++)
            {
                var a = Angles(r.Sample(s / 40.0, rest));
                for (int i = 0; i < 4; i++) sum[i] += a[i] / 40;
            }
            return sum;
        }
        (meanWalk, meanRun) = (Mean(walk), Mean(run));
    }

    /// <summary>Forget where the feet stood; after the gait has had them.</summary>
    public void Release() => going = false;

    /// <summary>The way the legs went in the last step, as an angle from the heading; stepping backwards it is the way they came from.</summary>
    public double Way { get; private set; }

    public Sway Step(double dt, Vector2d hips, Vector2d velocity, double heading, Gait gait)
    {
        double speed = velocity.Length;
        // the way the legs go: along the movement, or against it when stepping backwards
        double way = Math.IEEERemainder(Math.Atan2(velocity.y, velocity.x) - heading, Math.PI * 2);
        // two limits, so that a swaying aim does not change the way the legs step every few pictures
        bool back = Math.Abs(way) > Math.PI * (going && backwards ? 0.55 : going ? 0.65 : 0.6);
        // taking over, or turning about: the feet go on from where they are and slide into the recording
        bool fresh = !going || back != backwards;
        (going, backwards) = (true, back);
        double play = back ? -1 : 1;
        if (back) way -= Math.Sign(way) * Math.PI;
        Way = way;
        double running = Math.Clamp((speed - 2.6) / 1.0, 0, 1);
        // how much ground two steps cover at this speed, as the gait has it, and never less than the recording's own
        double own = (walk.Length + (run.Length - walk.Length) * running) * leg;
        double cycle = Math.Max(own, Math.Clamp(0.75 + 0.2 * speed, 0.9, 1.65));
        phase = (phase + play * speed * dt / cycle + 1) % 1;

        var a = walk.Sample(phase, rest);
        var b = run.Sample(phase, rest);
        var recorded = running < 0.5 ? a : b;
        double turn = heading + way;
        Vector2d forward = new(Math.Cos(turn), Math.Sin(turn)), right = new(forward.y, -forward.x);
        double stretch = cycle / own;
        for (int i = 0; i < 2; i++)
        {
            int shin = (int)(i == 0 ? HumanBone.LeftShin : HumanBone.RightShin);
            var ankle = Vector3d.Lerp(a.Bones[shin].Tail, b.Bones[shin].Tail, running);
            var free = hips + right * (ankle.x * 0.9) + forward * (ankle.y * stretch);
            bool down = i == 0 ? recorded.LeftDown : recorded.RightDown;
            if (fresh) (locked[i], slip[i]) = (null, gait[i].At - free);
            if (down)
            {
                locked[i] ??= free + slip[i];
                // a leg cannot be left further behind than it reaches: the foot is drawn after the body
                var off = locked[i]!.Value - free;
                if (off.Length > 0.45 * leg) locked[i] = free + off * Math.Exp(-12 * dt);
                slip[i] = locked[i]!.Value - free;
            }
            else
            {
                locked[i] = null;
                slip[i] *= Math.Exp(-12 * dt);
            }
            double lift = down ? 0 : Math.Max(0, ankle.z - rest[shin].Tail.z);
            // the toes come round, they do not flip
            double toes = gait[i].Heading + Math.Clamp(Math.IEEERemainder(turn - gait[i].Heading, Math.PI * 2), -12 * dt, 12 * dt);
            gait.Put(i, free + slip[i], toes, lift);
        }

        int hip = (int)HumanBone.Hips;
        double bob = Mean(a.Bones[hip].Head.z - rest[hip].Head.z, b.Bones[hip].Head.z - rest[hip].Head.z, running);
        double aside = Mean(a.Bones[hip].Head.x, b.Bones[hip].Head.x, running);
        var (x, y) = (Angles(a), Angles(b));
        double About(int i) => Mean(x[i] - meanWalk[i], y[i] - meanRun[i], running);
        // the hip line turns with the leading leg, the shoulders against it
        double Line(Recorded.Pose p, HumanBone left, HumanBone rightSide) =>
            Math.Atan2(p.Bones[(int)rightSide].Head.y - p.Bones[(int)left].Head.y, p.Bones[(int)rightSide].Head.x - p.Bones[(int)left].Head.x);
        return new Sway(bob, aside,
            Mean(Line(a, HumanBone.LeftThigh, HumanBone.RightThigh), Line(b, HumanBone.LeftThigh, HumanBone.RightThigh), running),
            0.8 * Mean(Line(a, HumanBone.LeftUpperArm, HumanBone.RightUpperArm), Line(b, HumanBone.LeftUpperArm, HumanBone.RightUpperArm), running),
            About(0), About(1), About(2), About(3));
    }

    /// <summary>The forward lean of the trunk, the forward swing of both upper arms and the forward lean of the neck.</summary>
    private static double[] Angles(Recorded.Pose p)
    {
        var trunk = p.Bones[(int)HumanBone.Chest].Tail - p.Bones[(int)HumanBone.Hips].Head;
        double Arm(HumanBone b) { var d = p.Bones[(int)b].Tail - p.Bones[(int)b].Head; return Math.Atan2(d.y, -d.z); }
        var neck = p.Bones[(int)HumanBone.Neck].Tail - p.Bones[(int)HumanBone.Neck].Head;
        return new[] { Math.Atan2(trunk.y, trunk.z), Arm(HumanBone.LeftUpperArm), Arm(HumanBone.RightUpperArm), Math.Atan2(neck.y, neck.z) };
    }

    private static double Mean(double a, double b, double t) => a + (b - a) * t;
}
